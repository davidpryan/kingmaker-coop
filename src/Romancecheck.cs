using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Risk #26 of docs/risks/walkthrough-late.md (switch "romancecheck"), free of game types. Romance is a set of exact-value
    /// counters (Tristian: exactly 59, 60, 100; Nyrissa 30/70/80; Maegar 30/60), so one point of difference between the copies
    /// blocks the next stage on one copy. A counter (BlueprintRomanceCounter, read from the IL) is three unlockable flags, CounterFlag (the value), MinValueFlag and MaxValueFlag, and "story.flags" already compares
    /// every flag by exact value and repairs the joined copy towards the host's (the host's game is the truth; a joined copy
    /// never runs the romance actions' outcomes itself). This part adds what that key cannot say: a report-only key,
    /// "info.story.romance", that lists the romance counters on each copy by name, so a difference is named ("Tristian: 59 / 60")
    /// instead of hiding inside a hash, and the game run shows which flags the counters really are.
    /// An "info." key is never counted as a difference and never loads a save.
    /// </summary>
    public static class Romancecheck
    {
        public const string Key = "info.story.romance";
        public const int MaxEntries = 60;

        /// <summary>Whether a flag or counter name looks like a romance counter (the game run's first question: where does it live).</summary>
        public static bool LooksLikeRomance(string name)
        {
            return !string.IsNullOrEmpty(name) && name.IndexOf("romance", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "?";
            return s.Replace(';', ',').Replace('=', ':').Replace('|', '/').Trim();
        }

        /// <summary>The key's value: "name=value" entries sorted and capped; "" when there are none.</summary>
        public static string Text(IEnumerable<KeyValuePair<string, string>> counters)
        {
            if (counters == null) return "";
            return string.Join(";", counters.Select(kv => Clean(kv.Key) + "=" + Clean(kv.Value)).Distinct().OrderBy(x => x, StringComparer.Ordinal).Take(MaxEntries).ToArray());
        }

        static Dictionary<string, string> Parse(string text)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(text)) return d;
            foreach (string e in text.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = e.LastIndexOf('=');
                if (eq > 0) d[e.Substring(0, eq)] = e.Substring(eq + 1);
            }
            return d;
        }

        /// <summary>Counters that differ between the host's text and this copy's, or exist on one side only ("name: host / here").</summary>
        public static List<string> Differences(string host, string mine)
        {
            Dictionary<string, string> h = Parse(host), m = Parse(mine);
            var list = new List<string>();
            foreach (string name in h.Keys.Union(m.Keys).OrderBy(x => x, StringComparer.Ordinal))
            {
                string a, b;
                h.TryGetValue(name, out a); m.TryGetValue(name, out b);
                if (a != b) list.Add(name + ": " + (a ?? "-") + " / " + (b ?? "-"));
            }
            return list;
        }

        /// <summary>The report line, or null when they agree or one side lists none. Says why one point matters.</summary>
        public static string Report(string host, string mine)
        {
            if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(mine)) return null;
            var diff = Differences(host, mine);
            if (diff.Count == 0) return null;
            return "Co-op: romance counters differ from the host's (report only; story.flags repairs them; stages need exact values, so one point blocks the next scene): "
                + string.Join("; ", diff.Take(8).ToArray()) + (diff.Count > 8 ? "; ..." : "");
        }

        /// <summary>The flags of a repair that would reach the joined copy: romance counters among the given host flags (name to value) that differ from the local ones.</summary>
        public static List<string> CountersToRepair(IDictionary<string, string> hostFlags, IDictionary<string, string> localFlags)
        {
            var list = new List<string>();
            if (hostFlags == null) return list;
            foreach (var kv in hostFlags.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                if (!LooksLikeRomance(kv.Key)) continue;
                string mine;
                if (localFlags == null || !localFlags.TryGetValue(kv.Key, out mine) || mine != kv.Value) list.Add(kv.Key);
            }
            return list;
        }
    }
}
