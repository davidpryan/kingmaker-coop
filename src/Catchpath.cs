using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "catchpath" (PC runs q886, q906b, 2026-12-09/10: camp-watch, rest-encounter, rng-gens failed three runs in a
    /// row). The mod announced a camp's attackers from a hook on RestController.StartRandomEncounter, but the night's
    /// ambush in an area never goes through it: TryRollRandomEncounter spawns, places and starts the fight itself
    /// [IL 2.1.7b]. StartRandomEncounter is only the hunting critical-fail path. Every night ambush was missed, and
    /// "the camp ends before the attack" was patched three times instead.
    ///
    /// The mistake was a guess about the game's call path. A catch rule makes it a check: "every method of the game that
    /// calls <c>Target</c> is hooked with <c>Prefix</c>". tools/hook-inventory reads the game's IL and writes, for each
    /// rule's target, the game methods that call it (hooks/callers-&lt;version&gt;.txt, committed beside the hook list);
    /// <see cref="Check"/> compares those callers with the hook list. A new caller in another game version, or a hook on
    /// the wrong method, fails tests/CatchpathTest.cs and the hook inventory (so tools/build-mcs.sh) instead of a PC run.
    /// A caller that is on purpose not hooked is listed in <see cref="CatchRule.Except"/> with its reason.
    /// </summary>
    public sealed class CatchRule
    {
        public string Name, TargetType, TargetMember, Prefix;
        /// <summary>Callers (hook-list keys) that may stay unhooked, each with why.</summary>
        public readonly Dictionary<string, string> Except = new Dictionary<string, string>(StringComparer.Ordinal);
        public CatchRule(string name, string targetType, string targetMember, string prefix)
        { Name = name; TargetType = targetType; TargetMember = targetMember; Prefix = prefix; }
        /// <summary>All overloads of the member: "Namespace.Type::Member".</summary>
        public string Target { get { return TargetType + "::" + TargetMember; } }
        public CatchRule Unhooked(string callerKey, string why) { Except[callerKey] = why; return this; }
    }

    public static class Catchpaths
    {
        public const int Format = 1;

        public static readonly List<CatchRule> Rules = new List<CatchRule>
        {
            // Campunits (#211) and campnote (#212): the joined players hear of a camp attack and make its units only from
            // the prefix/postfix pair CampEncounterPrefix/CampEncounterPostfix (GameBridge.BeforeCampEncounter/AfterCampEncounter).
            new CatchRule("camp attackers (campunits, campnote)", "Kingmaker.Controllers.GlobalMap.RandomEncounterUnitSelector", "SpawnCampRandomEncounter", "CampEncounterPrefix"),
        };

        /// <summary>The callers file: "T target n" once per rule target, then "C target caller" per caller.</summary>
        public static string ToText(string game, string made, IDictionary<string, List<string>> callers)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("# Kingmaker Co-op: the game methods that call each catch rule's target (src/Catchpath.cs).\n");
            sb.Append("# Made by tools/hook-inventory from the game's IL (do not edit by hand); read by tests/CatchpathTest.cs.\n");
            sb.Append("format\t" + Format + "\n").Append("game\t" + game + "\n").Append("made\t" + made + "\n");
            foreach (var kv in callers.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                var list = kv.Value.Distinct().OrderBy(c => c, StringComparer.Ordinal).ToList();
                sb.Append("T\t" + kv.Key + "\t" + list.Count + "\n");
                foreach (string c in list) sb.Append("C\t" + kv.Key + "\t" + c + "\n");
            }
            return sb.ToString();
        }

        /// <summary>Target -> its callers (hook-list keys). A target with a T line and no caller maps to an empty list.</summary>
        public static Dictionary<string, List<string>> Parse(string text)
        {
            var d = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (string raw in (text ?? "").Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line == "" || line.StartsWith("#")) continue;
                string[] f = line.Split('\t');
                if (f.Length < 2) continue;
                List<string> list;
                if (!d.TryGetValue(f[1], out list) && (f[0] == "T" || f[0] == "C")) d[f[1]] = list = new List<string>();
                if (f[0] == "C" && f.Length > 2) list.Add(f[2]);
            }
            return d;
        }

        /// <summary>The problems (empty: every caller of every target is hooked with the rule's prefix, or excepted).</summary>
        public static List<string> Check(IEnumerable<CatchRule> rules, IDictionary<string, List<string>> callers, HookManifest hooks)
        {
            var problems = new List<string>();
            foreach (CatchRule r in rules)
            {
                List<string> list;
                if (callers == null || !callers.TryGetValue(r.Target, out list))
                { problems.Add(r.Name + ": no callers of " + r.Target + " are listed (run tools/regen.sh <Managed>; it writes hooks/callers-<version>.txt)"); continue; }
                if (list.Count == 0) { problems.Add(r.Name + ": the game has no caller of " + r.Target + " (renamed or gone? the rule is out of date)"); continue; }
                foreach (string caller in list)
                {
                    if (r.Except.ContainsKey(caller)) continue;
                    bool hooked = hooks != null && hooks.Entries.Any(e => e.Kind == "H" && e.Key == caller && Patches(e.Src).Contains(r.Prefix));
                    if (!hooked) problems.Add(r.Name + ": " + caller + " calls " + r.Target + " but is not hooked with " + r.Prefix
                        + " (hook it in src/Main.cs, or list it in the rule's Unhooked with the reason)");
                }
                foreach (string ex in r.Except.Keys)
                    if (!list.Contains(ex)) problems.Add(r.Name + ": the exception " + ex + " no longer calls " + r.Target + " (remove it)");
            }
            return problems;
        }

        /// <summary>The patch method names of a hook line's src ("hook T::M(args) Prefix/Postfix").</summary>
        static List<string> Patches(string src)
        {
            if (string.IsNullOrEmpty(src)) return new List<string>();
            string last = src.Split(' ').Last();
            return last.Split('/').ToList();
        }
    }
}
