using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    // Issue #368 step 2, first part (switch "areahost", opt-in, both copies): a lingering area spell's spell resistance
    // roll for each unit is the host's, on the host-decisions channel (src/Decisions.cs, domain "areasr").
    //
    // The game rolls spell resistance once per area and unit: AreaEffectEntityData.TryOvercomeSpellResistance(unit)
    // (private) triggers RuleSpellResistanceCheck the first time the unit would enter and keeps the result in the
    // area's m_SR list; a unit that resisted never enters (no enter, round or exit actions for it). Each copy rolled
    // its own, so the same unit could be in the Web on one copy and untouched on the other for the whole spell.
    // With the switch on, the host sends each first result as a decision; a joined copy holds the unit outside the area
    // for up to WaitSeconds until the host's result is there, then uses it for the rest of that area's life. Without a
    // result in time it rolls its own (counted "own", logged) and never takes a late result.
    //
    // The subject must be the same on both copies, and the area's UniqueId is made per copy, so it is built from what
    // both share: the area blueprint, the caster's host id, the area's position in whole metres, and the unit's host id.
    // Two areas of the same spell by the same caster on the same square metre share subjects; the occurrence keeps
    // them apart in the order they ask. No game, Unity or Steam types here.
    public static class Areadecide
    {
        public const string Domain = "areasr";
        public const double WaitSeconds = 1.5;
        public const string Overcome = "1", Resisted = "0";

        /// <summary>The area part of a subject: "&lt;blueprint guid&gt;@&lt;caster host id&gt;@&lt;x&gt;,&lt;z&gt;" (metres, rounded).</summary>
        public static string AreaKey(string blueprintGuid, string casterHostId, double x, double z)
        {
            return (blueprintGuid ?? "?") + "@" + (string.IsNullOrEmpty(casterHostId) ? "none" : casterHostId) + "@"
                + Math.Round(x).ToString("0", CultureInfo.InvariantCulture) + "," + Math.Round(z).ToString("0", CultureInfo.InvariantCulture);
        }

        /// <summary>A decision subject: the area key and the unit's host id; null when it would be too long for the channel.</summary>
        public static string Subject(string areaKey, string unitHostId)
        {
            string s = (areaKey ?? "?") + "|" + (unitHostId ?? "?");
            return s.Length > Decisions.MaxSubject ? null : s;
        }

        public static string Value(bool overcome) { return overcome ? Overcome : Resisted; }

        /// <summary>The host's value read back; null when it is not one of the two.</summary>
        public static bool? Parse(string value)
        {
            if (value == Overcome) return true;
            if (value == Resisted) return false;
            return null;
        }
    }

    /// <summary>
    /// One copy's settled results per (area id on this copy, unit id on this copy): what the game itself keeps in the
    /// area's m_SR, kept here because a forced answer skips the game's own list. Also the host's "already sent" set.
    /// </summary>
    public sealed class AreaSrTable
    {
        public const int Cap = 4096;
        readonly Dictionary<string, bool> _known = new Dictionary<string, bool>();
        readonly Dictionary<string, KeyValuePair<string, long>> _own = new Dictionary<string, KeyValuePair<string, long>>();

        static string K(string areaId, string unitId) { return (areaId ?? "") + "|" + (unitId ?? ""); }

        public bool TryGet(string areaId, string unitId, out bool overcome) { return _known.TryGetValue(K(areaId, unitId), out overcome); }

        public void Set(string areaId, string unitId, bool overcome)
        {
            if (_known.Count >= Cap) _known.Clear();   // areas end; the game keeps its own list for what it rolled itself
            _known[K(areaId, unitId)] = overcome;
        }

        public int Count { get { return _known.Count; } }

        /// <summary>Joined copy: this copy rolls its own for an occurrence; the result is told after the game's roll.</summary>
        public void ExpectOwn(string areaId, string unitId, string subject, long occ) { if (_own.Count >= Cap) _own.Clear(); _own[K(areaId, unitId)] = new KeyValuePair<string, long>(subject, occ); }

        /// <summary>The own roll waiting for its result, removed; false when none.</summary>
        public bool TakeOwn(string areaId, string unitId, out string subject, out long occ)
        {
            KeyValuePair<string, long> kv; subject = null; occ = 0;
            if (!_own.TryGetValue(K(areaId, unitId), out kv)) return false;
            _own.Remove(K(areaId, unitId)); subject = kv.Key; occ = kv.Value;
            return true;
        }

        public void Clear() { _known.Clear(); _own.Clear(); }
    }
}
