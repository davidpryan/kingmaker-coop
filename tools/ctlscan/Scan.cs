// Controller and namespace sweep (docs/research/controller-sweep.md), run by tools/ctlscan/run.sh. Game-free; needs
// Mono.Cecil and the game's Assembly-CSharp.dll.
//   mono scan.exe ctl <Assembly-CSharp.dll> <hooks-<ver>.txt> <src dir>   every IController: game modes it is registered
//       for (GameModesFactory.Initialize), hooks on it, whether src/ names it, and what its methods write (rules made,
//       setters, events raised, facts and commands touched). TSV.
//   mono scan.exe ns <Assembly-CSharp.dll> <hooks-<ver>.txt> <src dir>    per game namespace (first three parts): types,
//       methods with a body, types src/ names, hooked members. TSV.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;

static class Scan
{
    static void Walk(TypeDefinition t, List<TypeDefinition> all) { all.Add(t); foreach (var n in t.NestedTypes) Walk(n, all); }

    static bool Implements(TypeDefinition t, string iface)
    {
        for (var c = t; c != null;)
        {
            if (c.Interfaces.Any(i => i.InterfaceType.Name == iface)) return true;
            try { c = c.BaseType == null ? null : c.BaseType.Resolve(); } catch { return false; }
        }
        return false;
    }

    static HashSet<string> SrcWords(string dir)
    {
        var words = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
            foreach (Match m in Regex.Matches(File.ReadAllText(f), "[A-Za-z_][A-Za-z0-9_]*")) words.Add(m.Value);
        return words;
    }

    static List<string> Hooks(string file)
    {
        return File.ReadLines(file).Where(l => l.StartsWith("H\t")).Select(l => l.Split('\t')[2]).ToList();
    }

    static readonly string[] ModeNames = { "None", "Default", "GlobalMap", "Dialog", "Pause", "FullScreenUi", "EscMode", "Cutscene", "Rest",
        "Kingdom", "GameOver", "BugReport", "KingdomSettlement", "CutsceneGlobalMap" };

    /// <summary>Controller type name -> game modes, read from the IL of GameModesFactory.Initialize: each Register call takes the
    /// controllers made (newobj, or X.Instance) since the last one, and a GameModeType[] filled from a static data blob.</summary>
    static Dictionary<string, SortedSet<string>> Modes(AssemblyDefinition asm)
    {
        var result = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        var t = asm.MainModule.Types.FirstOrDefault(x => x.FullName == "Kingmaker.GameModes.GameModesFactory");
        var m = t == null ? null : t.Methods.FirstOrDefault(x => x.Name == "Initialize");
        if (m == null || !m.HasBody) return result;
        var pending = new List<string>(); int[] modes = null; var locals = new Dictionary<int, List<string>>();
        Func<Instruction, int> localIndex = i =>
        {
            string n = i.OpCode.Name; int k = n.IndexOf('.');
            if (k > 0 && n.Length > k + 1 && char.IsDigit(n[k + 1])) return n[k + 1] - '0';
            var v = i.Operand as VariableDefinition; return v == null ? -1 : v.Index;
        };
        foreach (var i in m.Body.Instructions)
        {
            var r = i.Operand as MethodReference;
            if (i.OpCode == OpCodes.Newobj && r != null && (r.DeclaringType.Name.EndsWith("Controller") || r.DeclaringType.Name.EndsWith("Handler"))) pending.Add(r.DeclaringType.Name);
            else if (i.OpCode == OpCodes.Call && r != null && r.Name == "get_Instance" && r.DeclaringType.Name.EndsWith("Controller")) pending.Add(r.DeclaringType.Name);
            else if (i.OpCode.Name.StartsWith("stloc")) { locals[localIndex(i)] = new List<string>(pending); pending.Clear(); }
            else if (i.OpCode.Name.StartsWith("ldloc")) { List<string> l; if (locals.TryGetValue(localIndex(i), out l)) pending.AddRange(l); }
            else if (i.OpCode == OpCodes.Ldtoken && i.Operand is FieldDefinition)
            {
                var b = ((FieldDefinition)i.Operand).InitialValue; modes = new int[b.Length / 4];
                for (int k = 0; k < modes.Length; k++) modes[k] = BitConverter.ToInt32(b, k * 4);
            }
            else if ((i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt) && r != null && r.Name == "Register")
            {
                foreach (var c in pending)
                {
                    SortedSet<string> s; if (!result.TryGetValue(c, out s)) result[c] = s = new SortedSet<string>(StringComparer.Ordinal);
                    if (modes == null) s.Add("all-or-param");
                    else foreach (int x in modes) s.Add(x >= 0 && x < ModeNames.Length ? ModeNames[x] : x.ToString());
                }
                pending.Clear(); modes = null;
            }
        }
        return result;
    }

