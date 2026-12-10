// Thread "game code in the cloud" (docs/fast-verification.md, D): makes scratch copies of the game's dlls that run
// under plain Mono with no Unity engine. Never run on the game install; never commit the output.
//   mono prep.exe <Managed> <outdir> <datadir>
// 1. Every native method (internal call or P/Invoke) of every non-system dll returns an empty value; the
//    Application.*Path getters return <datadir>; Scene.GetIsLoadedInternal returns true.
// 2. Assembly-CSharp: Kingmaker.Game's static constructor does nothing and Game.Instance returns a settable static
//    field (__Stand); ResourcesLibrary.TryGetBlueprint(string) calls the settable hook ResourcesLibrary.__Hook
//    (Func<string, Type, BlueprintScriptableObject>), with the type the save reader expects when it is the caller.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

static class Prep
{
    static readonly HashSet<string> System_ = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
        "mscorlib.dll", "System.dll", "System.Core.dll", "System.Xml.dll", "System.Configuration.dll", "System.Security.dll",
        "Mono.Security.dll", "Mono.Posix.dll", "System.Xml.Linq.dll", "System.Runtime.Serialization.dll", "System.Net.Http.dll",
        "System.ServiceModel.Internals.dll" };

    static int Main(string[] a)
    {
        if (a.Length < 3) { Console.Error.WriteLine("usage: prep.exe <Managed> <outdir> <datadir>"); return 2; }
        string inDir = a[0], outDir = a[1], data = a[2];
        Directory.CreateDirectory(outDir);
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(inDir);
        int total = 0;
        foreach (string f in Directory.GetFiles(inDir, "*.dll").OrderBy(x => x))
        {
            string name = Path.GetFileName(f);
            if (System_.Contains(name)) continue;
            AssemblyDefinition asm;
            try { asm = AssemblyDefinition.ReadAssembly(f, new ReaderParameters { AssemblyResolver = resolver }); }
            catch (Exception ex) { Console.Error.WriteLine("prep: skip " + name + ": " + ex.Message); continue; }
            ModuleDefinition mod = asm.MainModule;
            int n = 0;
            foreach (TypeDefinition t in mod.GetTypes())
                foreach (MethodDefinition m in t.Methods)
                {
                    if (!m.IsInternalCall && !m.IsPInvokeImpl && !(m.IsRuntime && !t.IsDelegate())) continue;
                    if (m.IsAbstract) continue;
                    m.IsInternalCall = false; m.IsRuntime = false; m.IsIL = true; m.IsManaged = true;
                    if (m.IsPInvokeImpl) { m.IsPInvokeImpl = false; m.PInvokeInfo = null; }
                    m.ImplAttributes &= ~MethodImplAttributes.PreserveSig;
                    bool path = t.FullName == "UnityEngine.Application" && m.Name.StartsWith("get_") && m.Name.EndsWith("Path");
                    // Every scene a save holds counts as loaded (the area section hashes the loaded scenes' entities).
                    bool loaded = t.FullName == "UnityEngine.SceneManagement.Scene" && m.Name == "GetIsLoadedInternal";
                    if (loaded) { m.Body = new MethodBody(m); var il = m.Body.GetILProcessor(); il.Emit(OpCodes.Ldc_I4_1); il.Emit(OpCodes.Ret); }
                    else if (path) { m.Body = new MethodBody(m); var il = m.Body.GetILProcessor(); il.Emit(OpCodes.Ldstr, data); il.Emit(OpCodes.Ret); }
                    else Empty(m);
                    n++;
                }
            if (name == "Assembly-CSharp.dll") GameParts(mod);
            asm.Write(Path.Combine(outDir, name));
            total += n;
            if (n > 0) Console.WriteLine("prep: " + name + ": " + n + " native methods emptied");
        }
        Console.WriteLine("prep: " + total + " native methods emptied in all");
        return 0;
    }

    static bool IsDelegate(this TypeDefinition t) { return t.BaseType != null && (t.BaseType.FullName == "System.MulticastDelegate" || t.BaseType.FullName == "System.Delegate"); }

    /// <summary>The body returns the default of the return type; out parameters are set to their default.</summary>
    static void Empty(MethodDefinition m)
    {
        m.Body = new MethodBody(m);
        ILProcessor il = m.Body.GetILProcessor();
        foreach (ParameterDefinition p in m.Parameters)
            if (p.IsOut && p.ParameterType is ByReferenceType)
            {
                il.Emit(OpCodes.Ldarg, p);
                il.Emit(OpCodes.Initobj, ((ByReferenceType)p.ParameterType).ElementType);
            }
        TypeReference r = m.ReturnType;
        if (r.FullName == "System.Void") { il.Emit(OpCodes.Ret); return; }
        if (r.IsValueType || r.IsGenericParameter)
        {
            var v = new VariableDefinition(r); m.Body.Variables.Add(v); m.Body.InitLocals = true;
            il.Emit(OpCodes.Ldloca, v); il.Emit(OpCodes.Initobj, r); il.Emit(OpCodes.Ldloc, v);
        }
        else il.Emit(OpCodes.Ldnull);
        il.Emit(OpCodes.Ret);
    }

    static TypeDefinition Type(ModuleDefinition mod, string full)
    {
        TypeDefinition t = mod.GetTypes().FirstOrDefault(x => x.FullName == full);
        if (t == null) throw new Exception("prep: no type " + full);
        return t;
    }

    static void GameParts(ModuleDefinition mod)
    {
        // Game: no static set-up; Instance is a plain static field the harness may set.
        TypeDefinition game = Type(mod, "Kingmaker.Game");
        var stand = new FieldDefinition("__Stand", FieldAttributes.Public | FieldAttributes.Static, game);
        game.Fields.Add(stand);
        MethodDefinition cctor = game.Methods.First(x => x.Name == ".cctor");
        cctor.Body = new MethodBody(cctor); cctor.Body.GetILProcessor().Emit(OpCodes.Ret);
        MethodDefinition inst = game.Methods.First(x => x.Name == "get_Instance");
        inst.Body = new MethodBody(inst);
        { var il = inst.Body.GetILProcessor(); il.Emit(OpCodes.Ldsfld, stand); il.Emit(OpCodes.Ret); }

        // ResourcesLibrary.TryGetBlueprint(string) -> __Hook(guid, __Want); __Want is set by the save reader's converter.
        TypeDefinition lib = Type(mod, "Kingmaker.Blueprints.ResourcesLibrary");
        TypeDefinition bso = Type(mod, "Kingmaker.Blueprints.BlueprintScriptableObject");
        TypeReference typeT = mod.ImportReference(typeof(Type));
        var func = new GenericInstanceType(mod.ImportReference(typeof(Func<,,>)));
        func.GenericArguments.Add(mod.TypeSystem.String); func.GenericArguments.Add(typeT); func.GenericArguments.Add(bso);
        var hook = new FieldDefinition("__Hook", FieldAttributes.Public | FieldAttributes.Static, func);
        var want = new FieldDefinition("__Want", FieldAttributes.Public | FieldAttributes.Static, typeT);
        lib.Fields.Add(hook); lib.Fields.Add(want);
        var invoke = new MethodReference("Invoke", mod.TypeSystem.Object, func) { HasThis = true };
        invoke.ReturnType = func.ElementType.GenericParameters[2];
        invoke.Parameters.Add(new ParameterDefinition(func.ElementType.GenericParameters[0]));
        invoke.Parameters.Add(new ParameterDefinition(func.ElementType.GenericParameters[1]));
        MethodDefinition get = lib.Methods.First(x => x.Name == "TryGetBlueprint" && !x.HasGenericParameters && x.Parameters.Count == 1);
        get.Body = new MethodBody(get);
        {
            var il = get.Body.GetILProcessor();
            il.Emit(OpCodes.Ldsfld, hook); il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldsfld, want);
            il.Emit(OpCodes.Ldnull); il.Emit(OpCodes.Stsfld, want);
            il.Emit(OpCodes.Callvirt, invoke); il.Emit(OpCodes.Ret);
        }
        TypeDefinition conv = Type(mod, "Kingmaker.EntitySystem.Persistence.JsonUtility.BlueprintConverter");
        MethodDefinition read = conv.Methods.First(x => x.Name == "ReadJson");
        {
            var il = read.Body.GetILProcessor();
            Instruction first = read.Body.Instructions[0];
            il.InsertBefore(first, il.Create(OpCodes.Ldarg_2));
            il.InsertBefore(first, il.Create(OpCodes.Stsfld, want));
        }
    }
}
