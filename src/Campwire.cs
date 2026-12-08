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
    /// <summary>One thing ScriptMatch.Step asks the game part to do (Kind is ScriptMatch.Pair, Make or Hide).</summary>
    public struct ScriptStep
    {
        public string Kind, HostId, LocalId, Blueprint, Via;
        public float X, Y, Z;
    }

    /// <summary>
    /// Thread "scriptunits" (issue #389), the game-free part. Units made by level scripts (the Spawn, Summon,
    /// SummonUnitCopy and RecruitInactive actions, ContextActionSpawnUnlinkedMonster) get a new random id on each
    /// copy. The host announces the units such an action made ("script.units": the camp format of Campwire, plus
    /// "via", the action, and "make", 0 when the unit must not be made from the announcement). A joined copy pairs
    /// each with the unit its own run of the same script made (same blueprint, nearest within PairRadius); when it
    /// has none after GraceSeconds, it makes the host's unit under the host's id; a unit its own script makes later,
    /// next to a unit it made for the host, is a twin and is hidden. Everything not settled in KeepSeconds is
    /// forgotten (the one-sided repair and the host's next save are left). No game or Steam types.
    /// </summary>
    public class ScriptMatch
    {
        public const string Topic = "script.units";
        public const string Pair = "pair", Make = "make", Hide = "hide";
        /// <summary>How long a host unit waits for this copy's own script to make its twin before it is made here.</summary>
        public const double GraceSeconds = 3;
        /// <summary>How long anything unsettled is kept.</summary>
        public const double KeepSeconds = 30;
        /// <summary>Two copies' spawn points or free places: further apart than this is not the same unit.</summary>
        public const float PairRadius = 40f;

        class Entry
        {
            public string Id, Blueprint, Via; public float X, Y, Z; public double Since; public bool Makeable;
            public float Distance(Entry o) { float dx = X - o.X, dy = Y - o.Y, dz = Z - o.Z; return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz); }
        }

        string _area = "";
        readonly List<Entry> _host = new List<Entry>(), _local = new List<Entry>(), _madeForHost = new List<Entry>();

        public int Paired, Made, Hidden, Known, NotMade, LocalAlone, HostDropped;
        /// <summary>Frames in which units due to be made waited for a later frame (maxMakes, switch "spawnpace").</summary>
        public int PacedFrames;
        public int Waiting { get { return _host.Count; } }
        public int LocalWaiting { get { return _local.Count; } }
        public string Area { get { return _area; } }

        void SetArea(string area)
        {
            area = area ?? "";
            if (area == _area) return;
            HostDropped += _host.Count; LocalAlone += _local.Count;
            _host.Clear(); _local.Clear(); _madeForHost.Clear();
            _area = area;
        }

        /// <summary>The host announced units its script made in area (makeable false: pair only, never make here).</summary>
        public void HostSaid(string area, IList<CampUnit> units, string via, bool makeable, double now)
        {
            SetArea(area);
            foreach (CampUnit u in units)
            {
                bool dup = false;
                foreach (Entry e in _host) if (e.Id == u.Id) { dup = true; break; }
                if (!dup) _host.Add(new Entry { Id = u.Id, Blueprint = u.Blueprint, Via = via ?? "", X = u.X, Y = u.Y, Z = u.Z, Since = now, Makeable = makeable });
            }
        }

        /// <summary>This copy's own run of a script made a unit (blueprint guid in lower case) in area.</summary>
        public void LocalMade(string area, string id, string blueprint, float x, float y, float z, double now)
        {
            SetArea(area);
            if (string.IsNullOrEmpty(id)) return;
            foreach (Entry e in _local) if (e.Id == id) return;
            _local.Add(new Entry { Id = id, Blueprint = (blueprint ?? "").ToLowerInvariant(), X = x, Y = y, Z = z, Since = now });
        }

        /// <summary>The game part made the host's unit here (after a Make step): a later local twin of it is hidden.</summary>
        public void MadeForHost(string hostId, string blueprint, float x, float y, float z, double now)
        {
            Made++;
            _madeForHost.Add(new Entry { Id = hostId, Blueprint = (blueprint ?? "").ToLowerInvariant(), X = x, Y = y, Z = z, Since = now });
        }

        /// <summary>The game part could not do a Make step.</summary>
        public void MakeFailed() { NotMade++; }

        static Entry Nearest(List<Entry> list, Entry to)
        {
            Entry best = null; float bestDistance = PairRadius;
            foreach (Entry e in list)
            {
                if (e.Blueprint != to.Blueprint) continue;
                float d = e.Distance(to);
                if (d <= bestDistance) { best = e; bestDistance = d; }
            }
            return best;
        }

        /// <summary>
        /// Every frame while anything is kept. ready: this copy is in the game and not loading; areaNow: its area then;
        /// known: true for a host id this copy already has (a unit with that id, or a pair). Returns what to do now;
        /// dropped is a line to log when kept units were given up, otherwise null. maxMakes: at most this many Make steps
        /// in one call (the joined copy passes Spawnpace.MaxPerFrame with switch "spawnpace" on); the rest stay and come
        /// in later calls, still paired instead if this copy's own script makes their twin meanwhile.
        /// </summary>
        public List<ScriptStep> Step(bool ready, string areaNow, Func<string, bool> known, double now, out string dropped, int maxMakes = int.MaxValue)
        {
            int makes = 0;
            bool paced = false;
            dropped = null;
            var steps = new List<ScriptStep>();
            int gone = 0;
            for (int i = _host.Count - 1; i >= 0; i--) if (now - _host[i].Since > KeepSeconds) { _host.RemoveAt(i); gone++; }
            for (int i = _local.Count - 1; i >= 0; i--) if (now - _local[i].Since > KeepSeconds) { _local.RemoveAt(i); LocalAlone++; }
            for (int i = _madeForHost.Count - 1; i >= 0; i--) if (now - _madeForHost[i].Since > KeepSeconds) _madeForHost.RemoveAt(i);
            if (gone > 0)
            {
                HostDropped += gone;
                dropped = "the host's " + gone + " unit(s) from a script were not made here: this copy was not in the game in " + _area + " within " + (int)KeepSeconds + " s; the host's save brings them";
            }
            if (!ready) return steps;
            if ((areaNow ?? "") != _area)
            {
                if (_host.Count > 0) dropped = "the host's " + _host.Count + " unit(s) from a script were not made here: they are in " + _area + ", this copy is in " + (areaNow ?? "no area") + "; the host's save brings them";
                SetArea(areaNow);
                return steps;
            }
            for (int i = _host.Count - 1; i >= 0; i--)
                if (known != null && known(_host[i].Id)) { Known++; _host.RemoveAt(i); }
            if (Closest) PairClosest(steps);
            for (int i = 0; i < _host.Count; )
            {
                Entry h = _host[i];
                Entry mine = Closest ? null : Nearest(_local, h);
                if (mine != null)
                {
                    steps.Add(new ScriptStep { Kind = Pair, HostId = h.Id, LocalId = mine.Id, Blueprint = h.Blueprint, Via = h.Via, X = h.X, Y = h.Y, Z = h.Z });
                    Paired++; _local.Remove(mine); _host.RemoveAt(i); continue;
                }
                if (now - h.Since >= GraceSeconds)
                {
                    if (h.Makeable && makes >= maxMakes) { paced = true; i++; continue; }   // paced: a later frame
                    if (h.Makeable) makes++;
                    if (h.Makeable) steps.Add(new ScriptStep { Kind = Make, HostId = h.Id, Blueprint = h.Blueprint, Via = h.Via, X = h.X, Y = h.Y, Z = h.Z });
                    else NotMade++;
                    _host.RemoveAt(i); continue;
                }
                i++;
            }
            for (int i = 0; i < _local.Count; )
            {
                Entry l = _local[i];
                Entry twin = Nearest(_madeForHost, l);
                if (twin != null)
                {
                    steps.Add(new ScriptStep { Kind = Hide, HostId = twin.Id, LocalId = l.Id, Blueprint = l.Blueprint, X = l.X, Y = l.Y, Z = l.Z });
                    Hidden++; _madeForHost.Remove(twin); _local.RemoveAt(i); continue;
                }
                i++;
            }
            if (paced) PacedFrames++;
            return steps;
        }

        /// <summary>Switch "pairclosest" (src/Pairing.cs): pair the closest host and local units of a kind first, not
        /// each host unit in turn with its nearest. The game part sets it each frame; true unless told otherwise.</summary>
        public bool Closest = true;

        static Pairing.Spot SpotOf(Entry e) { return new Pairing.Spot(e.Id, e.Blueprint, e.X, e.Y, e.Z); }

        /// <summary>Pairs every host unit that has a local twin, closest pairs first (Pairing.Pair), and removes them.</summary>
        void PairClosest(List<ScriptStep> steps)
        {
            if (_host.Count == 0 || _local.Count == 0) return;
            var hs = new List<Pairing.Spot>(); foreach (Entry e in _host) hs.Add(SpotOf(e));
            var ls = new List<Pairing.Spot>(); foreach (Entry e in _local) ls.Add(SpotOf(e));
            List<Pairing.Match> pairs = Pairing.Pair(hs, ls, PairRadius, true);
            if (pairs.Count == 0) return;
            var hostGone = new HashSet<Entry>(); var localGone = new HashSet<Entry>();
            foreach (Pairing.Match m in pairs)
            {
                Entry h = _host[m.Host], mine = _local[m.Local];
                steps.Add(new ScriptStep { Kind = Pair, HostId = h.Id, LocalId = mine.Id, Blueprint = h.Blueprint, Via = h.Via, X = h.X, Y = h.Y, Z = h.Z });
                Paired++; hostGone.Add(h); localGone.Add(mine);
            }
            _host.RemoveAll(hostGone.Contains); _local.RemoveAll(localGone.Contains);
        }

        /// <summary>The counts for the log and the bot.</summary>
        public string Stats()
        {
            return "paired " + Paired + ", made here " + Made + ", local twins hidden " + Hidden + ", here already " + Known + ", not made " + NotMade
                + ", own units the host never named " + LocalAlone + ", host units given up " + HostDropped + ", waiting " + _host.Count + "/" + _local.Count
                + (PacedFrames > 0 ? ", frames that left units for later " + PacedFrames : "");
        }
    }
}
