using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Issue #548 (switch "influencecheck"), free of game types. Companion influence (the relationship figure that gates
    /// romance, companion quests and scenes) was never compared between the copies. This is the report-only first step:
    /// the digest key "info.companions.influence" holds one "companion=figure" entry per companion, sorted, and the
    /// state check shows both copies' values (an "info." key is never counted as a difference and never loads a save).
    /// A game run then shows whether the copies drift at all and where the figure lives, before any repair is built.
    /// When the figure lives in an unlockable flag, "story.flags" already covers it and this key only says so.
    /// </summary>
    public static class Influencecheck
    {
        public const string Key = "info.companions.influence";
        public const int MaxEntries = 40;

        /// <summary>One entry as it is written: no separators in the name or the figure.</summary>
        public static string Entry(string name, string figure)
        {
            return Clean(name) + "=" + Clean(figure);
        }

        static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "?";
            return s.Replace(';', ',').Replace('=', ':').Replace('|', '/').Trim();
        }

        /// <summary>The key's value: entries sorted, capped; "" when there are none (this game or save has no figure to read).</summary>
        public static string Text(IEnumerable<KeyValuePair<string, string>> figures)
        {
            if (figures == null) return "";
            return string.Join(";", figures.Select(kv => Entry(kv.Key, kv.Value)).Distinct().OrderBy(x => x, StringComparer.Ordinal).Take(MaxEntries).ToArray());
        }

        static Dictionary<string, string> Parse(string text)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(text)) return d;
            foreach (string e in text.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = e.IndexOf('=');
                if (eq > 0) d[e.Substring(0, eq)] = e.Substring(eq + 1);
            }
            return d;
        }

        /// <summary>The companions whose figure differs between the host's text and this copy's, or exists on one side only ("name: host / here").</summary>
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

        /// <summary>The report line (null when they agree, or when one side has no figures at all: nothing to compare).</summary>
        public static string Report(string host, string mine)
        {
            if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(mine)) return null;
            var diff = Differences(host, mine);
            if (diff.Count == 0) return null;
            return "Co-op: companion influence differs from the host's (report only, #548): " + string.Join("; ", diff.Take(8).ToArray()) + (diff.Count > 8 ? "; ..." : "");
        }

        /// <summary>Whether a member or flag name looks like the figure (the game run's first question: where does it live).</summary>
        public static bool LooksLikeInfluence(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("influence", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("relationship", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
