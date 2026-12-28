using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using MonoMod.InlineRT;
using MonoMod.Utils;

namespace MonoMod;

[MonoModCustomMethodAttribute(nameof(MonoModRules.PatchPrefix))]
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
internal class PrefixAttribute : Attribute
{
    public string MethodName;

    public PrefixAttribute(string targetMethod)
    {
        MethodName = targetMethod;
    }
}

[MonoModCustomMethodAttribute(nameof(MonoModRules.PatchPostfix))]
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
internal class PostfixAttribute : Attribute
{
    public string MethodName;

    public PostfixAttribute(string targetMethod)
    {
        MethodName = targetMethod;
    }
}


[MonoModCustomMethodAttribute(nameof(MonoModRules.PatchDarkWorldLevelSelectOverlayCtor))]
internal class PatchDarkWorldLevelSelectOverlayCtor : Attribute {}


[MonoModCustomMethodAttribute(nameof(MonoModRules.PatchFlags))]
internal class PatchFlags : Attribute {}

[MonoModCustomMethodAttribute(nameof(MonoModRules.ObsoletePatch))]
internal class ObsoletePatch : Attribute
{
    public ObsoletePatch(string arg) {}
}

[MonoModCustomMethodAttribute(nameof(MonoModRules.SetsRequiredMembersMethod))]
internal class SetsRequiredMembersMethod : Attribute {}

internal static partial class MonoModRules
{
    private static bool IsTowerFall;
    private static bool IsWindows;
    private static bool IsSteam;
    private static bool isV1331;
    private static Version Version;
    private static bool IsMod;
    public static ModuleDefinition RulesModule;

    static MonoModRules()
    {
        MonoModRule.Modder.LogVerboseEnabled = false;
        MonoModRule.Modder.MissingDependencyThrow = false;

        if (MonoModRule.Modder.WriterParameters.WriteSymbols)
        {
            MonoModRule.Modder.WriterParameters.SymbolWriterProvider = new PortablePdbWriterProvider();
        }

        IsWindows = PlatformDetection.OS == OSKind.Windows;
        MonoModRule.Flag.Set("OS:Windows", IsWindows);
        MonoModRule.Flag.Set("OS:NotWindows", !IsWindows);
        var execModName = System.Reflection.Assembly.GetExecutingAssembly().GetName().Name;
        RulesModule = MonoModRule.Modder.DependencyMap.Keys.FirstOrDefault(mod =>
            execModName == mod.Name.Substring(0, mod.Name.Length - 4) + ".MonoModRules [MMILRT, ID:" + MonoModRulesManager.GetId(MonoModRule.Modder) + "]"
        );

        MonoModRule.Modder.PostProcessors += PostProcessor;
        IsMod = RulesModule == null || !MonoModRule.Modder.Mods.Contains(RulesModule);

        if (IsMod)
        {
            ModPatch(MonoModRule.Modder);
        }
        else
        {
            bool hasSteamworks = false;
            foreach (var name in MonoModRule.Modder.Module.AssemblyReferences)
            {
                if (name.Name.Contains("Steamworks"))
                {
                    hasSteamworks = true;
                    IsSteam = true;
                }
            }
            if (hasSteamworks)
            {
                Console.WriteLine("[FortRise] Running on a Steam Launcher");
            }
            else
            {
                Console.WriteLine("[FortRise] Running TowerFall without a Launcher");
            }

            MonoModRule.Flag.Set("Steamworks", hasSteamworks);
            MonoModRule.Flag.Set("NoLauncher", !hasSteamworks);

            if (MonoModRule.Modder.FindType("TowerFall.TFGame")?.SafeResolve()?.Scope == MonoModRule.Modder.Module)
            {
                GamePatch(MonoModRule.Modder);
            }
        }

        MonoModRule.Modder.PostProcessors += _ => RulesModule = null;
    }

    public static System.Reflection.AssemblyName GetRulesAssemblyRef(string name)
    {
        System.Reflection.AssemblyName asmName = null;
        foreach (var asm in System.Reflection.Assembly.GetExecutingAssembly().GetReferencedAssemblies())
        {
            if (asm.Name.Equals(name))
            {
                asmName = asm;
                break;
            }
        }
        return asmName;
    }

