using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The area round hooks (src/Game/GameBridge.Arearound.cs) belong to the switch "scriptrolls" (see OwnerPart).</summary>
        static readonly OwnerPart ArearoundOwners = new OwnerPart(FeatureSwitches.ScriptRolls, "src/Arearound.cs")
            .Patches("ArearoundRoundPrefix", "ArearoundRoundPostfix")
            .Files("GameBridge.Arearound.cs");
    }

    /// <summary>
    /// Scripted rolls inside an area effect's round (thread "scriptroll", switch "scriptrolls"; blueprint scan row 2,
    /// docs/risks/blueprint-scan-random.md), free of game types.
    ///
    /// An area effect (an enemy's gaze, a storm) runs its Round actions once per 6 s of game time for every unit inside
    /// (2.1.7b IL: AreaEffectEntityData's execution process calls BlueprintAbilityAreaEffect.HandleRound, then sets
    /// m_TimeToNextRound to 6; AbilityAreaEffectRunAction.OnRound runs Round for each of UnitsInside). A RandomAction
    /// there (WildGazeAreaEffect: two branches, one a saving throw) used to be paired by its element name plus a count of
    /// runs on each copy. Every area of that blueprint, every unit inside and every round shared that one count, so one
    /// unit inside on one copy only for one round, two gazes whose rounds come in another order here, or an area that
    /// ended a round earlier shifted every later pick onto the wrong run, silently.
    ///
    /// Now such a roll is keyed by what both copies share and cannot drift:
    /// - the area: <see cref="Tag"/> (blueprint, caster's host id, and the target's host id for an area on a unit or the
    ///   point for one on the ground; a joined copy whose area is paired with the host's by "areafollow" takes the host's
    ///   point, so rounding cannot split them);
    /// - the unit the round runs for (its host id);
    /// - the area's own round number as the occurrence. Each copy counts the rounds of each area itself (they come on its
    ///   own clock, so a late copy runs round k later, but it is still round k). The count is a subject of the host
    ///   decision channel (<see cref="RoundSubject"/>), so the host's epoch table carries it to a copy that loads the
    ///   host's save while an area lives.
    /// The host sends each result with that occurrence (DecisionHost.DecideAt); a joined copy asks for exactly that one
    /// (DecisionStore.AskAt). A round one copy has and the other has not leaves one result unused or one own roll; it
    /// shifts nothing. Every joined copy does the same with the same results, so it holds for any number of players.
    /// Subjects of an area that ended long ago are forgotten (<see cref="RoundTags"/>), so the table stays small.
    /// </summary>
    public static class Arearound
    {
        public const string Domain = Decisions.AreaRound;
        const string RoundPrefix = "round|";

        /// <summary>
        /// The area's name on every copy: "&lt;blueprint guid&gt;@&lt;caster host id&gt;@u:&lt;target host id&gt;" for an
        /// area on a unit (it moves with it), "...@p:&lt;x&gt;,&lt;z&gt;" for one on the ground (metres, one decimal, as the
        /// "area.list" message carries them). Null without a blueprint.
        /// </summary>
        public static string Tag(string blueprintGuid, string casterHostId, bool onUnit, string targetHostId, double x, double z)
        {
            if (string.IsNullOrEmpty(blueprintGuid)) return null;
            string where = onUnit && !string.IsNullOrEmpty(targetHostId) ? "u:" + Clean(targetHostId) : "p:" + Num(x) + "," + Num(z);
            return Clean(blueprintGuid) + "@" + (string.IsNullOrEmpty(casterHostId) ? "none" : Clean(casterHostId)) + "@" + where;
        }

        /// <summary>A number as the tag writes it: one decimal, invariant (the same text the host's list decodes to).</summary>
        public static string Num(double v) { return Math.Round(v, 1).ToString("0.0", CultureInfo.InvariantCulture); }

        static string Clean(string s) { return s.Replace("|", "_").Replace("@", "_"); }

        /// <summary>
        /// The short name of an area tag in subjects: "a" and 16 hex digits of a 64-bit FNV-1a hash of the tag's
        /// characters (the same on every copy and every runtime, unlike string.GetHashCode). The full tag spelled out in
        /// a roll's subject (blueprint 32, three unit ids of 36) went past the channel's 200 characters, so every roll in
        /// the first game run (PC, 2026-12-08) fell back to the count.
        /// </summary>
        public static string Key(string tag)
        {
            ulong h = 14695981039346656037UL;
            foreach (char c in tag ?? "") { h ^= c; h *= 1099511628211UL; }
            return "a" + h.ToString("x16", CultureInfo.InvariantCulture);
        }

        /// <summary>The subject that counts an area's rounds (occurrence = rounds run so far): "round|&lt;key&gt;".</summary>
        public static string RoundSubject(string tag) { return RoundPrefix + Key(tag); }

        /// <summary>
        /// The subject of one scripted roll element in an area's round for one unit: "&lt;kind&gt;|&lt;element&gt;@&lt;key&gt;|&lt;unit&gt;";
        /// null when a part is missing or it is too long for the channel (the roll then falls back to the element's count).
        /// </summary>
        public static string Subject(string kind, string elementName, string tag, string unitHostId)
        {
            if (string.IsNullOrEmpty(kind) || string.IsNullOrEmpty(tag) || string.IsNullOrEmpty(unitHostId)) return null;
            string s = kind + "|" + Clean(elementName ?? "") + "@" + Key(tag) + "|" + Clean(unitHostId);
            return s.Length > Decisions.MaxSubject ? null : s;
        }

        /// <summary>The area key (<see cref="Key"/>) a subject of this domain belongs to (a round counter or a roll), or null.</summary>
        public static string KeyOf(string subject)
        {
            if (subject == null) return null;
            if (subject.StartsWith(RoundPrefix, StringComparison.Ordinal)) return subject.Substring(RoundPrefix.Length);
            int bar = subject.IndexOf('|'), at = bar < 0 ? -1 : subject.IndexOf('@', bar + 1), last = subject.LastIndexOf('|');
            if (bar < 0 || at < 0 || last <= at) return null;
            return subject.Substring(at + 1, last - at - 1);
        }
    }

    /// <summary>
    /// A joined copy's round count per local area (second review pass, M6). The area's tag can change during its life
    /// on a joined copy: round 0 runs before "areafollow" has paired it with the host's area (so it is named by its own
    /// point), the pairing is dropped when the host's list is old, and a host id can be mapped late. Counting by the
    /// tag restarted the count at 0 under each new name, a permanent off-by-one (every pick took the host's previous
    /// round). So the count belongs to the area itself (its UniqueId here) and the tag only builds the subjects.
    /// The first round seen here (session start, or after a load: <see cref="Clear"/>) is seeded from the store's count
    /// for the tag, which a loaded host save sets from the host's table; when the tag later changes to one the store
    /// already counts further than this area's own count (the host's table named the area by the host's point, and
    /// the pairing came after the first round), the seed moves up to it and the rounds run here since are kept on top.
    /// </summary>
    public sealed class AreaRoundCounter
    {
        public const int Max = 1024;
        sealed class Entry { public string Tag; public long Seed, Run; }
        readonly Dictionary<string, Entry> _e = new Dictionary<string, Entry>(StringComparer.Ordinal);

        /// <summary>
        /// A round of the local area <paramref name="localId"/> starts under <paramref name="tag"/>; <paramref name="storeNext"/>:
        /// the store's count for that tag's round subject now. The round's number.
        /// </summary>
        public long Begin(string localId, string tag, long storeNext)
        {
            if (string.IsNullOrEmpty(localId)) return storeNext;
            Entry e;
            if (!_e.TryGetValue(localId, out e))
            {
                if (_e.Count >= Max) _e.Clear();
                _e[localId] = e = new Entry { Tag = tag, Seed = storeNext };
            }
            else if (e.Tag != tag)
            {
                // The store counts further than this area has run here: the host's table (a load, or joining mid-area)
                // knew it under this name. A name this area had before is never further: its count is only this area's
                // own passes on top of the seed.
                if (storeNext > e.Seed + e.Run) e.Seed = storeNext;
                e.Tag = tag;
            }
            long round = e.Seed + e.Run;
            e.Run++;
            return round;
        }

        /// <summary>The next round of a local area, or -1 when it has had none here.</summary>
        public long Next(string localId) { Entry e; return localId != null && _e.TryGetValue(localId, out e) ? e.Seed + e.Run : -1; }

        /// <summary>Areas that are no longer live here go.</summary>
        public void Retain(ICollection<string> liveIds)
        {
            var drop = new List<string>();
            foreach (string k in _e.Keys) if (liveIds == null || !liveIds.Contains(k)) drop.Add(k);
            foreach (string k in drop) _e.Remove(k);
        }

        public int Count { get { return _e.Count; } }
        public void Clear() { _e.Clear(); }
    }

    /// <summary>
    /// The area rounds being run on this copy right now (a stack: a round's actions can start another area's round in
    /// the same frame). The game part pushes one at HandleRound's start and pops it at the end; a scripted roll inside
    /// reads the top. A frame number on each entry drops one whose end never ran (the game caught an exception).
    /// </summary>
    public sealed class RoundScopes
    {
        public sealed class Scope { public string Tag; public long Round; public int Frame; }
        readonly List<Scope> _open = new List<Scope>();
        public const int Max = 16;

        public void Push(string tag, long round, int frame)
        {
            for (int i = _open.Count - 1; i >= 0; i--) if (_open[i].Frame != frame) _open.RemoveAt(i);
            if (_open.Count >= Max) _open.Clear();
            _open.Add(new Scope { Tag = tag, Round = round, Frame = frame });
        }

        public void Pop() { if (_open.Count > 0) _open.RemoveAt(_open.Count - 1); }

        /// <summary>The innermost round open in this frame, or null (not inside an area's round).</summary>
        public Scope Current(int frame)
        {
            if (_open.Count == 0) return null;
            Scope s = _open[_open.Count - 1];
            return s.Frame == frame ? s : null;
        }

        public int Count { get { return _open.Count; } }
        public void Clear() { _open.Clear(); }
    }

    /// <summary>
    /// Which area tags had a round on this copy and when, so the subjects of areas that ended go from the host's table
    /// and the joined copy's store: a tag not live here and without a round for <see cref="ForgetSeconds"/> is stale.
    /// A tag that comes back within that time (the same caster casts the same area on the same spot) keeps its count on
    /// both copies.
    /// </summary>
    public sealed class RoundTags
    {
        public const double ForgetSeconds = 60;
        public const int Max = 2048;
        readonly Dictionary<string, double> _last = new Dictionary<string, double>(StringComparer.Ordinal);

        public void Seen(string tag, double now)
        {
            if (string.IsNullOrEmpty(tag)) return;
            if (_last.Count >= Max && !_last.ContainsKey(tag)) DropOldest();
            _last[tag] = now;
        }

        void DropOldest()
        {
            string old = null; double at = double.MaxValue;
            foreach (var kv in _last) if (kv.Value < at) { at = kv.Value; old = kv.Key; }
            if (old != null) _last.Remove(old);
        }

        /// <summary>The stale tags (removed from the list): not in <paramref name="live"/> and no round for the forget time.</summary>
        public List<string> TakeStale(ICollection<string> live, double now)
        {
            var stale = new List<string>();
            foreach (var kv in _last)
                if (now - kv.Value >= ForgetSeconds && (live == null || !live.Contains(kv.Key))) stale.Add(kv.Key);
            foreach (string t in stale) _last.Remove(t);
            return stale;
        }

        public int Count { get { return _last.Count; } }
        public void Clear() { _last.Clear(); }
    }

    /// <summary>
    /// The picks made in area rounds on this copy, for the bot's "area-picks": per area tag, per round, per unit, the
    /// branch and where it came from ("h": the host's, "o": rolled here). Bounded; the oldest rounds go first.
    /// </summary>
    public sealed class RoundPickLog
    {
        public const int Max = 4096;
        sealed class Entry { public string Tag, Unit, Value; public long Round; public bool Host; }
        readonly List<Entry> _e = new List<Entry>();

        public void Note(string tag, long round, string unit, string value, bool fromHost)
        {
            if (_e.Count >= Max) _e.RemoveRange(0, Max / 4);
            _e.Add(new Entry { Tag = tag ?? "", Round = round, Unit = unit ?? "", Value = value ?? "-", Host = fromHost });
        }

        /// <summary>
        /// Rounds <paramref name="from"/> to <paramref name="to"/> (inclusive) of every tag, in a fixed order, as
        /// "&lt;tag#&gt;r&lt;round&gt;:&lt;unit&gt;=&lt;value&gt;" joined by spaces; tags are numbered in their sorted order so
        /// the text is the same on two copies that ran the same picks. <paramref name="own"/> counts the own rolls in it.
        /// <paramref name="unit"/>: only that unit's picks (null: all).
        /// </summary>
        public string Digest(long from, long to, out int own, out int count, string unit = null)
        {
            own = 0; count = 0;
            var tags = new SortedSet<string>(StringComparer.Ordinal);
            var rows = new List<Entry>();
            foreach (var x in _e) if (x.Round >= from && x.Round <= to && (unit == null || x.Unit == unit)) { rows.Add(x); tags.Add(x.Tag); }
            var num = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string t in tags) num[t] = num.Count;
            rows.Sort((a, b) =>
            {
                int c = string.CompareOrdinal(a.Tag, b.Tag); if (c != 0) return c;
                c = a.Round.CompareTo(b.Round); if (c != 0) return c;
                return string.CompareOrdinal(a.Unit, b.Unit);
            });
            var parts = new List<string>();
            foreach (var x in rows)
            {
                if (!x.Host) own++;
                count++;
                parts.Add("a" + num[x.Tag].ToString(CultureInfo.InvariantCulture) + "r" + x.Round.ToString(CultureInfo.InvariantCulture) + ":" + Short(x.Unit) + "=" + x.Value);
            }
            return parts.Count == 0 ? "(none)" : string.Join(" ", parts.ToArray());
        }

        static string Short(string id) { return id.Length <= 8 ? id : id.Substring(0, 8); }

        public int Count { get { return _e.Count; } }
        public void Clear() { _e.Clear(); }
    }
}
