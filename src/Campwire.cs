using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace KingmakerCoop
{
    // Thread "campunits" (issue #211): the game-free part. A night ambush at a camp inside an area makes its
    // attackers on the host only; the host announces them ("camp.units": the area and, per unit, the host's unit id,
    // the unit blueprint's guid and the position) and a client makes the same units under the host's ids.
    // Here: the wire format, and the list a client keeps while it cannot make the units yet (loading screen).
    // No game or Steam types (tests/CampwireTest.cs runs without the game).

    /// <summary>One announced unit.</summary>
    public struct CampUnit
    {
        public string Id, Blueprint;
        public float X, Y, Z;
        public CampUnit(string id, string blueprint, float x, float y, float z) { Id = id; Blueprint = blueprint; X = x; Y = y; Z = z; }
    }

    public static class Campwire
    {
        public const string Topic = "camp.units";
        /// <summary>More than this in one announcement is refused whole (the game's camp encounters are one unit per party member at most).</summary>
        public const int MaxUnits = 32;

        /// <summary>The message values: "area", "n" and "units" = id,blueprint,x,y,z;id,blueprint,x,y,z;...</summary>
        public static Dictionary<string, string> Encode(string area, IList<CampUnit> units)
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            foreach (CampUnit u in units)
            {
                if (sb.Length > 0) sb.Append(';');
                sb.Append(u.Id).Append(',').Append(u.Blueprint).Append(',')
                  .Append(u.X.ToString("R", inv)).Append(',').Append(u.Y.ToString("R", inv)).Append(',').Append(u.Z.ToString("R", inv));
            }
            return new Dictionary<string, string> { { "area", area ?? "" }, { "n", units.Count.ToString(inv) }, { "units", sb.ToString() } };
        }

        static bool PlainWord(string s, int max)
        {
            if (string.IsNullOrEmpty(s) || s.Length > max) return false;
            foreach (char c in s) if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_')) return false;
            return true;
        }

        static bool IsGuid(string s)
        {
            if (s == null || s.Length != 32) return false;
            foreach (char c in s) if (!Uri.IsHexDigit(c)) return false;
            return true;
        }

        static bool Number(string s, out float f)
        {
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out f) && !float.IsNaN(f) && !float.IsInfinity(f) && Math.Abs(f) < 1e6f;
        }

        /// <summary>
        /// Reads an announcement. A malformed one is refused whole (why says what was wrong): no area, a count that
        /// does not match, an entry without five parts, an id that is not a plain word, a blueprint that is not a
        /// 32-digit guid, a position that is not a number, the same id twice, or more than MaxUnits.
        /// </summary>
        public static bool TryDecode(IDictionary<string, string> v, out string area, out List<CampUnit> units, out string why)
        {
            area = ""; units = new List<CampUnit>(); why = "";
            string text, count;
            if (v == null || !v.TryGetValue("area", out area) || string.IsNullOrEmpty(area)) { area = ""; why = "it names no area"; return false; }
            if (!v.TryGetValue("units", out text) || string.IsNullOrEmpty(text)) { why = "it lists no unit"; return false; }
            string[] entries = text.Split(';');
            if (entries.Length > MaxUnits) { why = "it lists " + entries.Length + " units (" + MaxUnits + " at most)"; return false; }
            int n;
            if (!v.TryGetValue("n", out count) || !int.TryParse(count, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) || n != entries.Length)
            { why = "its count does not match its list"; return false; }
            var seen = new HashSet<string>();
            for (int i = 0; i < entries.Length; i++)
            {
                string[] p = entries[i].Split(',');
                float x = 0, y = 0, z = 0;
                if (p.Length != 5) why = "entry " + (i + 1) + " has " + p.Length + " parts, not 5";
                else if (!PlainWord(p[0], 64)) why = "entry " + (i + 1) + " has no usable unit id";
                else if (!IsGuid(p[1])) why = "entry " + (i + 1) + " has no blueprint guid";
                else if (!Number(p[2], out x) || !Number(p[3], out y) || !Number(p[4], out z)) why = "entry " + (i + 1) + " has no position";
                else if (!seen.Add(p[0])) why = "unit id " + p[0] + " is listed twice";
#if COOP_MUT
                if (Mut.On("campwire_dupe_ids") && why.StartsWith("unit id ", StringComparison.Ordinal)) why = "";
#endif
                if (why != "") { units.Clear(); return false; }
                units.Add(new CampUnit(p[0], p[1].ToLowerInvariant(), x, y, z));
            }
            return true;
        }
    }

    /// <summary>
    /// Client: announced units not made yet. They are made when this copy is in the game (not loading) in the
    /// announced area; dropped when it is in another area by then or after KeepSeconds (the host's save brings them).
    /// </summary>
    public class CampPending
    {
        public const double KeepSeconds = 120;
        string _area = "";
        double _since;
        readonly List<CampUnit> _units = new List<CampUnit>();

        public int Count { get { return _units.Count; } }
        public string Area { get { return _area; } }

        /// <summary>A new announcement. One for another area replaces what was kept; the same area adds (ids kept once).</summary>
        public void Hold(string area, IList<CampUnit> units, double now)
        {
            if (area != _area) { _units.Clear(); _area = area ?? ""; }
            foreach (CampUnit u in units)
            {
                bool known = false;
                foreach (CampUnit k in _units) if (k.Id == u.Id) { known = true; break; }
                if (!known) _units.Add(u);
            }
            _since = now;
        }

        /// <summary>
        /// Every frame while Count > 0. ready: this copy is in the game and not loading; areaNow: its area then.
        /// Returns the units to make now (and forgets them), or an empty list; dropped is a line to log when the
        /// kept units were given up, otherwise null.
        /// </summary>
        public List<CampUnit> Take(bool ready, string areaNow, double now, out string dropped)
        {
            dropped = null;
            var none = new List<CampUnit>();
            if (_units.Count == 0) return none;
            if (now - _since > KeepSeconds)
            {
                dropped = "the host's " + _units.Count + " camp attacker(s) were not made here: this copy was not back in the game within " + (int)KeepSeconds + " s; the host's save brings them";
                _units.Clear(); return none;
            }
            if (!ready) return none;
#if COOP_MUT
            if (!Mut.On("camppending_other_area"))
#endif
            if (areaNow != _area)
            {
                dropped = "the host's " + _units.Count + " camp attacker(s) were not made here: the camp is in " + _area + ", this copy is in " + (areaNow ?? "no area") + "; the host's save brings them";
                _units.Clear(); return none;
            }
            var made = new List<CampUnit>(_units);
            _units.Clear();
            return made;
        }
    }
}