    public static bool ReplaceAssemblyRefs(MonoModder modder, System.Reflection.AssemblyName newRef)
    {
        // Check if the module has a reference affected by the filter
        bool proceed0 = false;
        foreach (var asm in modder.Module.AssemblyReferences)
        {
            if (asm.Name.StartsWith("Microsoft.Xna.Framework"))
            {
                proceed0 = true;
                break;
            }
        }
        if (!proceed0)
            return false;

        // Add new dependency and map it, if it not already exist
        bool hasNewRef = false;
        foreach (var asm in modder.Module.AssemblyReferences)
        {
            if (asm.Name == newRef.Name)
            {
                hasNewRef = true;
                break;
            }
        }
        if (!hasNewRef)
        {
            AssemblyNameReference asmRef = new AssemblyNameReference(newRef.Name, newRef.Version);
            // modder.Module.AssemblyReferences.Add(asmRef);
            modder.MapDependency(modder.Module, asmRef);
            modder.Log("[FortRise] Adding assembly reference to " + asmRef.FullName);
        }

        // Replace old references
        ModuleDefinition newModule = null;
        foreach (var module in modder.DependencyMap[modder.Module])
        {
            if (module.Assembly.Name.Name == newRef.Name)
            {
                newModule = module;
                break;
            }
        }

        for (int i = 0; i < modder.Module.AssemblyReferences.Count; i++)
        {
            AssemblyNameReference asmRef = modder.Module.AssemblyReferences[i];
            if (!asmRef.Name.StartsWith("Microsoft.Xna.Framework"))
                continue;

            // Remove dependency
            modder.Module.AssemblyReferences.RemoveAt(i--);
            var listToRemove = new List<ModuleDefinition>();
            foreach (var mod in modder.DependencyMap[modder.Module])
            {
                if (mod.Assembly.FullName == asmRef.FullName)
                {
                    listToRemove.Add(mod);
                }
            }
            foreach (var item in listToRemove)
            {
                modder.DependencyMap[modder.Module].Remove(item);
            }
            modder.RelinkModuleMap[asmRef.Name] = newModule;
            modder.Log("[FortRise] Replacing assembly reference " + asmRef.FullName + " -> " + newRef.FullName);
        }

        return !hasNewRef;
    }


    private static bool RelinkAgainstFNA(MonoModder modder)
    {
        try
        {
            // Check if the module references either XNA or FNA
            bool proceed = false;
            foreach (var asm in modder.Module.AssemblyReferences)
            {
                if (asm.Name == "FNA" || asm.Name.StartsWith("Microsoft.Xna.Framework"))
                {
                    proceed = true;
                    break;
                }
            }
            if (!proceed)
                return false;
            // if (!modder.Module.AssemblyReferences.Any(asmRef => asmRef.Name == "FNA" || asmRef.Name.StartsWith("Microsoft.Xna.Framework")))
            //     return false;

            // Replace XNA assembly references with FNA ones
            bool didReplaceXNA = ReplaceAssemblyRefs(MonoModRule.Modder, GetRulesAssemblyRef("FNA"));

            // Ensure that FNA.dll can be loaded
            if (MonoModRule.Modder.FindType("Microsoft.Xna.Framework.Game")?.SafeResolve() == null)
                throw new Exception("Failed to resolve Microsoft.Xna.Framework.Game");

            return didReplaceXNA;
        }
        catch
        {
            Console.WriteLine("[FortRise] Cannot be Relinked to FNA");
            return false;
        }
    }

    public static void SetsRequiredMembersMethod(ILContext ctx, CustomAttribute attrib)
    {
        var obsoleteAttributeRef = ctx.Module.ImportReference(
            typeof(SetsRequiredMembersAttribute)
        .GetConstructor([]));
        var setsRequiredMember = new CustomAttribute(obsoleteAttributeRef);
        ctx.Method.CustomAttributes.Add(setsRequiredMember);
    }

