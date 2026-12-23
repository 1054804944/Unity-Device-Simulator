using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;
using Unity.CompilationPipeline.Common.Diagnostics;
using Unity.CompilationPipeline.Common.ILPostProcessing;

namespace Dartou.DeviceSimulator.CodeGen
{
    // Only the editor's in-memory compilation receives the preview hooks. No
    // reference to the simulator or to Cecil is added to the game assembly.
    public sealed class DartouLayoutProcessor : ILPostProcessor
    {
        public override ILPostProcessor GetInstance() => new DartouLayoutProcessor();

        public override bool WillProcess(ICompiledAssembly input) =>
            input.Name == "DartouFramework.Runtime" && input.Defines.Contains("UNITY_EDITOR") &&
            input.Defines.Contains("MINIGAME_SUBPLATFORM_WEIXIN");

        public override ILPostProcessResult Process(ICompiledAssembly input)
        {
            if (!WillProcess(input)) return null;
            try
            {
                var source = input.InMemoryAssembly;
                bool symbols = source.PdbData != null && source.PdbData.Length > 0;
                using var resolver = new DefaultAssemblyResolver();
                foreach (var path in input.References.Select(Path.GetDirectoryName).Distinct())
                    if (!string.IsNullOrEmpty(path)) resolver.AddSearchDirectory(path);

                using var pe = new MemoryStream(source.PeData);
                using var pdb = symbols ? new MemoryStream(source.PdbData) : null;
                using var assembly = AssemblyDefinition.ReadAssembly(pe, new ReaderParameters {
                    AssemblyResolver = resolver, ReadSymbols = symbols,
                    SymbolStream = pdb, SymbolReaderProvider = symbols ? new PortablePdbReaderProvider() : null
                });
                var module = assembly.MainModule;
                var screen = module.GetType("ScreenAdapt");
                if (screen == null || screen.Fields.Any(f => f.Name == "__DartouPreviewMargin")) return null;
                Install(module, screen);
                using var output = new MemoryStream();
                using var debug = new MemoryStream();
                assembly.Write(output, new WriterParameters {
                    WriteSymbols = symbols, SymbolStream = symbols ? debug : null,
                    SymbolWriterProvider = symbols ? new PortablePdbWriterProvider() : null
                });
                return new ILPostProcessResult(new InMemoryAssembly(output.ToArray(), debug.ToArray()),
                    new List<DiagnosticMessage>());
            }
            catch (Exception e)
            {
                // An incompatible framework must still compile with its original behaviour.
                return new ILPostProcessResult(null, new List<DiagnosticMessage> {
                    new DiagnosticMessage { DiagnosticType = DiagnosticType.Warning,
                        MessageData = "Dartou Device Simulator 跳过布局适配。 " + e.Message }
                });
            }
        }

        static MethodDefinition Method(TypeDefinition owner, string name, string result, params string[] args)
        {
            var method = owner?.Methods.SingleOrDefault(m => m.Name == name && m.HasBody &&
                m.ReturnType.FullName == result && m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(args));
            return method ?? throw new InvalidOperationException("缺少兼容方法 " + name);
        }

        static Instruction CallSite(MethodDefinition method, string name) =>
            method.Body.Instructions.Single(i => i.OpCode == OpCodes.Call && i.Operand is MethodReference called &&
                called.DeclaringType.FullName == method.DeclaringType.FullName && called.Name == name);

