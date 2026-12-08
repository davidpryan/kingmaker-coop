using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The area membership hook (src/Game/GameBridge.Arealist.cs) belongs to the switch "areafollow" (see OwnerPart).</summary>
        static readonly OwnerPart ArealistOwners = new OwnerPart(FeatureSwitches.AreaFollow, "src/Arealist.cs")
            .Patches("AreaInsidePostfix")
            .Files("GameBridge.Arealist.cs");
    }

    /// <summary>
    /// Issue #368, the rest of step 2 (switch "areafollow", opt-in, both copies), free of game types. A lingering area
    /// spell (Grease, Web, Stinking Cloud, a pit, an enemy's aura) is a separate AreaEffectEntityData on every copy, and
    /// each copy decides by itself, from its own positions, who is inside each tick (UpdateUnits -> UpdateSingleUnit ->
    /// ShouldUnitBeInside); the enter, round and exit actions run for that list. An area on one copy only (a cast
    /// interrupted on the host but finished on the joined copy) keeps applying its effects there.
    ///
    /// With the switch on:
    /// - the host sends <see cref="Topic"/>: every live area (blueprint guid, caster's host id, position, on a unit or
    ///   not, the host ids of the units inside) at most every <see cref="AreaSender.MinGap"/> s when it changed and every
    ///   <see cref="AreaSender.Every"/> s anyway (and at once when a player joins);
    /// - the joined copy pairs each of its areas with one of the host's (<see cref="Arealist.Match"/>: same blueprint and
    ///   caster, nearest within <see cref="Arealist.MatchMeters"/>). For a paired area, a unit is inside here exactly when
    ///   the host's list has it (<see cref="Arealist.Decide"/>; a unit the game here would leave outside is put in only
    ///   if the game could have it inside at all: in the game, alive or the area affects the dead, awake or the area
    ///   does not skip sleepers). An area not paired yet keeps everybody outside; one still unpaired after
    ///   <see cref="Arealist.StraySeconds"/> s and <see cref="Arealist.StrayLists"/> host lists is a stray and is ended
    ///   (ForceEnd). A host area with no area here after the same grace is "missing": logged, counted, and its Fx shown
    ///   on the point until the host's area ends (creating the area itself is not safe: the game builds it from the
    ///   cast's own context, with the spell's DC and caster level, which this copy does not have).
    /// - Saves and buffs inside areas are not touched here: they are "savebuffhost" (#366, the area round's
    ///   ConditionalSaved branches) and "roundsavehost" (#365, a buff's own save each round); damage is the host's
    ///   already (OutcomePrefix), spell resistance is "areahost" (#502). This only fixes for whom those actions run.
    /// The round clock (m_TimeToNextRound) stays each copy's own.
    /// </summary>
    public static class Arealist
    {
        public const string Topic = "area.list";
        /// <summary>The most areas one list carries (sorted, so the same ones every time); the rest are left to the game.</summary>
        public const int MaxAreas = 32;
        /// <summary>The most unit ids per area; an area with more is sent "cut" and the joined copy leaves its membership to the game.</summary>
        public const int MaxIds = 48;
        /// <summary>Two areas of the same blueprint and caster pair when their centres are at most this far apart (metres).</summary>
        public const double MatchMeters = 2.0;
        /// <summary>
        /// Second pass (mod-lag run on the PC, 2026-12-08): an area on the ground (not on a unit) still unpaired after the
        /// first pass pairs with an unpaired host area of the same blueprint and caster up to this far away. A spell aimed
        /// at a unit is placed where that unit stands on each copy when the cast lands, and an enemy running at the party
        /// is metres apart between copies by then: the soak's Stinking Cloud at a charging kobold was never paired, held
        /// everybody out on the joined copy ("in6" on the host, "in0" here) and was then ended as a stray.
        /// </summary>
        public const double FallbackMeters = 15.0;
        /// <summary>A paired area on the ground further than this from the host's is moved onto the host's point (see <see cref="AreaPlan.Move"/>).</summary>
        public const double MoveMeters = 0.25;
        /// <summary>An unpaired area is a stray (or a host area missing) once unpaired this long and over this many host lists.</summary>
        public const double StraySeconds = 3.0;
        public const int StrayLists = 2;
        /// <summary>A list older than this is not acted on (the host stopped sending: a load, a loading screen).</summary>
        public const double StaleSeconds = 4.0;

        /// <summary>Keeps a separator out of a field.</summary>
        static string Field(string s) { return string.IsNullOrEmpty(s) ? "" : s.Replace(";", "_").Replace(",", "_").Replace("|", "_"); }

        /// <summary>Positions travel to 0.01 m: a joined copy moves its area onto the host's point, and the spell resistance
        /// subject (src/Areadecide.cs) rounds that point to whole metres on both copies.</summary>
        static string Num(double v) { return Math.Round(v, 2).ToString("0.0#", CultureInfo.InvariantCulture); }

        /// <summary>One area as the host's list carries it: "bp;caster;x;z;u|p;c|f;id,id,...".</summary>
        public static string EncodeArea(AreaInfo a)
        {
            var ids = (a.Inside ?? new List<string>()).Where(i => !string.IsNullOrEmpty(i) && i.IndexOfAny(new[] { ';', ',', '|' }) < 0)
                .Distinct(StringComparer.Ordinal).OrderBy(i => i, StringComparer.Ordinal).ToList();
            bool cut = a.Cut || ids.Count > MaxIds;
            if (ids.Count > MaxIds) ids = ids.Take(MaxIds).ToList();
            return Field(a.Blueprint) + ";" + Field(a.Caster) + ";" + Num(a.X) + ";" + Num(a.Z) + ";" + (a.OnUnit ? "u" : "p") + ";" + (cut ? "c" : "f") + ";" + string.Join(",", ids.ToArray());
        }

        public static AreaInfo DecodeArea(string s)
        {
            if (s == null) return null;
            string[] p = s.Split(';');
            if (p.Length != 7 || p[0].Length == 0) return null;
            double x, z;
            if (!double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out x) || !double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out z)) return null;
            if ((p[4] != "u" && p[4] != "p") || (p[5] != "c" && p[5] != "f")) return null;
            var a = new AreaInfo { Blueprint = p[0], Caster = p[1], X = x, Z = z, OnUnit = p[4] == "u", Cut = p[5] == "c" };
            foreach (string id in p[6].Split(',')) if (id.Length > 0 && a.Inside.Count < MaxIds) a.Inside.Add(id);
            return a;
        }

        /// <summary>The host's areas in a fixed order (blueprint, caster, x, z), at most <see cref="MaxAreas"/>.</summary>
        public static List<AreaInfo> Sorted(IEnumerable<AreaInfo> areas)
        {
            return (areas ?? new AreaInfo[0]).Where(a => a != null && !string.IsNullOrEmpty(a.Blueprint))
                .OrderBy(a => a.Blueprint, StringComparer.Ordinal).ThenBy(a => a.Caster ?? "", StringComparer.Ordinal)
                .ThenBy(a => Math.Round(a.X, 1)).ThenBy(a => Math.Round(a.Z, 1)).Take(MaxAreas).ToList();
        }

        /// <summary>The message: "map" (the host's map area), "n", and "a0".."a(n-1)".</summary>
        public static Dictionary<string, string> Encode(IEnumerable<AreaInfo> areas, string map)
        {
            List<AreaInfo> list = Sorted(areas);
            var d = new Dictionary<string, string> { { "map", map ?? "" }, { "n", list.Count.ToString(CultureInfo.InvariantCulture) } };
            for (int i = 0; i < list.Count; i++) d["a" + i.ToString(CultureInfo.InvariantCulture)] = EncodeArea(list[i]);
            return d;
        }

        /// <summary>False when the message cannot be read; an area that cannot be read is left out.</summary>
        public static bool Decode(Dictionary<string, string> v, out string map, out List<AreaInfo> areas)
        {
            map = ""; areas = new List<AreaInfo>();
            string n; int count;
            if (v == null || !v.TryGetValue("n", out n) || !int.TryParse(n, NumberStyles.Integer, CultureInfo.InvariantCulture, out count) || count < 0) return false;
            string m; if (v.TryGetValue("map", out m) && m != null) map = m;
            for (int i = 0; i < count && i < MaxAreas; i++)
            {
                string s; if (!v.TryGetValue("a" + i.ToString(CultureInfo.InvariantCulture), out s)) continue;
                AreaInfo a = DecodeArea(s);
                if (a != null) areas.Add(a);
            }
            return true;
        }

        /// <summary>
        /// Pairs areas here with the host's: same blueprint and caster, centres at most <see cref="MatchMeters"/> apart, the
        /// nearest pairs first (ties: lower indices first). Then, for what is left, areas on the ground (neither on a unit)
        /// up to <see cref="FallbackMeters"/> apart, nearest first. Result[i] is the host index for local i, or -1.
        /// </summary>
        public static int[] Match(IList<AreaInfo> host, IList<AreaInfo> here)
        {
            host = host ?? new AreaInfo[0]; here = here ?? new AreaInfo[0];
            var result = Enumerable.Repeat(-1, here.Count).ToArray();
            var hostTaken = new HashSet<int>();
            Pass(host, here, result, hostTaken, MatchMeters, false);
#if COOP_MUT
            if (!Mut.On("arealist_no_fallback"))
#endif
            Pass(host, here, result, hostTaken, FallbackMeters, true);
            return result;
        }

        static void Pass(IList<AreaInfo> host, IList<AreaInfo> here, int[] result, HashSet<int> hostTaken, double within, bool groundOnly)
        {
            var pairs = new List<KeyValuePair<double, KeyValuePair<int, int>>>();
            for (int i = 0; i < here.Count; i++)
            {
                if (result[i] >= 0) continue;
                for (int j = 0; j < host.Count; j++)
                {
                    if (hostTaken.Contains(j)) continue;
                    AreaInfo a = here[i], b = host[j];
                    if (a == null || b == null || a.Blueprint != b.Blueprint || (a.Caster ?? "") != (b.Caster ?? "")) continue;
                    if (groundOnly && (a.OnUnit || b.OnUnit)) continue;
                    double d = Distance(a, b);
#if COOP_MUT
                    if (Mut.On("arealist_match_any_distance")) d = 0;
#endif
                    if (d <= within) pairs.Add(new KeyValuePair<double, KeyValuePair<int, int>>(d, new KeyValuePair<int, int>(i, j)));
                }
            }
            foreach (var p in pairs.OrderBy(p => p.Key).ThenBy(p => p.Value.Key).ThenBy(p => p.Value.Value))
            {
                if (result[p.Value.Key] >= 0 || hostTaken.Contains(p.Value.Value)) continue;
                result[p.Value.Key] = p.Value.Value; hostTaken.Add(p.Value.Value);
            }
        }

        public static double Distance(AreaInfo a, AreaInfo b)
        {
            double dx = a.X - b.X, dz = a.Z - b.Z;
            return Math.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// Whether a unit is inside an area here. <paramref name="host"/>: null = leave it to the game (no usable list, or
        /// the host's entry was cut); else whether the host's list has it. <paramref name="local"/>: the game's own answer.
        /// <paramref name="eligible"/>: the game could have the unit inside at all (in the game, alive or AffectDead, awake
        /// or not IgnoreSleepingUnits). The host's "inside" puts a unit in only when eligible; its "outside" always wins.
        /// </summary>
        public static bool Decide(bool local, bool? host, bool eligible)
        {
            if (host == null) return local;
#if COOP_MUT
            if (Mut.On("arealist_put_in_ineligible")) return host.Value;
#endif
            return host.Value && (local || eligible);
        }

        /// <summary>A host area's own name for the "missing" tracking: blueprint, caster and point (not the point for one on a unit).</summary>
        public static string HostKey(AreaInfo a)
        {
            return (a.Blueprint ?? "?") + "@" + (string.IsNullOrEmpty(a.Caster) ? "none" : a.Caster) + "@"
                + (a.OnUnit ? "unit" : Math.Round(a.X).ToString("0", CultureInfo.InvariantCulture) + "," + Math.Round(a.Z).ToString("0", CultureInfo.InvariantCulture));
        }
    }

    /// <summary>One area: the host's list entry, or the joined copy's own area described the same way (Id = its UniqueId here).</summary>
    public sealed class AreaInfo
    {
        public string Id;
        public string Blueprint, Caster;
        public double X, Z;
        public bool OnUnit, Cut;
        public List<string> Inside = new List<string>();
    }

    /// <summary>Host: when to send the list (changed, at most every MinGap s; every Every s anyway; at once on a join). Nothing while alone.</summary>
    public sealed class AreaSender
    {
        public const double MinGap = 0.25, Every = 1.0;
        string _sent;
        double _sentAt = double.NegativeInfinity;
        int _players, _arrivals;
        public int Sent { get; private set; }

        public Dictionary<string, string> HostTick(double now, IEnumerable<AreaInfo> areas, string map, int players, int arrivals = 0)
        {
            if (players < 2) { _players = players; _arrivals = arrivals; return null; }
            Dictionary<string, string> msg = Arealist.Encode(areas, map);
            string enc = string.Join("\n", msg.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value).ToArray());
            bool joined = players > _players || arrivals != _arrivals;
            _players = players; _arrivals = arrivals;
            bool due = joined || now < _sentAt || now - _sentAt >= Every || (enc != _sent && now - _sentAt >= MinGap);
            if (!due) return null;
            _sent = enc; _sentAt = now; Sent++;
            return msg;
        }

        public void Reset() { _sent = null; _sentAt = double.NegativeInfinity; _players = 0; _arrivals = 0; Sent = 0; }
    }

    /// <summary>What the joined copy does with one of its own areas.</summary>
    public enum AreaVerdict { Follow, Wait, End }

    /// <summary>
    /// Joined copy: the host's newest list, the pairing, and what to do with each area here. Plan() runs a few times a
    /// second from the game's tick; Inside() answers the membership hook from the last plan.
    /// </summary>
    public sealed class AreaFollow
    {
        sealed class Track { public double Since; public int ListsAt; }

        public string Map { get; private set; } = "";
        public List<AreaInfo> Host { get; private set; } = new List<AreaInfo>();
        public bool Known { get; private set; }
        public int Received { get; private set; }
        public double ReceivedAt { get; private set; } = double.NegativeInfinity;

        readonly Dictionary<string, Track> _unpaired = new Dictionary<string, Track>(StringComparer.Ordinal);
        readonly Dictionary<string, Track> _missing = new Dictionary<string, Track>(StringComparer.Ordinal);
        readonly Dictionary<string, AreaVerdict> _verdict = new Dictionary<string, AreaVerdict>(StringComparer.Ordinal);
        readonly Dictionary<string, AreaInfo> _paired = new Dictionary<string, AreaInfo>(StringComparer.Ordinal);
        readonly Dictionary<string, HashSet<string>> _insideSets = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        readonly HashSet<string> _endedIds = new HashSet<string>(StringComparer.Ordinal);
        readonly HashSet<string> _missingSeen = new HashSet<string>(StringComparer.Ordinal);
        bool _planned;

        /// <summary>Counters for the log and the bot. Moved: areas here moved onto the host's point (each once, see <see cref="AreaPlan.Move"/>).</summary>
        public int Ended, MissingSeen, KeptOut, PutIn, Moved;
        readonly HashSet<string> _movedIds = new HashSet<string>(StringComparer.Ordinal);

        public bool OnMessage(Dictionary<string, string> v, double now)
        {
            string map; List<AreaInfo> areas;
            if (!Arealist.Decode(v, out map, out areas)) return false;
            Map = map; Host = areas; Known = true; Received++; ReceivedAt = now;
            return true;
        }

        public bool Usable(double now, string localMap)
        {
            return Known && now >= ReceivedAt && now - ReceivedAt <= Arealist.StaleSeconds && (Map == "" || Map == (localMap ?? ""));
        }

        /// <summary>The plan for this copy's live areas. Areas it says End should be ended now (once each).</summary>
        public AreaPlan Plan(IList<AreaInfo> here, double now, string localMap)
        {
            var plan = new AreaPlan();
            _verdict.Clear(); _paired.Clear(); _insideSets.Clear();
            if (!Usable(now, localMap)) { _planned = false; return plan; }
            _planned = true;
            here = here ?? new AreaInfo[0];
            int[] m = Arealist.Match(Host, here);
            var hostPaired = new HashSet<int>(m.Where(j => j >= 0));
            var live = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < here.Count; i++)
            {
                AreaInfo a = here[i];
                if (a == null || a.Id == null) continue;
                live.Add(a.Id);
                if (m[i] >= 0)
                {
                    _unpaired.Remove(a.Id);
                    AreaInfo h = Host[m[i]];
                    _verdict[a.Id] = AreaVerdict.Follow; _paired[a.Id] = h;
                    if (!h.Cut) _insideSets[a.Id] = new HashSet<string>(h.Inside, StringComparer.Ordinal);
                    plan.Follow.Add(a.Id);
#if COOP_MUT
                    if (!Mut.On("arealist_no_move"))
#endif
                    if (!a.OnUnit && !h.OnUnit && Arealist.Distance(a, h) > Arealist.MoveMeters)
                    {
                        plan.Move.Add(new AreaMove { Id = a.Id, X = h.X, Z = h.Z, From = Arealist.Distance(a, h) });
                        if (_movedIds.Add(a.Id)) Moved++;
                    }
                    continue;
                }
                Track t;
                if (!_unpaired.TryGetValue(a.Id, out t)) { t = new Track { Since = now, ListsAt = Received }; _unpaired[a.Id] = t; }
                bool stray = now - t.Since >= Arealist.StraySeconds && Received - t.ListsAt >= Arealist.StrayLists;
#if COOP_MUT
                if (Mut.On("arealist_no_grace")) stray = true;
#endif
                if (stray || _endedIds.Contains(a.Id))
                {
                    _verdict[a.Id] = AreaVerdict.End;
                    if (_endedIds.Add(a.Id)) { plan.End.Add(a.Id); Ended++; }
                }
                else { _verdict[a.Id] = AreaVerdict.Wait; plan.Wait.Add(a.Id); }
            }
            foreach (string gone in _unpaired.Keys.Where(k => !live.Contains(k)).ToList()) _unpaired.Remove(gone);
            if (_endedIds.Count > 1024) _endedIds.RemoveWhere(k => !live.Contains(k));
            if (_movedIds.Count > 1024) _movedIds.RemoveWhere(k => !live.Contains(k));

            var hostKeys = new HashSet<string>(StringComparer.Ordinal);
            for (int j = 0; j < Host.Count; j++)
            {
                string key = Arealist.HostKey(Host[j]);
                hostKeys.Add(key);
                if (hostPaired.Contains(j)) { _missing.Remove(key); continue; }
                Track t;
                if (!_missing.TryGetValue(key, out t)) { t = new Track { Since = now, ListsAt = Received }; _missing[key] = t; }
                if (now - t.Since >= Arealist.StraySeconds && Received - t.ListsAt >= Arealist.StrayLists)
                {
                    plan.Missing.Add(Host[j]);
                    if (_missingSeen.Add(key)) { MissingSeen++; plan.NewlyMissing.Add(Host[j]); }
                }
            }
            foreach (string gone in _missing.Keys.Where(k => !hostKeys.Contains(k)).ToList()) _missing.Remove(gone);
            if (_missingSeen.Count > 1024) _missingSeen.RemoveWhere(k => !hostKeys.Contains(k));
            return plan;
        }

        /// <summary>
        /// The host's answer for a unit (its host id) in an area here (its id here): null = leave it to the game (no usable
        /// list at the last plan, or the host's entry was cut); false for an area not paired (waiting or ended).
        /// </summary>
        public bool? Inside(string areaId, string unitHostId)
        {
            if (!_planned || areaId == null) return null;
            AreaVerdict v;
            if (!_verdict.TryGetValue(areaId, out v)) return false;   // newer than the last plan: not paired yet
            if (v != AreaVerdict.Follow) return false;
            HashSet<string> set;
            if (!_insideSets.TryGetValue(areaId, out set)) return null;   // cut: the game decides
            return unitHostId != null && set.Contains(unitHostId);
        }

        /// <summary>The verdict of the last plan for an area here (null when it had none).</summary>
        public AreaVerdict? VerdictOf(string areaId) { AreaVerdict v; return areaId != null && _verdict.TryGetValue(areaId, out v) ? v : (AreaVerdict?)null; }

        /// <summary>The host's entry paired with an area here at the last plan, or null.</summary>
        public AreaInfo PairedWith(string areaId) { AreaInfo h; return areaId != null && _paired.TryGetValue(areaId, out h) ? h : null; }

        public void Reset()
        {
            Map = ""; Host = new List<AreaInfo>(); Known = false; Received = 0; ReceivedAt = double.NegativeInfinity;
            _unpaired.Clear(); _missing.Clear(); _verdict.Clear(); _paired.Clear(); _insideSets.Clear(); _endedIds.Clear(); _missingSeen.Clear(); _movedIds.Clear();
            _planned = false;
        }

        /// <summary>One line for the log and the bot.</summary>
        public string Report()
        {
            return "host lists " + Received + ", host areas " + Host.Count + ", strays ended " + Ended + ", missing seen " + MissingSeen + ", kept out " + KeptOut + ", put in " + PutIn + ", moved " + Moved;
        }
    }

    /// <summary>
    /// Joined copy: notices a paired area whose units inside here have differed from the host's (of the units this copy
    /// knows) for <see cref="Seconds"/> s, so the log says why once per area (at most <see cref="MaxLogs"/> a session).
    /// Added after the PC soak of 2026-12-08 (host "in6", joined "in0" with no stray ended): the log had nothing to tell
    /// a pairing failure from a spell resistance hold or an id that does not match.
    /// </summary>
    public sealed class AreaInsideWatch
    {
        public const double Seconds = 3.0;
        public const int MaxLogs = 8;
        readonly Dictionary<string, double> _since = new Dictionary<string, double>(StringComparer.Ordinal);
        readonly HashSet<string> _told = new HashSet<string>(StringComparer.Ordinal);
        public int Differing, Logged;

        /// <summary>
        /// True once per area when its count here has differed from the host's for Seconds s of unpaused play.
        /// <paramref name="paused"/>: the game is paused here. No area ticks then (2.1.7b: AreaEffectsController runs in
        /// the Default, Dialog and Rest modes only), so who is inside stays as the last tick left it: a cloud that the
        /// host's auto-pause froze before it was paired here shows nobody inside for the whole pause (issue #745). A
        /// pause starts the clock again; the difference counts once the areas tick.
        /// </summary>
        public bool Note(string areaId, int hostKnown, int here, double now, bool paused = false)
        {
            if (areaId == null) return false;
            if (hostKnown == here || paused) { _since.Remove(areaId); return false; }
            double since;
            if (!_since.TryGetValue(areaId, out since) || now < since) { _since[areaId] = now; return false; }
            if (now - since < Seconds || _told.Contains(areaId)) return false;
            _told.Add(areaId); Differing++;
            if (Logged >= MaxLogs) return false;
            Logged++;
            return true;
        }

        /// <summary>Forget areas no longer live.</summary>
        public void Keep(ICollection<string> live)
        {
            foreach (string k in _since.Keys.Where(k => !live.Contains(k)).ToList()) _since.Remove(k);
            if (_told.Count > 1024) _told.RemoveWhere(k => !live.Contains(k));
        }

        public void Reset() { _since.Clear(); _told.Clear(); }
    }

    public sealed class AreaPlan
    {
        public readonly List<string> Follow = new List<string>(), Wait = new List<string>(), End = new List<string>();
        /// <summary>Host areas with no area here past the grace (every plan), and those seen missing for the first time.</summary>
        public readonly List<AreaInfo> Missing = new List<AreaInfo>(), NewlyMissing = new List<AreaInfo>();
        /// <summary>
        /// Paired areas on the ground that stand more than <see cref="Arealist.MoveMeters"/> from the host's: the game part
        /// moves each onto the host's point (every plan, so it stays there). The game asks only units within an area's
        /// shape bounds whether they are inside (2.1.7b IL: AreaEffectEntityData.UpdateUnits, InteractiveObjectGrid
        /// GetInBounds), so an area metres off here never even asks about the host's units at its far side.
        /// </summary>
        public readonly List<AreaMove> Move = new List<AreaMove>();
    }

    /// <summary>One area here to move onto the host's point (x, z in metres; From: how far off it was).</summary>
    public struct AreaMove
    {
        public string Id;
        public double X, Z, From;
    }
}
