// Drift sweep (docs/research/unhooked-drift.md), run by tools/driftscan/run.sh: every game method that draws randomness or reads a clock,
// mod's hooks on the way to it. Game-free; needs Mono.Cecil and the game's Assembly-CSharp.dll.
//   mono scan.exe <Assembly-CSharp.dll> <hooks-<ver>.txt>   prints TSV: caller, sources, area, hooked, hooked callers
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

static class Scan
{
    static string Key(MethodReference m) => m.DeclaringType.FullName.Replace('/', '+') + "::" + m.Name;

    static string Source(MethodReference m)
    {
        string t = m.DeclaringType.FullName, n = m.Name;
        if (t == "UnityEngine.Random") return "unity-random." + n.Replace("get_", "");
        if (t == "System.Random") return "system-random." + n;
        if (t == "Kingmaker.Utility.LinqExtensions" && (n == "Random" || n == "WeightedRandom" || n == "Shuffle")) return "linq." + n;
        if (t.StartsWith("Kingmaker.RuleSystem.RulebookEvent/Dice")) return "dice";
        if (t == "UnityEngine.Time" && n != "get_timeScale" && n != "set_timeScale") return "time." + n.Replace("get_", "");
        if (t == "System.DateTime" && (n == "get_Now" || n == "get_UtcNow")) return "wallclock";
        if (t == "System.Environment" && n == "get_TickCount") return "wallclock";
        if (t == "System.Diagnostics.Stopwatch") return "stopwatch";
        if (t == "System.Guid" && n == "NewGuid") return "guid";
        return null;
    }

    static string Area(string type)
    {
        string[] cosmetic = { "Kingmaker.Visual", "Kingmaker.UI", "Kingmaker.Sound", "Kingmaker.View.Animation", "Kingmaker.Assets",
            "Owlcat.Runtime.Visual", "Kingmaker.Utility.UnityExtensions", "Kingmaker.Blueprints.Root.Strings", "Kingmaker.Cheats",
            "Kingmaker.Utility.Profiling", "Kingmaker.Visual.", "Kingmaker.Bundles", "Kingmaker.Localization", "Kingmaker.Logging",
            "Kingmaker.QA", "Kingmaker.Stores", "Kingmaker.ResourceLinks", "Kingmaker.Utility.Reporting", "Kingmaker.TextTools" };
        foreach (var c in cosmetic) if (type.StartsWith(c)) return "cosmetic?";
        if (!type.Contains(".")) return "global";
        return "game";
    }

    static void Walk(TypeDefinition t, List<TypeDefinition> all) { all.Add(t); foreach (var n in t.NestedTypes) Walk(n, all); }

    static void Main(string[] a)
    {
        var asm = AssemblyDefinition.ReadAssembly(a[0]);
        var hooked = new HashSet<string>();
        foreach (var l in File.ReadLines(a[1]))
        {
            if (!l.StartsWith("H\t")) continue;
            var f = l.Split('\t')[2]; int p = f.IndexOf('('); hooked.Add((p > 0 ? f.Substring(0, p) : f).Replace('/', '+'));
        }
        var callers = new Dictionary<string, HashSet<string>>();          // callee -> callers
        var sources = new Dictionary<string, SortedSet<string>>();
        var allTypes = new List<TypeDefinition>();
        foreach (var t in asm.MainModule.Types) Walk(t, allTypes);
        foreach (var t in allTypes)
            foreach (var m in t.Methods)
            {
                if (!m.HasBody) continue;
                string me = Key(m);
                foreach (var ins in m.Body.Instructions)
                {
                    var r = ins.Operand as MethodReference; if (r == null) continue;
                    if (ins.OpCode != OpCodes.Call && ins.OpCode != OpCodes.Callvirt && ins.OpCode != OpCodes.Newobj && ins.OpCode != OpCodes.Ldftn) continue;
                    var s = Source(r); SortedSet<string> ss;
                    if (s != null) { if (!sources.TryGetValue(me, out ss)) sources[me] = ss = new SortedSet<string>(); ss.Add(s); }
                    var k = Key(r); HashSet<string> cs;
                    if (!callers.TryGetValue(k, out cs)) callers[k] = cs = new HashSet<string>();
                    cs.Add(me);
                }
            }
        // nested compiler types: link them to their outer type's methods so walking up crosses lambdas/iterators
        foreach (var t in allTypes)
        {
            if (t.DeclaringType == null || !(t.Name.Contains("<") || t.Name.Contains("c__"))) continue;
            var outer = t.DeclaringType;
            foreach (var m in t.Methods)
            {
                var k = Key(m); HashSet<string> cs;
                if (!callers.TryGetValue(k, out cs)) callers[k] = cs = new HashSet<string>();
                // the outer method name is in the nested type's name for iterators: <Name>c__Iterator0 / <Name>d__0
                string nm = t.Name; int i = nm.IndexOf('<'), j = nm.IndexOf('>');
                string outerName = (i >= 0 && j > i + 1) ? nm.Substring(i + 1, j - i - 1) : null;
                if (outerName != null) cs.Add(outer.FullName.Replace('/', '+') + "::" + outerName);
            }
        }
        if (a.Length > 2)   // extra args: print the direct callers of each named member (Type::Name, nested types with +)
        {
            for (int i = 2; i < a.Length; i++)
            {
                HashSet<string> cs; if (!callers.TryGetValue(a[i], out cs)) { Console.WriteLine(a[i] + "\t(no callers)"); continue; }
                foreach (var c in cs.OrderBy(x => x)) Console.WriteLine(a[i] + "\t" + c + "\t" + (hooked.Contains(c) ? "HOOKED" : "-"));
            }
            return;
        }
        foreach (var kv in sources.OrderBy(k => k.Key))
        {
            string me = kv.Key, type = me.Substring(0, me.IndexOf("::"));
            // walk callers up to depth 5 looking for hooked methods
            var found = new SortedSet<string>(); var seen = new HashSet<string> { me }; var frontier = new List<string> { me };
            for (int d = 0; d < 5 && frontier.Count > 0 && seen.Count < 4000; d++)
            {
                var next = new List<string>();
                foreach (var f in frontier)
                {
                    HashSet<string> cs; if (!callers.TryGetValue(f, out cs)) continue;
                    foreach (var c in cs) if (seen.Add(c)) { if (hooked.Contains(c)) found.Add(c + "@" + (d + 1)); else next.Add(c); }
                }
                frontier = next;
            }
            HashSet<string> dc; int ncall = callers.TryGetValue(me, out dc) ? dc.Count : 0;
            Console.WriteLine(string.Join("\t", me, string.Join(",", kv.Value), Area(type), hooked.Contains(me) ? "HOOKED" : "-",
                ncall, found.Count == 0 ? "-" : string.Join(" ", found.Take(6))));
        }
    }
}