    public static void ObsoletePatch(ILContext ctx, CustomAttribute attrib)
    {
        string strArg = attrib.ConstructorArguments[0].Value as string;
        var typeRef = ctx.Module.ImportReference(
            typeof(System.String));
        var obsoleteAttributeRef = ctx.Module.ImportReference(
            typeof(System.ObsoleteAttribute)
        .GetConstructor(new Type[1] { typeof(System.String) }));
        var obsolete = new CustomAttribute(obsoleteAttributeRef);
        obsolete.ConstructorArguments.Add(new CustomAttributeArgument(typeRef, strArg));
        ctx.Method.CustomAttributes.Add(obsolete);
    }

    public static void PatchFlags(ILContext ctx, CustomAttribute attrib)
    {
        var IsWindows = ctx.Module.GetType("FortRise.RiseCore").FindProperty("IsWindows").SetMethod;
        var IsSteam = ctx.Module.GetType("FortRise.RiseCore").FindProperty("IsSteam").SetMethod;
        var cursor = new ILCursor(ctx);

        if (MonoModRules.IsWindows)
            cursor.Emit(OpCodes.Ldc_I4_1);
        else
            cursor.Emit(OpCodes.Ldc_I4_0);

        cursor.Emit(OpCodes.Call, IsWindows);

        if (MonoModRules.IsSteam)
            cursor.Emit(OpCodes.Ldc_I4_1);
        else
            cursor.Emit(OpCodes.Ldc_I4_0);
        cursor.Emit(OpCodes.Call, IsSteam);
    }

    public static void PatchDarkWorldLevelSelectOverlayCtor(ILContext ctx, CustomAttribute attrib)
    {
        var TowerFall_MapScene = ctx.Module.Assembly.MainModule.GetType("TowerFall", "MapScene");
        var Selection = TowerFall_MapScene.FindField("Selection");

        var TowerFall_MapButton = ctx.Module.Assembly.MainModule.GetType("TowerFall", "MapButton");
        var get_Data = TowerFall_MapButton.FindMethod("TowerFall.TowerMapData get_Data()", false);

        var cursor = new ILCursor(ctx);
        var label = ctx.DefineLabel();
        cursor.GotoNext(MoveType.After, instr => instr.MatchStfld("TowerFall.DarkWorldLevelSelectOverlay", "drawStatsLerp"));

        cursor.Emit(OpCodes.Ldarg_1);
        cursor.Emit(OpCodes.Ldfld, Selection);
        cursor.Emit(OpCodes.Callvirt, get_Data);

        cursor.GotoNext(MoveType.After, instr => instr.MatchStfld("TowerFall.DarkWorldLevelSelectOverlay", "statsID"));
        cursor.MarkLabel(label);
        cursor.GotoPrev(MoveType.After, instr => instr.MatchCallvirt(get_Data));
        cursor.Emit(OpCodes.Brfalse_S, label);
    }

    public static void PostProcessMacros(MonoModder modder) { }

    // https://github.com/EverestAPI/Everest/blob/f4545220fe22ed3f752e358741befe9cc7546234/Celeste.Mod.mm/MonoModRules.cs
    // This is to fix the Enumerators can't be decompiled
    public static void FixEnumeratorDecompile(MonoModder modder, TypeDefinition type)
    {
        foreach (MethodDefinition method in type.Methods)
        {
            new ILContext(method).Invoke(il =>
            {
                ILCursor cursor = new ILCursor(il);
                while (cursor.TryGotoNext(instr => instr.MatchCallvirt(out MethodReference m) &&
                    (m.Name is "System.Collections.IEnumerable.GetEnumerator" or "System.IDisposable.Dispose" ||
                        m.Name.StartsWith("<>m__Finally")))
                )
                {
                    cursor.Next.OpCode = OpCodes.Call;
                }
            });
        }
    }

