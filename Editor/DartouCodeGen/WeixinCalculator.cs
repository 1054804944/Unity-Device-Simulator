using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

namespace Dartou.DeviceSimulator.CodeGen
{
    // Bind the game's existing iOS layout calculation to four explicit inputs.
    // The editor never has to swap the active platform, change its cached SDK
    // object, or depend on which editor pane owns Screen.width during this call.
    internal static class WeixinCalculator
    {
        internal static MethodDefinition Create(MethodDefinition source)
        {
            var info = source.DeclaringType.Fields.FirstOrDefault(f => f.Name == "_systemInfo");
            if (info == null || info.FieldType.FullName != "WeChatWASM.SystemInfo" ||
                source.Body.HasExceptionHandlers || source.HasParameters) return null;
            var types = source.Module.TypeSystem;
            var fn = new MethodDefinition("__DartouWeixinIOSLayout",
                MethodAttributes.Assembly | MethodAttributes.Static, source.ReturnType);
            foreach (var type in new[] { info.FieldType, source.ReturnType, types.Int32, types.Int32 })
                fn.Parameters.Add(new ParameterDefinition(type));
            fn.Body.InitLocals = source.Body.InitLocals;
            foreach (var local in source.Body.Variables)
                fn.Body.Variables.Add(new VariableDefinition(local.VariableType));

            var body = fn.Body;
            var map = new Dictionary<Instruction, Instruction>();
            foreach (var original in source.Body.Instructions)
            {
                var copy = Instruction.Create(OpCodes.Nop);
                map.Add(original, copy);
                body.Instructions.Add(copy);
            }
            bool usedInfo = false, usedMargin = false, usedIOS = false;
            foreach (var i in source.Body.Instructions)
            {
                var copy = map[i];
                // All reads of "this" must be accounted for. An unknown dependency
                // disables channel correction while leaving raw preview available.
                if (i.OpCode == OpCodes.Ldarg_0)
                {
                    var next = i.Next;
                    var name = (next?.Operand as MemberReference)?.Name;
                    if (next?.OpCode == OpCodes.Ldfld && name == "_systemInfo")
                    {
                        copy.OpCode = OpCodes.Ldarg_0;
                        usedInfo = true;
                    }
                    else if ((next?.OpCode == OpCodes.Ldfld && name == "isIOS") ||
                             (next?.OpCode == OpCodes.Call && name == "get_isIOS"))
                    {
                        copy.OpCode = OpCodes.Ldc_I4_1;
                        usedIOS = true;
                    }
                    else if ((next?.OpCode == OpCodes.Callvirt || next?.OpCode == OpCodes.Call) &&
                             name == "GetRealAdaptMargin")
                    {
                        copy.OpCode = OpCodes.Ldarg_1;
                        usedMargin = true;
                    }
                    else return null;
                    continue;
                }
                if (i.Previous?.OpCode == OpCodes.Ldarg_0) continue;
                if (i.Operand is MethodReference call)
                {
                    string owner = call.DeclaringType.FullName;
                    if (owner == "UnityEngine.Screen" && (call.Name == "get_width" || call.Name == "get_height"))
                    {
                        copy.OpCode = call.Name == "get_width" ? OpCodes.Ldarg_2 : OpCodes.Ldarg_3;
                        continue;
                    }
                    if (owner == "DartouFramework.Log" && call.Name == "Debug" && !call.HasThis &&
                        call.ReturnType.MetadataType == MetadataType.Void && call.Parameters.Count == 2)
                    {
                        copy.OpCode = OpCodes.Pop;
                        body.GetILProcessor().InsertAfter(copy, Instruction.Create(OpCodes.Pop));
                        continue;
                    }
                    if (!(owner == "AdaptMargin" && call.Name == ".ctor") &&
                        !(owner == "System.String" && call.Name == "Concat") &&
                        !(call.DeclaringType.IsPrimitive && call.Name == "ToString")) return null;
                }
                if (i.Operand is FieldReference field && (field.DeclaringType.FullName != "AdaptMargin" &&
                    field.DeclaringType.FullName != "WeChatWASM.SystemInfo" &&
                    field.DeclaringType.FullName != "WeChatWASM.SafeArea")) return null;
                if (i.Operand is ParameterDefinition || i.Operand is Instruction[]) return null;
                copy.OpCode = i.OpCode;
                copy.Operand = i.Operand is Instruction target ? map[target] :
                    i.Operand is VariableDefinition local ? body.Variables[local.Index] : i.Operand;
            }
            if (!usedInfo || !usedMargin || !usedIOS) return null;
            body.SimplifyMacros();
            body.OptimizeMacros();
            return fn;
        }
    }
}
