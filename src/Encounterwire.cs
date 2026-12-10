using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace KingmakerCoop
{
    // Thread "encounter" (issue #210): the game-free part. A random combat encounter on the world map rolls its
    // enemies on the host into world-map data only the host has. The host sends that data ("map.encounter") when it
    // enters the encounter, and a client on the world map rebuilds it and enters the same way.
    // Here: the wire format. A spawner is named by its place in the encounter blueprint's own arrays
    // (CombatSettings.SpawnersGroup[group].Spawners[spawner]), which are the same on every copy.
    // No game or Steam types (tests/EncounterwireTest.cs runs without the game).

    /// <summary>One spawner of the encounter and the unit blueprint rolled for it.</summary>
    public struct EncounterSpawn
    {
        public int Group, Spawner;
        public string Unit;
        public EncounterSpawn(int group, int spawner, string unit) { Group = group; Spawner = spawner; Unit = unit; }
    }

    /// <summary>What the host rolled: the encounter, its challenge rating, how the avoidance check went (0 success,
    /// 1 fail, 2 critical fail: the game's RandomEncounterAvoidanceCheckResult), the enter point it takes, the units.</summary>
    public sealed class EncounterNote
    {
        public string Blueprint = "", EnterPoint = "";
        public int CR, Avoidance;
        public List<EncounterSpawn> Spawns = new List<EncounterSpawn>();
    }

    public static class Encounterwire
    {
        public const string Topic = "map.encounter";
        public const int MaxSpawns = 64, MaxIndex = 63, MaxCR = 60;

        /// <summary>The message values: "bp", "point", "cr", "avoid", "n" and "spawns" = group.spawner.unit;group.spawner.unit;...</summary>
        public static Dictionary<string, string> Encode(EncounterNote note)
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            foreach (EncounterSpawn s in note.Spawns)
            {
                if (sb.Length > 0) sb.Append(';');
                sb.Append(s.Group.ToString(inv)).Append('.').Append(s.Spawner.ToString(inv)).Append('.').Append(s.Unit);
            }
            return new Dictionary<string, string>
            {
                { "bp", note.Blueprint ?? "" }, { "point", note.EnterPoint ?? "" }, { "cr", note.CR.ToString(inv) }, { "avoid", note.Avoidance.ToString(inv) },
                { "n", note.Spawns.Count.ToString(inv) }, { "spawns", sb.ToString() },
            };
        }

        static bool IsGuid(string s)
        {
            if (s == null || s.Length != 32) return false;
            foreach (char c in s) if (!Uri.IsHexDigit(c)) return false;
            return true;
        }

        static bool Int(IDictionary<string, string> v, string key, int min, int max, out int n)
        {
            string text; n = 0;
            return v.TryGetValue(key, out text) && Index(text, min, max, out n);
        }

        static bool Index(string text, int min, int max, out int n)
        {
            n = 0;
            if (string.IsNullOrEmpty(text) || text.Length > 4) return false;
            foreach (char c in text) if (c < '0' || c > '9') return false;   // no sign, no spaces
            return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n >= min && n <= max;
        }

        /// <summary>
        /// Reads a note. A malformed one is refused whole (why says what was wrong): an encounter or enter point that
        /// is not a 32-digit guid, a challenge rating outside 0..MaxCR, an avoidance result outside 0..2, a count that
        /// does not match, an entry that is not group.spawner.guid with indexes 0..MaxIndex, the same spawner twice,
        /// more than MaxSpawns. An encounter without any unit is allowed (the game then spawns none).
        /// </summary>
        public static bool TryDecode(IDictionary<string, string> v, out EncounterNote note, out string why)
        {
            note = new EncounterNote(); why = "";
            if (v == null) { why = "it is empty"; return false; }
            string bp, point, text;
            if (!v.TryGetValue("bp", out bp) || !IsGuid(bp)) { why = "it names no encounter"; return false; }
            if (!v.TryGetValue("point", out point) || !IsGuid(point)) { why = "it names no enter point"; return false; }
            int cr, avoid, n;
            if (!Int(v, "cr", 0, MaxCR, out cr)) { why = "its challenge rating is not 0 to " + MaxCR; return false; }
            if (!Int(v, "avoid", 0, 2, out avoid)) { why = "its avoidance result is not 0, 1 or 2"; return false; }
            if (!v.TryGetValue("spawns", out text)) text = "";
            string[] entries = (text ?? "").Length == 0 ? new string[0] : text.Split(';');
            if (entries.Length > MaxSpawns) { why = "it lists " + entries.Length + " units (" + MaxSpawns + " at most)"; return false; }
            if (!Int(v, "n", 0, MaxSpawns, out n) || n != entries.Length) { why = "its count does not match its list"; return false; }
            var seen = new HashSet<int>();
            var spawns = new List<EncounterSpawn>();
            for (int i = 0; i < entries.Length; i++)
            {
                string[] p = entries[i].Split('.');
                int g = 0, s = 0;
                if (p.Length != 3) why = "entry " + (i + 1) + " has " + p.Length + " parts, not 3";
                else if (!Index(p[0], 0, MaxIndex, out g) || !Index(p[1], 0, MaxIndex, out s)) why = "entry " + (i + 1) + " does not name a group and a spawner (0 to " + MaxIndex + ")";
                else if (!IsGuid(p[2])) why = "entry " + (i + 1) + " has no unit blueprint guid";
                else if (!seen.Add(g * (MaxIndex + 1) + s)) why = "spawner " + g + "." + s + " is listed twice";
#if COOP_MUT
                if (Mut.On("encounter_dupe_spawner") && why.StartsWith("spawner ", StringComparison.Ordinal)) why = "";
#endif
                if (why != "") return false;
                spawns.Add(new EncounterSpawn(g, s, p[2].ToLowerInvariant()));
            }
            note.Blueprint = bp.ToLowerInvariant(); note.EnterPoint = point.ToLowerInvariant(); note.CR = cr; note.Avoidance = avoid; note.Spawns = spawns;
            return true;
        }

        /// <summary>
        /// The indexes of a decoded note against the encounter blueprint this copy has: groupSizes[g] is the number
        /// of spawners in group g. False (and why) when a group or spawner is not there: the two copies' data differ.
        /// </summary>
        public static bool Fits(EncounterNote note, IList<int> groupSizes, out string why)
        {
            why = "";
            foreach (EncounterSpawn s in note.Spawns)
            {
                if (s.Group >= groupSizes.Count) { why = "the encounter has " + groupSizes.Count + " group(s) here, the host names group " + s.Group; return false; }
#if COOP_MUT
                if (!Mut.On("encounter_fits_no_spawner"))
#endif
                if (s.Spawner >= groupSizes[s.Group]) { why = "group " + s.Group + " has " + groupSizes[s.Group] + " spawner(s) here, the host names spawner " + s.Spawner; return false; }
            }
            return true;
        }

        /// <summary>
        /// The host's "encounter-check" (q886 ch1-thylacine-fork: it answered "ok: this is the host" at once, so "retry 120 H
        /// encounter-check" waited for nothing and the client's check ran on the world map, with no fight anywhere). Now, for
        /// retry: fail while loading or travelling with no fight yet; ok in an area with an encounter or living enemies;
        /// skip once the journey ended without one (the fight the scenario waits for did not come on this road).
        /// </summary>
        public static string HostCheck(bool loading, bool onMap, bool travelling, string where, bool encounter, int enemies, string stats)
        {
            if (loading) return "fail: still loading (" + stats + ")";
            if (onMap && travelling) return "fail: travelling on the world map, no encounter yet (" + stats + ")";
            if (encounter || (!onMap && enemies > 0)) return "ok: this is the host, in " + where + (encounter ? " in an encounter" : "") + " with " + enemies + " living enem" + (enemies == 1 ? "y" : "ies") + " (" + stats + ")";
            return "skip: the host's journey ended " + (onMap ? "on the world map" : "in " + where) + " without an encounter or enemies (" + stats + ")";
        }
    }

    /// <summary>
    /// Client: the host's note, kept until this copy can act on it (it may be in a loading screen when it comes).
    /// Take gives it back once, when the copy is ready, and never after KeepSeconds.
    /// </summary>
    public class EncounterPending
    {
        public const double KeepSeconds = 60;
        EncounterNote _note;
        double _since;

        public bool Waiting { get { return _note != null; } }
        public void Hold(EncounterNote note, double now) { _note = note; _since = now; }
        public void Clear() { _note = null; }

        public EncounterNote Take(bool ready, double now, out string dropped)
        {
            dropped = null;
            if (_note == null) return null;
            if (now - _since > KeepSeconds)
            {
                _note = null;
                dropped = "the host's world-map encounter was not entered here: this copy was not back in the game within " + (int)KeepSeconds + " s";
                return null;
            }
            if (!ready) return null;
            EncounterNote note = _note; _note = null;
            return note;
        }
    }
}