    /*
    The game is made on Net Framework 4.0, which means it doesn't have IteratorStateMachine.
    By doing this, we can easily hook up the enumerators via GetStateMachineTarget() from MonoMod when using hooks.
    */
    private static void AddIteratorStateMachineAttribute(MonoModder modder, MethodDefinition method)
    {
        var moveNext = method.GetEnumeratorMoveNext();
        if (moveNext == null)
            return;

        var typeRef = modder.Module.ImportReference(
            typeof(System.Type));
        var impl = modder.Module.ImportReference(
            typeof(System.Runtime.CompilerServices.IteratorStateMachineAttribute)
            .GetConstructor(new Type[1] { typeof(Type) }));
        var customAttribute = new CustomAttribute(impl);
        var targetType = moveNext.DeclaringType;
        customAttribute.ConstructorArguments.Add(new CustomAttributeArgument(typeRef, targetType));
        method.CustomAttributes.Add(customAttribute);
    }

    private static void PostProcessor(MonoModder modder)
    {
        foreach (var type in modder.Module.Types)
        {
            PostProcessType(modder, type);

            // remove the GameStats selected fields for compatibility purposes.
            if (isV1331 && type.FullName == "TowerFall.GameStats")
            {
                string[] fields = [
                    "ArrowsShot",
                    "TimesLaunched",
                    "TotalVersusKills",
                    "MatchesPlayed",
                    "RoundsPlayed",
                    "ArrowsCollected",
                    "ArrowsCaught",
                    "TreasuresTaken",
                    "Dodges",
                    "Jumps",
                    "VersusRandomPlays"
                ];

                for (int i = 0; i < fields.Length; i += 1)
                {
                    var field = type.FindField(fields[i]);
                    type.Fields.Remove(field);
                }
            }
        }
    }

    private static void PostProcessType(MonoModder modder, TypeDefinition type)
    {
        if (type.IsCompilerGeneratedEnumerator() && !IsMod)
        {
            FixEnumeratorDecompile(modder, type);
        }
        foreach (MethodDefinition method in type.Methods)
        {
            method.FixShortLongOps();

            if (!method.HasCustomAttribute("System.Runtime.CompilerServices.IteratorStateMachineAttribute") && !IsMod)
            {
                AddIteratorStateMachineAttribute(modder, method);
            }
        }
        foreach (TypeDefinition nested in type.NestedTypes)
        {
            PostProcessType(modder, nested);
        }
    }


    public record struct MethodParamIdentity(string Name, int Index, bool ByRef);
    public record struct ParameterArgument(string Name, int Index, bool ByRef, bool OrigByRef);


