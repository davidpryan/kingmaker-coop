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
#if COOP_MUT
            if (Mut.On("botpick_except_ignored")) not = new string[0];
#endif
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

        /// <summary>The game actions a "plain" conversation may hold: opening the trade window. Anything else (flags,
        /// quests, items, fights, companions, cutscenes, ...) may change the story, so it is not plain.</summary>
        public static readonly string[] PlainActions = { "StartTrade" };

        /// <summary>
        /// Whether a conversation is safe to run from a test script: its whole graph was read (<paramref name="complete"/>;
        /// the game part stops at a node limit), no line shifts the alignment, and every action in it (start, finish,
        /// on-show, on-stop, on-select; by type name) is one of PlainActions. <paramref name="summary"/>: what it holds,
        /// "no actions", "StartTrade x1" or "GiveItem x2, StartTrade x1, UnlockFlag x1[, alignment shift][, not read to the end]".
        /// </summary>
        public static bool PlainConversation(IEnumerable<string> actionTypes, bool alignmentShift, bool complete, out string summary)
        {
            var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (string a in actionTypes ?? new string[0]) { if (string.IsNullOrEmpty(a)) continue; int n; counts.TryGetValue(a, out n); counts[a] = n + 1; }
            bool plain = complete && !alignmentShift && counts.Keys.All(k => PlainActions.Contains(k));
#if COOP_MUT
            if (Mut.On("botpick_alignment_plain")) plain = complete && counts.Keys.All(k => PlainActions.Contains(k));
#endif
            summary = (counts.Count == 0 ? "no actions" : string.Join(", ", counts.Select(kv => kv.Key + " x" + kv.Value).ToArray()))
                + (alignmentShift ? ", alignment shift" : "") + (complete ? "" : ", not read to the end");
            return plain;
        }

        /// <summary>The kinds "spawn-first" knows, and what each asks of a blueprint. "check-talker" (run B on 0.9.4,
        /// dialog-check-decide had nobody to talk to): a talker whose conversation holds at least one skill check (plain ones first),
        /// so a scenario on any save can reach a check without a story character.</summary>
        public static readonly string[] Kinds = { "vendor", "talker", "plain-talker", "check-talker", "vendor-talker", "vendor-plain-talker" };

        public static bool KindOf(string kind, out bool vendor, out bool talker, out bool plainOnly, out bool checkOnly)
        {
            kind = kind ?? "";
            vendor = kind.StartsWith("vendor", StringComparison.Ordinal);
            talker = kind.EndsWith("talker", StringComparison.Ordinal);
            checkOnly = kind == "check-talker";
            // Run C on 0.9.4: no plain conversation held a skill check (a check leads somewhere: "0 check-talker unit
            // blueprint(s)"). A check-talker's conversation need not be plain any more: plain ones come first (PlainFirst),
            // and a scenario that spawns one backs the host up and loads that backup at the end.
            plainOnly = kind.EndsWith("plain-talker", StringComparison.Ordinal);
            return kind == "" || Kinds.Contains(kind);
        }

        /// <summary>Order of candidates: plain conversations first (fewest consequences), then by name, then by id.</summary>
        public static int PlainFirst(bool plainA, string nameA, string idA, bool plainB, string nameB, string idB)
        {
            if (plainA != plainB) return plainA ? -1 : 1;
            int c = string.CompareOrdinal(nameA, nameB);
            return c != 0 ? c : string.CompareOrdinal(idA, idB);
        }

        /// <summary>Whether a conversation fits the kind: plain when asked for, and with a check when asked for.</summary>
        public static bool Fits(bool plainOnly, bool checkOnly, bool plain, int checks)
        {
            return (!plainOnly || plain) && (!checkOnly || checks > 0);
        }

        /// <summary>Up to ListLimit names in ordinal order, "a, b, ... and N more": what a script's author picks the next alternatives from.</summary>
        public static string Describe(IList<string> names)
        {
            List<string> sorted = names.Where(n => n != null).OrderBy(n => n, StringComparer.Ordinal).ToList();
            return sorted.Count == 0 ? "none" : string.Join(", ", sorted.Take(ListLimit).ToArray()) + (sorted.Count > ListLimit ? ", ... and " + (sorted.Count - ListLimit) + " more" : "");
        }
    }
}
