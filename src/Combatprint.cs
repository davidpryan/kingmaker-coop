using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace KingmakerCoop
{
    // Thread "combatcheck" (step 1 of #368, #324 item 1, #216 step 3): the texts the state check compares for combat
    // state that each copy runs by itself (game-free half). Report only: every key starts with "info.", so a
    // difference is listed with both values and nothing is corrected or reloaded. A game run can then count how often
    // these really differ before anything is made the host's.
    //
    //   info.areas                    lingering area effects in the area (Grease, Web, pits, auras):
    //                                 <count> [#hash] <name><<caster>@<end round> in<units inside>,...
    //   info.party.<who>.bufft        the member's buffs with rank and end:    <count> [#hash] <name>[*rank]@<end round>,...
    //   info.party.<who>.buffc        the member's buffs with their caster:    <count> [#hash] <name><<caster>,...
    //   info.party.<who>.stealth      "hidden" or "no"
    //   info.party.<who>.negl         negative levels (#324 item 4: energy drain is rolled on each copy): "0" or the count
    //
    // End rounds are the game time at which the buff or area ends, in whole rounds (6 s), not the time left: the value
    // stays the same while the buff runs, so the state check's "same note in two checks in a row" filter can see it.
    // "perm" for one without an end. A caster is "self" (the member itself: also what a buff copied from the host's
    // list gets, #324 item 1), "none", or the caster's blueprint name. The same entry twice is written once with
    // " x2". More than MaxShown different entries: the first MaxShown (sorted) and "+n", with an order-free hash of
    // all of them ahead, so two long lists still compare. No game, Unity or Steam types here.
    public static class Combatprint
    {
        public const double RoundSeconds = 6.0;
        public const int MaxShown = 6;
        public const int NameMax = 32;
        public const string Permanent = "perm";
        public const string Self = "self", NoCaster = "none";
        public const string Hidden = "hidden", NotHidden = "no";

        public const string AreasKey = "info.areas";
        public const string PartyPrefix = "info.party.";
        public const string BuffEndsEnd = ".bufft", BuffCastersEnd = ".buffc", StealthEnd = ".stealth", NegLevelsEnd = ".negl";

        /// <summary>A buff on a party member, as the game layer reads it.</summary>
        public struct BuffEntry
        {
            public string Name;
            public int Rank;
            /// <summary>Game time in seconds at which it ends; negative: permanent.</summary>
            public double EndSeconds;
            public string Caster;
        }

        /// <summary>A lingering area effect, as the game layer reads it.</summary>
        public struct AreaEntry
        {
            public string Name;
            public string Caster;
            /// <summary>Game time in seconds at which it ends; negative: no end (until its caster stops it).</summary>
            public double EndSeconds;
            public int Inside;
        }

        /// <summary>The end time in whole rounds ("perm" when negative or not a number).</summary>
        public static string EndRound(double endSeconds)
        {
            if (endSeconds < 0 || double.IsNaN(endSeconds) || double.IsInfinity(endSeconds)) return Permanent;
            return ((long)Math.Floor(endSeconds / RoundSeconds)).ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>A name as written: no separators of this format, at most NameMax characters, "?" when empty.</summary>
        public static string Clean(string name)
        {
            if (string.IsNullOrEmpty(name)) return "?";
            var sb = new StringBuilder(Math.Min(name.Length, NameMax));
            foreach (char c in name)
            {
                if (sb.Length >= NameMax) break;
                sb.Append(c == ',' || c == ' ' || c == '@' || c == '<' || c == ';' || c == ':' || c == '#' || c == '*' ? '_' : c);
            }
            return sb.ToString();
        }

        /// <summary>info.party.&lt;who&gt;.bufft: name, rank (when above 1) and end round per buff.</summary>
        public static string BuffEnds(IEnumerable<BuffEntry> buffs)
        {
            var items = new List<string>();
            if (buffs != null)
                foreach (BuffEntry b in buffs)
                    items.Add(Clean(b.Name) + (b.Rank > 1 ? "*" + b.Rank.ToString(CultureInfo.InvariantCulture) : "") + "@" + EndRound(b.EndSeconds));
            return List(items);
        }

        /// <summary>info.party.&lt;who&gt;.buffc: name and caster per buff.</summary>
        public static string BuffCasters(IEnumerable<BuffEntry> buffs)
        {
            var items = new List<string>();
            if (buffs != null)
                foreach (BuffEntry b in buffs)
                    items.Add(Clean(b.Name) + "<" + (string.IsNullOrEmpty(b.Caster) ? NoCaster : Clean(b.Caster)));
            return List(items);
        }

        /// <summary>info.areas: name, caster, end round and how many units are inside, per area effect.</summary>
        public static string Areas(IEnumerable<AreaEntry> areas)
        {
            var items = new List<string>();
            if (areas != null)
                foreach (AreaEntry a in areas)
                    items.Add(Clean(a.Name) + "<" + (string.IsNullOrEmpty(a.Caster) ? NoCaster : Clean(a.Caster)) + "@" + EndRound(a.EndSeconds)
                        + " in" + Math.Max(0, a.Inside).ToString(CultureInfo.InvariantCulture));
            return List(items);
        }

        public static string Stealth(bool hidden) { return hidden ? Hidden : NotHidden; }

        /// <summary>
        /// "&lt;count&gt; item,item x2,..." sorted; "0" for none. Over MaxShown different items:
        /// "&lt;count&gt; #&lt;hash&gt; first MaxShown,+&lt;rest&gt;".
        /// </summary>
        public static string List(IEnumerable<string> items)
        {
            var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
            int total = 0;
            if (items != null)
                foreach (string s in items)
                {
                    string k = s ?? "";
                    int c; counts.TryGetValue(k, out c); counts[k] = c + 1; total++;
                }
            if (total == 0) return "0";
            var sb = new StringBuilder(total.ToString(CultureInfo.InvariantCulture));
            if (counts.Count > MaxShown) sb.Append(" #").Append(Hash(counts));
            int shown = 0;
            foreach (KeyValuePair<string, int> kv in counts)
            {
                if (shown == MaxShown) { sb.Append(",+").Append((counts.Count - MaxShown).ToString(CultureInfo.InvariantCulture)); break; }
                sb.Append(shown == 0 ? " " : ",").Append(kv.Key);
                if (kv.Value > 1) sb.Append(" x").Append(kv.Value.ToString(CultureInfo.InvariantCulture));
                shown++;
            }
            return sb.ToString();
        }

        static string Hash(SortedDictionary<string, int> counts)
        {
            uint h = 2166136261;
            foreach (KeyValuePair<string, int> kv in counts)
            {
                string s = kv.Key + "=" + kv.Value.ToString(CultureInfo.InvariantCulture) + "\n";
                foreach (char c in s) { h ^= c; h *= 16777619; }
            }
            return h.ToString("x8", CultureInfo.InvariantCulture);
        }

        /// <summary>#324 item 4: the member's negative levels (UnitPartNegativeLevels.Count; none or below 0: "0").</summary>
        public static string NegLevels(int count) { return Math.Max(0, count).ToString(CultureInfo.InvariantCulture); }

        /// <summary>The kind of a key this file makes: "areas", "bufft", "buffc", "stealth", "negl"; null for any other key.</summary>
        public static string Kind(string key)
        {
            if (key == null) return null;
            if (key == AreasKey) return "areas";
            if (!key.StartsWith(PartyPrefix, StringComparison.Ordinal)) return null;
            if (key.EndsWith(BuffEndsEnd, StringComparison.Ordinal)) return "bufft";
            if (key.EndsWith(BuffCastersEnd, StringComparison.Ordinal)) return "buffc";
            if (key.EndsWith(StealthEnd, StringComparison.Ordinal)) return "stealth";
            if (key.EndsWith(NegLevelsEnd, StringComparison.Ordinal)) return "negl";
            return null;
        }

        /// <summary>
        /// True when two texts of this format list the same entries and differ only in end rounds, each by one round
        /// at most: what two copies whose clocks are a moment apart show for the same buff or area. False when the
        /// lists are cut ("+n") or anything else differs.
        /// </summary>
        public static bool ClockOnly(string host, string here)
        {
            if (host == null || here == null || host == here) return false;
            List<string> a = Items(host), b = Items(here);
            if (a == null || b == null || a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                string sa, sb; long ea, eb;
                if (!SplitEnd(a[i], out sa, out ea) || !SplitEnd(b[i], out sb, out eb)) { if (a[i] != b[i]) return false; continue; }
                if (sa != sb || Math.Abs(ea - eb) > 1) return false;
            }
            return true;
        }

        static List<string> Items(string text)
        {
            if (text.IndexOf(" #", StringComparison.Ordinal) >= 0 || text.IndexOf(",+", StringComparison.Ordinal) >= 0) return null;   // cut
            if (text == "0") return new List<string>();
            int space = text.IndexOf(' ');
            if (space < 0) return null;   // not a list (stealth's "hidden"/"no")
            return text.Substring(space + 1).Split(',').ToList();
        }

        /// <summary>"name@12 in2" -> ("name@ in2", 12). False when there is no numeric end.</summary>
        static bool SplitEnd(string item, out string rest, out long end)
        {
            rest = item; end = 0;
            int at = item.IndexOf('@');
            if (at < 0) return false;
            int stop = at + 1;
            while (stop < item.Length && (char.IsDigit(item[stop]) || (stop == at + 1 && item[stop] == '-'))) stop++;
            if (stop == at + 1 || !long.TryParse(item.Substring(at + 1, stop - at - 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out end)) return false;
            rest = item.Substring(0, at + 1) + item.Substring(stop);
            return true;
        }

        /// <summary>
        /// The bot's summary of the newest state check's notes (Session.LastStateNotes, "key: host=a here=b; ...") for
        /// the keys of this file: "areas 1, bufft 2 (1 clock), buffc 0, stealth 0" and the notes themselves.
        /// </summary>
        public static string Summary(string notes)
        {
            var kinds = new[] { "areas", "bufft", "buffc", "stealth", "negl" };
            var count = new Dictionary<string, int>(); var clock = new Dictionary<string, int>();
            foreach (string k in kinds) { count[k] = 0; clock[k] = 0; }
            var shown = new List<string>();
            foreach (string note in (notes ?? "").Split(new[] { "; " }, StringSplitOptions.RemoveEmptyEntries))
            {
                int colon = note.IndexOf(": host=", StringComparison.Ordinal);
                if (colon < 0) continue;
                string key = note.Substring(0, colon);
                string kind = Kind(key);
                if (kind == null) continue;
                count[kind]++;
                int here = note.IndexOf(" here=", colon, StringComparison.Ordinal);
                if (here > 0 && ClockOnly(note.Substring(colon + 7, here - colon - 7), note.Substring(here + 6))) clock[kind]++;
                shown.Add(note);
            }
            string head = string.Join(", ", kinds.Select(k => k + " " + count[k].ToString(CultureInfo.InvariantCulture) + (clock[k] > 0 ? " (" + clock[k].ToString(CultureInfo.InvariantCulture) + " clock)" : "")).ToArray());
            return head + (shown.Count > 0 ? " | " + string.Join("; ", shown.ToArray()) : "");
        }
    }

    /// <summary>
    /// #324 item 2 (report only, switch "combatcheck"): a joined copy that takes a unit out of combat by itself while the
    /// host still has it in combat (the game's own UnitCombatLeaveController, on this copy's view of the fight). Fed
    /// with each correction of a unit: a unit that was in combat on both copies at one correction and is out here but
    /// still in on the host at a later one left early here; MatchCombat then puts it back. No game types.
    /// </summary>
    public sealed class CombatLeaves
    {
        public const int Cap = 512;
        readonly HashSet<string> _both = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Early leaves seen this session.</summary>
        public int Early;

        /// <summary>One correction of one unit. True when it shows an early leave here.</summary>
        public bool Note(string unitId, bool hostIn, bool hereIn)
        {
            if (string.IsNullOrEmpty(unitId)) return false;
            if (!hostIn) { _both.Remove(unitId); return false; }
            if (hereIn) { if (_both.Count >= Cap && !_both.Contains(unitId)) _both.Clear(); _both.Add(unitId); return false; }
            if (!_both.Remove(unitId)) return false;
            Early++;
            return true;
        }

        public void Clear() { _both.Clear(); }
    }
}