        static void Install(ModuleDefinition module, TypeDefinition screen)
        {
            var platform = module.GetType("DartouFramework.PlatformWeixin");
            var marginType = module.GetType("AdaptMargin");
            var clone = Method(marginType, "Clone", "AdaptMargin");
            var getMargin = Method(platform, "GetAdaptMargin", "AdaptMargin");
            var getReal = Method(platform, "GetRealAdaptMargin", "AdaptMargin");
            var getRegions = Method(screen, "GetOcclusionRects", "UnityEngine.Rect[]");
            var monitor = Method(module.GetType("DartouFramework.PlatformBase"), "UpdateScreenAdaptMonitor", "System.Void");
            var observed = CallSite(monitor, "GetScreenAdaptObservedChangeFlags");
            var flags = module.GetType("ScreenAdaptChangeFlags");
            var safeArea = (int)flags.Fields.Single(f => f.Name == "SafeArea").Constant;
            var component = module.GetType("RectTransformWithScreen");
            var layout = Method(component, "ApplyLayoutCore", "System.Void");
            var commit = CallSite(layout, "SetRectTransformLayout");
            var playing = Method(component, "get_IsInPlayingWorld", "System.Boolean");
            const string rect = "UnityEngine.RectTransform";
            var avoid = Method(component, "ApplyLocalOcclusionAvoidance", "System.Void", rect, rect);
            var transform = Method(component, "get_RectTransform", rect);
            var parent = layout.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>()
                .First(m => m.DeclaringType.FullName == "UnityEngine.Transform" && m.Name == "get_parent");
            if (clone.IsStatic || marginType.IsValueType || !getRegions.IsStatic || avoid.IsStatic ||
                playing.IsStatic || transform.IsStatic || layout.IsStatic || monitor.IsStatic ||
                getMargin.IsStatic || getReal.IsStatic ||
                !new[] { "top", "bottom", "left", "right" }.All(edge => marginType.Fields.Any(f =>
                    f.Name == edge && f.IsPublic && !f.IsStatic && f.FieldType.MetadataType == MetadataType.Single)) ||
                ((MethodReference)observed.Operand).ReturnType.FullName != flags.FullName ||
                layout.Body.Instructions.Any(i => (i.Operand as MethodReference)?.Name == avoid.Name))
                throw new InvalidOperationException("框架布局实现已变化");

            FieldDefinition Field(string name, TypeReference type)
            {
                var field = new FieldDefinition("__DartouPreview" + name, FieldAttributes.Static | FieldAttributes.Assembly, type);
                screen.Fields.Add(field);
                return field;
            }

            var margin = Field("Margin", marginType);
            var real = Field("RealMargin", marginType);
            var regions = Field("Regions", getRegions.ReturnType);
            var dirty = Field("Dirty", module.TypeSystem.Boolean);
            // Copy the unmodified expression before adding the normal preview overrides.
            var calculator = WeixinCalculator.Create(getMargin);
            if (calculator != null) platform.Methods.Add(calculator);
            OverrideWhenSet(getMargin, margin, clone);
            OverrideWhenSet(getReal, real, clone);
            OverrideWhenSet(getRegions, regions, null);

            // The monitor normally compares only size and margins in the editor.
            // Merge one region-only change into its normal player-loop event.
            // Recalculate short branches across insertions in debug and release builds.
            monitor.Body.SimplifyMacros();
            var il = monitor.Body.GetILProcessor();
            var resume = observed.Next;
            il.InsertBefore(resume, il.Create(OpCodes.Ldsfld, dirty));
            il.InsertBefore(resume, il.Create(OpCodes.Brfalse, resume));
            il.InsertBefore(resume, il.Create(OpCodes.Ldc_I4_0));
            il.InsertBefore(resume, il.Create(OpCodes.Stsfld, dirty));
            il.InsertBefore(resume, il.Create(OpCodes.Ldc_I4, safeArea));
            il.InsertBefore(resume, il.Create(OpCodes.Or));
            monitor.Body.OptimizeMacros();

            // Match the native call after the base layout is recomputed, inside
            // the existing recursion guard. Never move objects in prefab mode.
            layout.Body.SimplifyMacros();
            il = layout.Body.GetILProcessor();
            resume = commit.Next;
            il.InsertBefore(resume, il.Create(OpCodes.Ldsfld, regions));
            il.InsertBefore(resume, il.Create(OpCodes.Brfalse, resume));
            il.InsertBefore(resume, il.Create(OpCodes.Ldarg_0));
            il.InsertBefore(resume, il.Create(OpCodes.Call, playing));
            il.InsertBefore(resume, il.Create(OpCodes.Brfalse, resume));
            il.InsertBefore(resume, il.Create(OpCodes.Ldarg_0));
            il.InsertBefore(resume, il.Create(OpCodes.Ldarg_0));
            il.InsertBefore(resume, il.Create(OpCodes.Call, transform));
            il.InsertBefore(resume, il.Create(OpCodes.Dup));
            il.InsertBefore(resume, il.Create(OpCodes.Callvirt, parent));
            il.InsertBefore(resume, il.Create(OpCodes.Castclass, transform.ReturnType));
            il.InsertBefore(resume, il.Create(OpCodes.Call, avoid));
            layout.Body.OptimizeMacros();
        }

        static void OverrideWhenSet(MethodDefinition method, FieldDefinition field, MethodDefinition clone)
        {
            var il = method.Body.GetILProcessor();
            var original = method.Body.Instructions[0];
            il.InsertBefore(original, il.Create(OpCodes.Ldsfld, field));
            il.InsertBefore(original, il.Create(OpCodes.Brfalse, original));
            il.InsertBefore(original, il.Create(OpCodes.Ldsfld, field));
            if (clone != null) il.InsertBefore(original, il.Create(OpCodes.Callvirt, clone));
            il.InsertBefore(original, il.Create(OpCodes.Ret));
        }
    }
}