    public static void PatchPrefix(ILContext prefixCtx, CustomAttribute attrib)
    {
        Dictionary<string, MethodParamIdentity> identities = new Dictionary<string, MethodParamIdentity>();
        string methodName = (string)attrib.ConstructorArguments[0].Value;

        var origMethod = prefixCtx.Method.DeclaringType.FindMethod(methodName);

        bool isStatic = origMethod.IsStatic;
        bool isUserStatic = prefixCtx.Method.IsStatic;

        var parameters = origMethod.Parameters;
        for (int i = 0; i < parameters.Count; i++)
        {
            string name = parameters[i].Name;
            int index = i;
            if (!isStatic)
            {
                index += 1;
            }
            identities.Add(name, new MethodParamIdentity(name, index, parameters[i].ParameterType.IsByReference));
        }

        bool canCallOriginalOrNot = prefixCtx.Method.ReturnType.FullName == prefixCtx.Module.TypeSystem.Boolean.FullName;
        bool hasReturnValue = origMethod.ReturnType.FullName != prefixCtx.Module.TypeSystem.Void.FullName;

        using var ctx = new ILContext(origMethod);
        ctx.Invoke(il =>
        {
            var cursor = new ILCursor(il);
            cursor.Goto(0);

            var varParam = CompareAndBuildParameter(identities, prefixCtx.Method);
            VariableDefinition retVal = null;
            bool usesResult = varParam.Any(p => p.Name == "__result");
            if (usesResult)
            {
                if (!hasReturnValue)
                {
                    throw new Exception("__result is not supported in 'prefix' without a return type.");
                }
                var retType = il.Module.ImportReference(origMethod.ReturnType);
                retVal = new VariableDefinition(retType);
                cursor.IL.Body.Variables.Add(retVal);
                origMethod.Body.InitLocals = true;
                EmitDefaultValue(cursor, retType);
                cursor.Emit(OpCodes.Stloc, retVal);
            }

            if (!isUserStatic)
            {
                cursor.Emit(OpCodes.Ldarg_0);
            }

            for (int i = 0; i < varParam.Count; i++)
            {
                var p = varParam[i];
                if (p.Name == "__result")
                {
                    if (p.ByRef)
                    {
                        cursor.Emit(OpCodes.Ldloca, retVal);
                    }
                    else
                    {
                        cursor.Emit(OpCodes.Ldloc, retVal);
                    }
                    continue;
                }
                if (p.ByRef && !p.OrigByRef)
                {
                    cursor.Emit(OpCodes.Ldarga, (ushort)p.Index);
                    continue;
                }
                cursor.Emit(OpCodes.Ldarg, (ushort)p.Index);
            }

            if (isUserStatic)
            {
                cursor.Emit(OpCodes.Call, prefixCtx.Method);
            }
            else
            {
                cursor.Emit(OpCodes.Callvirt, prefixCtx.Method);
            }

            if (canCallOriginalOrNot)
            {
                var continueLabel = cursor.DefineLabel();
                cursor.Emit(OpCodes.Brtrue, continueLabel);

                if (hasReturnValue)
                {
                    if (retVal != null)
                    {
                        cursor.Emit(OpCodes.Ldloc, retVal);
                    }
                    else
                    {
                        var retType = il.Module.ImportReference(origMethod.ReturnType);
                        EmitDefaultValue(cursor, retType);
                    }
                }

                cursor.Emit(OpCodes.Ret);
                cursor.MarkLabel(continueLabel);
            }
        });
    }

    private static void EmitDefaultValue(ILCursor cursor, TypeReference type)
    {
        if (!type.IsValueType && !type.IsGenericParameter)
        {
            cursor.Emit(OpCodes.Ldnull);
            return;
        }

        switch (type.MetadataType)
        {
            case MetadataType.Boolean:
            case MetadataType.Byte:
            case MetadataType.SByte:
            case MetadataType.Char:
            case MetadataType.Int16:
            case MetadataType.UInt16:
            case MetadataType.Int32:
            case MetadataType.UInt32:
                cursor.Emit(OpCodes.Ldc_I4_0);
                return;
            case MetadataType.Int64:
            case MetadataType.UInt64:
                cursor.Emit(OpCodes.Ldc_I4_0);
                cursor.Emit(OpCodes.Conv_I8);
                return;
            case MetadataType.Single:
                cursor.Emit(OpCodes.Ldc_R4, 0f);
                return;
            case MetadataType.Double:
                cursor.Emit(OpCodes.Ldc_R8, 0d);
                return;
            default:
                var defaultLocal = new VariableDefinition(type);
                cursor.IL.Body.Variables.Add(defaultLocal);
                cursor.Method.Body.InitLocals = true;
                cursor.Emit(OpCodes.Ldloca, defaultLocal);
                cursor.Emit(OpCodes.Initobj, type);
                cursor.Emit(OpCodes.Ldloc, defaultLocal);
                return;
        }
    }

