// Issue #5: lists the game types that the mod's classes need when the class itself loads, and fails on any that is
// not on the core list below. Not part of the mod. Reads the assemblies with reflection only (nothing is run).
//
// Why: Mono resolves the type of every field of a class (static or instance, including generic arguments, and the
// delegate caches that mcs adds to the class for each lambda or method group that captures nothing) the first time
// the class is used. If one of those game types is missing in a game build, the whole class fails with a
// TypeLoadException, and for GameBridge or Main that is the whole mod. A game type used only inside a method body or
// a method signature fails only that method, when it is first called, so Safely(...) and the callers' try/catch
// contain it (checked with Mono 6.8 on a two-assembly test: field -> class fails; holder field, boxed field with a
// typed property, method signature -> only that call fails).
//
// Rule for feature code: keep feature-only game types out of class-level positions of GameBridge, Main and Hooks:
//   - a field: type it `object` and read it through a private property of the real type (see GameBridge.Turns.cs);
//   - a lambda or method group whose delegate type names a feature-only game type: write it as a named static
//     method wrapped in an explicit `new Func<...>(Method)` (mcs caches neither), or keep it in a nested class.
// Usage: tools/coretypes/run.sh "<Managed folder>" "<folder with 0Harmony12.dll>" "<folder with UnityModManager.dll>" [mod dll]
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

static class CoreTypes
{
    // The game types without which no part of the mod can run (entities, items, saves, unit commands, conversations,
    // area travel, buffs in the snapshot, Steam). A missing one should and does stop the mod.
    static readonly string[] Core =
    {
        "Kingmaker.EntitySystem.Entities.UnitEntityData", "Kingmaker.EntitySystem.Entities.UnitReference",
        "Kingmaker.EntitySystem.Entities.MapObjectEntityData", "Kingmaker.EntitySystem.Persistence.SaveInfo",
        "Kingmaker.Items.ItemEntity", "Kingmaker.Items.ItemsCollection", "Kingmaker.Items.Slots.ItemSlot",
        "Kingmaker.UnitLogic.Commands.UnitCommands", "Kingmaker.UnitLogic.Commands.Base.UnitCommand",
        "Kingmaker.UnitLogic.Buffs.Blueprints.BlueprintBuff",
        "Kingmaker.DialogSystem.Blueprints.BlueprintDialog", "Kingmaker.DialogSystem.Blueprints.BlueprintCueBase",
        "Kingmaker.DialogSystem.Blueprints.BlueprintAnswer",
        "Kingmaker.View.MapObjects.AreaTransition", "Kingmaker.View.MapObjects.InteractionComponent",
    };
    // Classes that load with the mod (a failure there stops everything).
    static readonly string[] Roots = { "KingmakerCoop.GameBridge", "KingmakerCoop.Main", "KingmakerCoop.Hooks" };

