using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Game-free rule of the test bot's "spawn-first" action: which blueprint, out of a list of names the game part
    /// hands in (already filtered, e.g. to merchants), a script's list of alternatives means.
    ///
    /// The game's internal blueprint names can only be read in a running game, so a scenario names several
    /// alternatives separated by '|', tried in that order ("Hassuf|Zarcie|Merchant|any"). For each alternative:
    ///   1. a name that is exactly that (case ignored) is taken;
    ///   2. otherwise the names that contain it count, compared as lower-case letters and digits only
    ///      (Fieldtrip.Norm), and the first of them by ordinal name order is taken: the same on every run and copy;
    ///   3. the alternative "any" takes the first name of the whole list (by ordinal order).
    /// Names that contain one of the '|'-separated parts of <c>except</c> (same comparison) are never taken: a
    /// blueprint a run in the game showed to be unsuitable can be ruled out without knowing the others' names.
    /// </summary>
    public static class Botpick
    {
        public const int ListLimit = 12;

        static bool Excluded(string name, string[] except)
        {
            string n = Fieldtrip.Norm(name);
            foreach (string e in except) if (n.Contains(Fieldtrip.Norm(e))) return true;
            return false;
        }

        /// <summary>The index in <paramref name="names"/> the alternatives mean, or -1 with <paramref name="why"/>.
        /// <paramref name="used"/>: the alternative that decided.</summary>
        public static int First(IList<string> names, string wanted, string except, out string used, out string why)
        {
            used = null; why = null;
            string[] alternatives = Fieldtrip.Alternatives(wanted);
            string[] not = Fieldtrip.Alternatives(except);
            var order = new List<int>();
            for (int i = 0; i < names.Count; i++) if (names[i] != null && !Excluded(names[i], not)) order.Add(i);
            order = order.OrderBy(i => names[i], StringComparer.Ordinal).ThenBy(i => i).ToList();
            foreach (string a in alternatives)
            {
                int hit = -1;
                if (a == "any") hit = order.Count > 0 ? order[0] : -1;
                else
                {
                    foreach (int i in order) if (string.Equals(names[i], a, StringComparison.OrdinalIgnoreCase)) { hit = i; break; }
                    if (hit < 0) { string p = Fieldtrip.Norm(a); foreach (int i in order) if (Fieldtrip.Norm(names[i]).Contains(p)) { hit = i; break; } }
                }
                if (hit >= 0) { used = a; return hit; }
            }
            why = alternatives.Length == 0 ? "no name was given"
                : "none of " + order.Count + " name(s) is like '" + string.Join("' or '", alternatives) + "'" + (not.Length > 0 ? " (left out: names containing '" + string.Join("' or '", not) + "')" : "");
            return -1;
        }

        /// <summary>Up to ListLimit names in ordinal order, "a, b, ... and N more": what a script's author picks the next alternatives from.</summary>
        public static string Describe(IList<string> names)
        {
            List<string> sorted = names.Where(n => n != null).OrderBy(n => n, StringComparer.Ordinal).ToList();
            return sorted.Count == 0 ? "none" : string.Join(", ", sorted.Take(ListLimit).ToArray()) + (sorted.Count > ListLimit ? ", ... and " + (sorted.Count - ListLimit) + " more" : "");
        }
    }
}
