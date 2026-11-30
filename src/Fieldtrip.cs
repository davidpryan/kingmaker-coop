using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Game-free rules for the test bot's field trips (#140): which area enter point a name given to "goto-area"
    /// means. The game part (GameBridge.Fieldtrip.cs) hands in the enter points as (enter point name, area name) pairs.
    ///
    /// A wanted name may hold alternatives separated by '|' ("ThornRiver|BanditCamp"), tried in that order, because
    /// the game's internal names are not the names shown on the map and can only be read in a running game.
    /// For each alternative:
    ///   1. an enter point whose own name is exactly that (case ignored) is taken at once;
    ///   2. otherwise every enter point whose name, or whose area's name, contains it counts - compared without
    ///      case and without anything but letters and digits, so "thornriver" finds "Thorn_River_Camp";
    ///   3. one such point is taken; several are ambiguous (the caller answers "fail:" with the list) unless the
    ///      script said "first": then the point of the area with the shortest name (the nearest to what was typed;
    ///      "OldSycamore" before "OldSycamore_Caves"), and in it the first enter point by name.
    /// </summary>
    public static class Fieldtrip
    {
        public const int ListLimit = 10;

        /// <summary>Lower-case letters and digits only.</summary>
        public static string Norm(string name)
        {
            if (name == null) return "";
            var chars = new System.Text.StringBuilder(name.Length);
            foreach (char c in name) if (char.IsLetterOrDigit(c)) chars.Append(char.ToLowerInvariant(c));
            return chars.ToString();
        }

        public static string[] Alternatives(string wanted)
        {
            return (wanted ?? "").Split('|').Select(a => a.Trim()).Where(a => Norm(a).Length > 0).ToArray();
        }

        /// <summary>Indexes of the enter points one alternative matches (rule 2), best first (rule 3's order).</summary>
        public static List<int> Matches(IList<KeyValuePair<string, string>> points, string part)
        {
            string p = Norm(part);
            var found = new List<int>();
            if (p.Length == 0) return found;
            for (int i = 0; i < points.Count; i++)
                if (Norm(points[i].Key).Contains(p) || Norm(points[i].Value).Contains(p)) found.Add(i);
            return found.OrderBy(i => Norm(points[i].Value).Length).ThenBy(i => points[i].Value, StringComparer.Ordinal)
                .ThenBy(i => points[i].Key, StringComparer.Ordinal).ThenBy(i => i).ToList();
        }

        /// <summary>
        /// The enter point <paramref name="wanted"/> means: its index, or -1 with <paramref name="why"/> saying
        /// "no area enter point named like ..." (nothing matched: <paramref name="ambiguous"/> false) or
        /// "N enter points match ...: a (Area), b (Area)" (<paramref name="ambiguous"/> true).
        /// </summary>
        public static int Pick(IList<KeyValuePair<string, string>> points, string wanted, bool first, out bool ambiguous, out string why)
        {
            ambiguous = false; why = null;
            string[] alternatives = Alternatives(wanted);
            foreach (string a in alternatives)
            {
                for (int i = 0; i < points.Count; i++)
                    if (string.Equals(points[i].Key, a, StringComparison.OrdinalIgnoreCase)) return i;
                List<int> found = Matches(points, a);
                if (found.Count == 0) continue;
                if (found.Count == 1 || first) return found[0];
                ambiguous = true;
                why = found.Count + " enter points match '" + a + "' (give one exact name, or add the word first): " + Describe(points, found);
                return -1;
            }
            why = "no area enter point named like '" + string.Join("' or '", alternatives) + "' (" + points.Count + " enter points known)";
            return -1;
        }

        /// <summary>"N enter point(s) match 'x': a (Area), b (Area), ..." for every alternative: the "goto-area list" answer.</summary>
        public static string List(IList<KeyValuePair<string, string>> points, string wanted)
        {
            var lines = new List<string>();
            foreach (string a in Alternatives(wanted))
            {
                List<int> found = Matches(points, a);
                lines.Add(found.Count + " enter point(s) match '" + a + "'" + (found.Count > 0 ? ": " + Describe(points, found) : ""));
            }
            return lines.Count == 0 ? "nothing to look for" : string.Join("; ", lines.ToArray());
        }

        public static string Describe(IList<KeyValuePair<string, string>> points, List<int> found)
        {
            return string.Join(", ", found.Take(ListLimit).Select(i => points[i].Key + " (" + points[i].Value + ")").ToArray())
                + (found.Count > ListLimit ? ", ... and " + (found.Count - ListLimit) + " more" : "");
        }
    }
}
