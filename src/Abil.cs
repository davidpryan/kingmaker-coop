using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "abil" (issue #219): ability score damage and drain are the host's. Game-free part: the text line for
    /// one unit ("Str:2/0,Con:1/3" = damage/drain per ability that has any; "" = none), reading it back, and the
    /// host's table of what was last sent per unit. No game or Steam types here.
    /// </summary>
    public static class Abil
    {
        /// <summary>The six abilities in the game's own order (StatType 1..6).</summary>
        public static readonly string[] Names = { "Str", "Dex", "Con", "Int", "Wis", "Cha" };
        public const int Count = 6;
        /// <summary>Host: how often the units are looked at, and how often a party member's line is sent again unchanged
        /// (a player who joined or loaded since hears it within this time).</summary>
        public const double TickSeconds = 1, ResendSeconds = 15;
        /// <summary>The state check's word for "no ability damage or drain".</summary>
        public const string None = "none";
        /// <summary>A value beyond this is not believed (a broken line must not zero a character's abilities).</summary>
        public const int MaxValue = 999;

        /// <summary>The line for one unit; "" when nothing is damaged or drained. Arrays of six, in Names order.</summary>
        public static string Line(int[] damage, int[] drain)
        {
            if (damage == null || drain == null || damage.Length < Count || drain.Length < Count) return "";
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < Count; i++)
            {
                int a = Math.Max(0, damage[i]), b = Math.Max(0, drain[i]);
                if (a == 0 && b == 0) continue;
                if (sb.Length > 0) sb.Append(',');
                sb.Append(Names[i]).Append(':').Append(a.ToString(CultureInfo.InvariantCulture)).Append('/').Append(b.ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        /// <summary>
        /// Reads a line into two arrays of six (abilities the line does not name are 0). False, with the arrays
        /// untouched, when the line is not one of ours: nothing is then applied.
        /// </summary>
        public static bool Parse(string line, int[] damage, int[] drain)
        {
            if (damage == null || drain == null || damage.Length < Count || drain.Length < Count) return false;
            var a = new int[Count]; var b = new int[Count];
            if (!string.IsNullOrEmpty(line) && line != None)
            {
                var seen = new bool[Count];
                foreach (string part in line.Split(','))
                {
                    int colon = part.IndexOf(':'), slash = part.IndexOf('/');
                    if (colon <= 0 || slash < colon + 2 || slash == part.Length - 1) return false;
                    int i = Index(part.Substring(0, colon));
                    int x, y;
#if COOP_MUT
                    if (Mut.On("abil_parse_dupe") && i >= 0) seen[i] = false;
#endif
                    if (i < 0 || seen[i]) return false;
                    if (!int.TryParse(part.Substring(colon + 1, slash - colon - 1), NumberStyles.None, CultureInfo.InvariantCulture, out x)) return false;
                    if (!int.TryParse(part.Substring(slash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out y)) return false;
                    if (x > MaxValue || y > MaxValue) return false;
                    seen[i] = true; a[i] = x; b[i] = y;
                }
            }
            Array.Copy(a, damage, Count); Array.Copy(b, drain, Count);
            return true;
        }

        /// <summary>0..5 for "Str", "strength", "1".."6" (the game's StatType numbers); -1 when it names no ability.</summary>
        public static int Index(string name)
        {
            if (string.IsNullOrEmpty(name)) return -1;
            int n;
            if (int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out n)) return n >= 1 && n <= Count ? n - 1 : -1;
            if (name.Length < 3) return -1;
            for (int i = 0; i < Count; i++)
                if (string.Equals(name.Substring(0, 3), Names[i], StringComparison.OrdinalIgnoreCase)
                    && (name.Length == 3 || Long[i].StartsWith(name, StringComparison.OrdinalIgnoreCase))) return i;
            return -1;
        }
        static readonly string[] Long = { "Strength", "Dexterity", "Constitution", "Intelligence", "Wisdom", "Charisma" };

        /// <summary>For a log line: "Str 2, Con 1 and 3 drained", or "none".</summary>
        public static string Words(string line)
        {
            var a = new int[Count]; var b = new int[Count];
            if (!Parse(line, a, b)) return "unreadable";
            var parts = new List<string>();
            for (int i = 0; i < Count; i++)
            {
                if (a[i] == 0 && b[i] == 0) continue;
                parts.Add(Names[i] + " " + (a[i] > 0 ? a[i].ToString(CultureInfo.InvariantCulture) : "")
                    + (a[i] > 0 && b[i] > 0 ? " and " : "") + (b[i] > 0 ? b[i].ToString(CultureInfo.InvariantCulture) + " drained" : ""));
            }
            return parts.Count == 0 ? None : string.Join(", ", parts.ToArray());
        }

        /// <summary>#325: joined copy: a unit the host named that this copy cannot find is looked for this long, then its line goes.</summary>
        public const double GoneSeconds = 60;

        /// <summary>
        /// #325: joined copy, once per wanted line and look: true when the line's unit has not been found here for
        /// GoneSeconds (the caller drops the line). `missingSince` holds when each id was first missed; a found unit
        /// leaves it, so a unit that comes back starts afresh. The caller removes the id from it when it drops the line.
        /// </summary>
        public static bool GoneTooLong(IDictionary<string, double> missingSince, string id, bool found, double now)
        {
            if (missingSince == null || id == null) return false;
            if (found) { missingSince.Remove(id); return false; }
            double since;
            if (!missingSince.TryGetValue(id, out since)) { missingSince[id] = now; return false; }
            return now - since >= GoneSeconds;
        }

        /// <summary>The state check's value for a line.</summary>
        public static string KeyValue(string line) { return string.IsNullOrEmpty(line) ? None : line; }
    }

    /// <summary>Host: which line each unit was last sent with, so only changes go out (party members again every ResendSeconds).</summary>
    public sealed class AbilTable
    {
        readonly Dictionary<string, string> _line = new Dictionary<string, string>();
        readonly Dictionary<string, double> _at = new Dictionary<string, double>();
        public int Count { get { return _line.Count; } }

        /// <summary>
        /// True when this unit's line must be sent now (and notes it as sent): it changed since the last send, or
        /// `repeat` (a party member) and the last send is ResendSeconds old. A unit never sent counts as "" (none),
        /// so an unharmed enemy costs nothing; an unharmed party member is still sent once.
        /// </summary>
        public bool Due(string id, string line, bool repeat, double now)
        {
            if (string.IsNullOrEmpty(id)) return false;
            line = line ?? "";
            string last; double at;
            bool known = _line.TryGetValue(id, out last);
            _at.TryGetValue(id, out at);
            bool due = known ? last != line || (repeat && now - at >= Abil.ResendSeconds) : line != "" || repeat;
#if COOP_MUT
            if (Mut.On("abiltable_no_resend")) if (known) due = last != line;
#endif
            if (!due) return false;
            _line[id] = line; _at[id] = now;
            return true;
        }

        /// <summary>Forget everything (a new session, a new area, a player joined): the next look sends afresh.</summary>
        public void Forget() { _line.Clear(); _at.Clear(); }

        /// <summary>Drop units that are gone and had nothing to say, so the table follows the area. `here` = ids seen in this look.</summary>
        public void Trim(ICollection<string> here)
        {
            if (here == null || _line.Count <= here.Count) return;
            var gone = new List<string>();
            foreach (var kv in _line) if (!here.Contains(kv.Key)) gone.Add(kv.Key);
            foreach (string id in gone) { _line.Remove(id); _at.Remove(id); }
        }
    }
}