    public static void PatchPostfix(ILContext postfixCtx, CustomAttribute attrib)
    {
        Dictionary<string, MethodParamIdentity> identities = new Dictionary<string, MethodParamIdentity>();
        string methodName = (string)attrib.ConstructorArguments[0].Value;

        var origMethod = postfixCtx.Method.DeclaringType.FindMethod(methodName);

        bool isStatic = origMethod.IsStatic;
        bool isUserStatic = postfixCtx.Method.IsStatic;

        var parameters = origMethod.Parameters;
        for (int i = 0; i < parameters.Count; i++)
        {
            string name = parameters[i].Name;
            int index = i;
            if (!isStatic)
            {
                index += 1;
            }
            identities.Add(name, new MethodParamIdentity(name, index, parameters[i].ParameterType.IsByReference));
        }

        var ctx = new ILContext(origMethod);

        var cursor = new ILCursor(ctx);

        int current = cursor.Instrs.Count - 1;

        cursor.Index = current;
        // idk if this is a good idea, but we need to retarget the labels that is referencing the ret
        // to make sure that the label is correct

        var lastNext = cursor.Next;

        if (!isUserStatic)
        {
            cursor.Emit(OpCodes.Ldarg_0);
        }

        VariableDefinition retVal = null;
        if (origMethod.ReturnType.FullName == postfixCtx.Module.TypeSystem.Void.FullName)
        {
            var varParamVoid = CompareAndBuildParameter(identities, postfixCtx.Method);
            for (int i = 0; i < varParamVoid.Count; i++)
            {
                var p = varParamVoid[i];
                if (p.Name == "__result")
                {
                    throw new Exception("__result is not supported in 'postfix' without a return type.");
                }
                cursor.Emit(OpCodes.Ldarg, (ushort)p.Index);
            }

            if (isUserStatic)
            {
                cursor.Emit(OpCodes.Call, postfixCtx.Method);
            }
            else
            {
                cursor.Emit(OpCodes.Callvirt, postfixCtx.Method);
            }
        }
        else
        {
            retVal = new VariableDefinition(ctx.Module.ImportReference(origMethod.ReturnType));
            cursor.IL.Body.Variables.Add(retVal);

            cursor.Emit(OpCodes.Stloc, retVal);

            var varParam = CompareAndBuildParameter(identities, postfixCtx.Method);
            for (int i = 0; i < varParam.Count; i++)
            {
                var p = varParam[i];
                if (p.Name == "__result")
                {
                    if (p.ByRef)
                    {
                        cursor.Emit(OpCodes.Ldloca, retVal);
                    }
                    else
                    {
                        cursor.Emit(OpCodes.Ldloc, retVal);
                    }
                }
                else
                {
                    if (p.ByRef && !p.OrigByRef)
                    {
                        cursor.Emit(OpCodes.Ldarga, (ushort)p.Index);
                    }
                    else
                    {
                        cursor.Emit(OpCodes.Ldarg, (ushort)p.Index);
                    }
                }
            }

            if (isUserStatic)
            {
                cursor.Emit(OpCodes.Call, postfixCtx.Method);
            }
            else
            {
                cursor.Emit(OpCodes.Callvirt, postfixCtx.Method);
            }
        }
        cursor.Remove();

        cursor.Instrs.Insert(current, lastNext);
        lastNext.OpCode = OpCodes.Nop;
        if (ctx.Method.ReturnType.FullName != "System.Void" && retVal != null)
        {
            cursor.Emit(OpCodes.Ldloc, retVal);
        }
        
        cursor.Emit(OpCodes.Ret);
    }

    private static List<ParameterArgument> CompareAndBuildParameter(Dictionary<string, MethodParamIdentity> identities, MethodDefinition method)
    {
        var list = new List<ParameterArgument>();
        var parameters = method.Parameters;
        for (int i = 0; i < parameters.Count; i++)
        {
            var p = parameters[i];
            string name = p.Name!;
            bool byRef = p.ParameterType.IsByReference;
            if (identities.TryGetValue(parameters[i].Name!, out MethodParamIdentity val))
            {
                list.Add(new ParameterArgument(name, val.Index, byRef, val.ByRef));
                continue;
            }

            if (name == "__instance")
            {
                list.Add(new ParameterArgument("__instance", 0, byRef, false));
                continue;
            }

            if (name == "__result")
            {
                list.Add(new ParameterArgument("__result", 0, byRef, false));
                continue;
            }

            if (name == "__exception")
            {
                list.Add(new ParameterArgument("__exception", 0, byRef, false));
                continue;
            }

            throw new Exception($"Parameter name: '{parameters[i].Name}' does not exists on method '{method.Name}'");
        }

        return list;
    }
}
