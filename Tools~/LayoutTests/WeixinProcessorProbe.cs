using System;
using System.IO;
using System.Linq;
using Dartou.DeviceSimulator.CodeGen;
using Mono.Cecil;
using Unity.CompilationPipeline.Common.ILPostProcessing;

// Exercise the local processor on an editor build in memory, outside Unity.
sealed class WeixinProcessorProbe : ICompiledAssembly
{
    public string Name { get; } = "DartouFramework.Runtime";
    public string[] References { get; private set; }
    public string[] Defines { get; private set; }
    public InMemoryAssembly InMemoryAssembly { get; private set; }

    static string[] Instructions(AssemblyDefinition assembly, string type, string method) =>
        assembly.MainModule.GetType(type).Methods.Single(m => m.Name == method)
            .Body.Instructions.Select(i => i.ToString()).ToArray();

    static void Main(string[] args)
    {
        var input = new WeixinProcessorProbe();
        var file = Path.Combine(args.Single(), input.Name);
        var options = File.ReadAllLines(file + ".rsp");
        input.References = options.Where(s => s.StartsWith("-r:"))
            .Select(s => Path.GetFullPath(s.Substring(3).Trim('"'))).ToArray();
        input.InMemoryAssembly = new InMemoryAssembly(File.ReadAllBytes(file + ".dll"), File.ReadAllBytes(file + ".pdb"));
        var processor = new DartouLayoutProcessor();
        input.Defines = new[] { "MINIGAME_SUBPLATFORM_WEIXIN" };
        if (processor.Process(input) != null) throw new Exception("Modified a player build");
        input.Defines = new[] { "UNITY_EDITOR" };
        if (processor.Process(input) != null) throw new Exception("Modified another platform");
        input.Defines = options.Where(s => s.StartsWith("-define:")).Select(s => s.Substring(8)).ToArray();
        var result = processor.Process(input);
        if (result?.InMemoryAssembly == null)
            throw new Exception("Expected an unprocessed WeChat editor assembly with compatible layout methods");

        using var before = AssemblyDefinition.ReadAssembly(new MemoryStream(input.InMemoryAssembly.PeData));
        using var after = AssemblyDefinition.ReadAssembly(new MemoryStream(result.InMemoryAssembly.PeData),
            new ReaderParameters { ReadSymbols = true, SymbolStream = new MemoryStream(result.InMemoryAssembly.PdbData) });
        void Unchanged(string type, string method)
        {
            if (!Instructions(before, type, method).SequenceEqual(Instructions(after, type, method)))
                throw new Exception($"WeChat preview modified {type}.{method}");
        }
        Unchanged("ScreenAdapt", "GetOcclusionRects");
        Unchanged("RectTransformWithScreen", "ApplyLayoutCore");
        var fields = after.MainModule.GetType("ScreenAdapt").Fields.Select(f => f.Name).ToArray();
        if (fields.Contains("__DartouPreviewRegions") || !fields.Contains("__DartouPreviewMargin") ||
            !fields.Contains("__DartouPreviewRealMargin") || !fields.Contains("__DartouPreviewDirty") ||
            !after.MainModule.GetType("DartouFramework.PlatformWeixin").Methods.Any(m => m.Name == "__DartouWeixinIOSLayout"))
            throw new Exception("Unexpected WeChat preview hooks");
        input.InMemoryAssembly = result.InMemoryAssembly;
        if (processor.Process(input) != null) throw new Exception("Applied preview hooks twice");
        Console.WriteLine("PASS WeChat margins, unchanged occlusion and layout methods, platform guards, idempotence");
    }
}