    static Assembly _mod;
    static bool IsGame(Type t)
    {
        string n = t.Assembly.GetName().Name;
        return n == "Assembly-CSharp" || n == "Assembly-CSharp-firstpass";
    }
    static void GameTypes(Type t, HashSet<Type> into)
    {
        if (t == null || t.IsGenericParameter) return;
        if (t.HasElementType) { GameTypes(t.GetElementType(), into); return; }
        if (t.IsGenericType && !t.IsGenericTypeDefinition) { foreach (Type a in t.GetGenericArguments()) GameTypes(a, into); GameTypes(t.GetGenericTypeDefinition(), into); return; }
        if (IsGame(t)) into.Add(t);
        else if (t.Assembly == _mod && t.IsValueType && !t.IsEnum) foreach (FieldInfo f in t.GetFields(All)) GameTypes(f.FieldType, into); // a struct field needs its layout
    }
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    static int Main(string[] args)
    {
        if (args.Length < 4) { Console.WriteLine("usage: coretypes.exe <Managed> <harmony folder> <umm folder> <mod dll>"); return 2; }
        var dirs = new[] { args[0], args[1], args[2] };
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            foreach (string d in dirs) { string p = Path.Combine(d, new AssemblyName(e.Name).Name + ".dll"); if (File.Exists(p)) return Assembly.LoadFrom(p); }
            return null;
        };
        _mod = Assembly.LoadFrom(args[3]);
        var core = new HashSet<string>(Core);
        var ops = new Dictionary<short, OpCode>();
        foreach (FieldInfo f in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)) { var o = (OpCode)f.GetValue(null); ops[o.Value] = o; }
        int bad = 0; var coreSeen = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string root in Roots)
        {
            Type t = _mod.GetType(root, false);
            if (t == null) { Console.WriteLine("(no " + root + ")"); continue; }
            var where = new List<KeyValuePair<string, HashSet<Type>>>();
            foreach (FieldInfo f in t.GetFields(All)) { var s = new HashSet<Type>(); GameTypes(f.FieldType, s); if (s.Count > 0) where.Add(new KeyValuePair<string, HashSet<Type>>("field " + f.Name, s)); }
            { var s = new HashSet<Type>(); GameTypes(t.BaseType, s); foreach (Type i in t.GetInterfaces()) GameTypes(i, s); if (s.Count > 0) where.Add(new KeyValuePair<string, HashSet<Type>>("base or interface", s)); }
            foreach (var w in where)
                foreach (Type g in w.Value.OrderBy(x => x.FullName, StringComparer.Ordinal))
                {
                    if (core.Contains(g.FullName)) { coreSeen.Add(g.FullName); continue; }
                    bad++;
                    string user = w.Key.StartsWith("field <>f__") ? " (compiler delegate cache; used in " + CacheUsers(t, w.Key.Substring(6), ops) + ")" : "";
                    Console.WriteLine("NOT CORE  " + root + " " + w.Key + ": " + g.FullName + user);
                }
        }
        Console.WriteLine("Core game types the mod's root classes need at load (" + coreSeen.Count + "):");
        foreach (string c in coreSeen) Console.WriteLine("  " + c);
        Console.WriteLine(bad == 0 ? "coretypes: ok, no feature-only game type at class level" : "coretypes: " + bad + " feature-only game type(s) at class level (see the rule at the top of tools/coretypes/CoreTypes.cs)");
        return bad == 0 ? 0 : 1;
    }

    // The methods whose IL reads or writes a compiler cache field (to find the lambda in the source).
    static string CacheUsers(Type t, string field, Dictionary<short, OpCode> ops)
    {
        var users = new SortedSet<string>(StringComparer.Ordinal);
        foreach (MethodBase m in t.GetMethods(All).Cast<MethodBase>().Concat(t.GetConstructors(All)))
        {
            MethodBody body; try { body = m.GetMethodBody(); } catch { continue; }
            if (body == null) continue;
            byte[] il = body.GetILAsByteArray(); int i = 0;
            while (i < il.Length)
            {
                short v = il[i++]; if (v == 0xFE) v = (short)(0xFE00 | il[i++]);
                OpCode o; if (!ops.TryGetValue(v, out o)) break;
                int size = 0;
                switch (o.OperandType)
                {
                    case OperandType.InlineNone: break;
                    case OperandType.ShortInlineBrTarget: case OperandType.ShortInlineI: case OperandType.ShortInlineVar: size = 1; break;
                    case OperandType.InlineVar: size = 2; break;
                    case OperandType.InlineI8: case OperandType.InlineR: size = 8; break;
                    case OperandType.InlineSwitch: size = 4 + 4 * BitConverter.ToInt32(il, i); break;
                    default: size = 4; break;
                }
                if (o.OperandType == OperandType.InlineField)
                {
                    try { FieldInfo f = m.Module.ResolveField(BitConverter.ToInt32(il, i)); if (f.Name == field && f.DeclaringType == t) users.Add(m.Name); } catch { }
                }
                i += size;
            }
        }
        return users.Count == 0 ? "?" : string.Join(", ", users);
    }
}