    static readonly HashSet<string> Calls = new HashSet<string>(StringComparer.Ordinal) { "AddBuff", "RemoveFact", "AddFact", "Kill", "Spend", "Restore",
        "Run", "Trigger", "AddCondition", "RemoveCondition", "RemoveConditionAll", "LoadArea", "Destroy", "SpawnUnit", "Interrupt", "Start", "TryStart", "Stop", "DeleteSave", "Unlock", "SetIsOn" };

    static SortedSet<string> Writes(TypeDefinition top, List<TypeDefinition> all)
    {
        var eff = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var t in all)
        {
            var o = t; while (o.DeclaringType != null) o = o.DeclaringType;
            if (o != top) continue;
            foreach (var m in t.Methods)
            {
                if (!m.HasBody) continue;
                foreach (var i in m.Body.Instructions)
                {
                    var r = i.Operand as MethodReference; var f = i.Operand as FieldReference;
                    if (r != null)
                    {
                        string dn = r.DeclaringType.Name, n = r.Name;
                        if (dn.StartsWith("List") || dn.StartsWith("HashSet") || dn.StartsWith("Dictionary") || dn.Contains("Vector") || dn == "Transform" || dn == "GameObject") continue;
                        if (i.OpCode == OpCodes.Newobj && dn.StartsWith("Rule")) eff.Add("rule " + dn);
                        else if (n.StartsWith("set_")) eff.Add("set " + dn + "." + n.Substring(4));
                        else if (n == "RaiseEvent" && r is GenericInstanceMethod) eff.Add("event " + ((GenericInstanceMethod)r).GenericArguments[0].Name);
                        else if (Calls.Contains(n)) eff.Add("call " + dn + "." + n);
                    }
                    else if (f != null && i.OpCode == OpCodes.Stfld)
                    {
                        string owner = f.DeclaringType.FullName;   // by name: resolving would need the game's other assemblies
                        if (owner != top.FullName && !owner.StartsWith(top.FullName + "/", StringComparison.Ordinal)) eff.Add("stfld " + f.DeclaringType.Name + "." + f.Name);
                    }
                }
            }
        }
        return eff;
    }

    static int Main(string[] a)
    {
        if (a.Length < 4 || (a[0] != "ctl" && a[0] != "ns")) { Console.Error.WriteLine("usage: scan.exe ctl|ns <Assembly-CSharp.dll> <hooks.txt> <src dir>"); return 2; }
        var asm = AssemblyDefinition.ReadAssembly(a[1]);
        var all = new List<TypeDefinition>(); foreach (var t in asm.MainModule.Types) Walk(t, all);
        var hooks = Hooks(a[2]); var words = SrcWords(a[3]);
        if (a[0] == "ctl")
        {
            var modes = Modes(asm);
            Console.WriteLine("controller\tmodes\thooks\tnamed_in_src\twrites");
            foreach (var t in all.Where(t => !t.IsInterface && !t.IsAbstract && t.DeclaringType == null && Implements(t, "IController")).OrderBy(t => t.FullName, StringComparer.Ordinal))
            {
                SortedSet<string> md; string ms = modes.TryGetValue(t.Name, out md) ? string.Join(",", md) : "not-in-factory";
                int h = hooks.Count(x => x.StartsWith(t.FullName.Replace('/', '+') + "::", StringComparison.Ordinal));
                Console.WriteLine(t.FullName + "\t" + ms + "\t" + h + "\t" + (words.Contains(t.Name) ? "yes" : "no") + "\t" + string.Join("; ", Writes(t, all)));
            }
            return 0;
        }
        Console.WriteLine("namespace\ttypes\tmethods\tnamed_in_src\thooked");
        foreach (var g in all.Where(t => t.DeclaringType == null && !t.Name.StartsWith("<")).GroupBy(t => string.Join(".", (t.Namespace ?? "").Split('.').Take(3))).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            string key = g.Key == "" ? "(global)" : g.Key;
            Console.WriteLine(key + "\t" + g.Count() + "\t" + g.Sum(t => t.Methods.Count(m => m.HasBody)) + "\t" + g.Count(t => words.Contains(t.Name)) + "\t"
                + (g.Key == "" ? 0 : hooks.Count(x => x.StartsWith(g.Key + ".", StringComparison.Ordinal))));
        }
        return 0;
    }
}
