using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The script zone hooks and lookups (src/Game/GameBridge.Zonesync.cs) belong to the switch "zonehost".</summary>
        static readonly OwnerPart ZonesyncOwners = new OwnerPart(FeatureSwitches.ZoneHost, "src/Zonesync.cs")
            .Patches("ZoneAddPrefix", "ZoneRemovePrefix", "ZoneEnterActionsPrefix", "ZoneExitActionsPrefix").Files("GameBridge.Zonesync.cs");
    }

    /// <summary>
    /// Script zones decided by the host (switch "zonehost", both copies; the game data scan's risk #1,
    /// docs/risks/game-data-scan.md). Free of game types.
    ///
    /// The game (2.1.7b IL, read 2026-12-07): every enter and exit of a script zone goes through two private methods of
    /// Kingmaker.View.MapObjects.SriptZones.ScriptZone, AddUnit(UnitEntityData unit) and RemoveUnit(UnitEntityData unit).
    /// Each changes the zone's inside set (m_Inside), runs the zone blueprint's Enter/ExitActions (OnUnitEnter/Exit, under
    /// TriggerConditions), invokes the scene's OnUnitEntered/Exited events, raises IScriptZoneHandler (ScriptZoneTrigger
    /// and every other listener) and, for a once-only zone, switches the zone off. They are called from
    /// ScriptZone.CheckUnit (ScriptZoneController.Tick, for every awake unit that moved this tick, from this copy's own
    /// positions) and from HandleUnitDestroyed/HandleUnitDeath. So each copy decided on its own, and a cutscene, spawn or
    /// fight a zone starts could start on one copy only.
    ///
    /// The rule: the host's copy decides. On the host each AddUnit/RemoveUnit is sent on the host decision channel
    /// (domain "zone", subject zone id + unit's host id, value "in" or "out"), and the host puts each zone's inside set in
    /// the record stream (type "zone", every second). A joined copy whose host decides outcomes skips every AddUnit and
    /// RemoveUnit of its own and runs the host's, in order, once each: the same method on the same zone with the same
    /// unit, so the same actions, events and once-only switch-off happen there. An event for a zone or unit this copy
    /// does not have (yet) waits up to <see cref="MaxWaitSeconds"/>, then is dropped and logged. The inside sets of the
    /// two copies are compared against the host's records; a difference that lasts (an event the channel could not
    /// carry, a load) is fixed silently (the set only, no actions: the actions either ran or were lost and logged).
    /// </summary>
    public static class Zonesync
    {
        /// <summary>The host decision channel's domain for zone events.</summary>
        public const string Domain = Decisions.ZoneDomain;
        /// <summary>The record stream's type for the host's inside sets (key: zone id, payload: unit ids, sorted, comma separated).</summary>
        public const string RecordType = "zone";
        public const string In = "in", Out = "out";
        /// <summary>A joined copy waits this long for a zone or unit it does not have yet, then drops the event.</summary>
        public const double MaxWaitSeconds = 5.0;
        /// <summary>A difference between this copy's inside set and the host's record must last this long to count.</summary>
        public const double DriftSeconds = 3.0;
        /// <summary>The host puts its inside sets in the record stream this often.</summary>
        public const double RecordEverySeconds = 1.0;
        /// <summary>Events waiting on a joined copy at most; older ones are dropped first.</summary>
        public const int MaxPending = 256;

        public struct Event
        {
            public string ZoneId, UnitId;
            public bool Enter;
            /// <summary>
            /// Whether the zone blueprint's TriggerConditions held on the host for this enter or exit (1), did not (-1), or
            /// is not known (0, the default: an older host, or a zone without a blueprint). Review 2026-12-08, finding 4: the game's
            /// OnUnitEnter/OnUnitExit check the conditions on each copy, so without this a joined copy whose flags or units
            /// were a moment behind ran the enter or exit actions where the host did not, or skipped them where it ran them.
            /// </summary>
            public int Held;
        }

        /// <summary>The value's suffix for <see cref="Event.Held"/>: "in:1", "out:0"; none when not known.</summary>
        public const char HeldMark = ':';

        static bool Plain(string s) { return !string.IsNullOrEmpty(s) && s.IndexOf('|') < 0 && s.IndexOf(',') < 0; }

        /// <summary>The channel's subject: zone id and the unit's host id. Null when either cannot travel.</summary>
        public static string Subject(Event e)
        {
            if (!Plain(e.ZoneId) || !Plain(e.UnitId)) return null;
            string s = e.ZoneId + "|" + e.UnitId;
            return s.Length <= Decisions.MaxSubject ? s : null;
        }

        public static string Value(Event e)
        {
            string v = e.Enter ? In : Out;
            return e.Held > 0 ? v + HeldMark + "1" : e.Held < 0 ? v + HeldMark + "0" : v;
        }

        public static bool FromDecision(string subject, string value, out Event e)
        {
            e = default(Event);
            if (string.IsNullOrEmpty(subject) || value == null) return false;
            string dir = value; int held = 0;
            int mark = value.IndexOf(HeldMark);
            if (mark >= 0)
            {
                string h = value.Substring(mark + 1);
                if (h == "1") held = 1; else if (h == "0") held = -1; else return false;
                dir = value.Substring(0, mark);
            }
            if (dir != In && dir != Out) return false;
            string[] p = subject.Split('|');
            if (p.Length != 2 || p[0].Length == 0 || p[1].Length == 0) return false;
            e.ZoneId = p[0]; e.UnitId = p[1]; e.Enter = dir == In; e.Held = held;
            return true;
        }

        /// <summary>
        /// The zone's own enter or exit actions on this copy (the prefix on ScriptZone.OnUnitEnter/OnUnitExit): null lets
        /// the game check the conditions itself; true runs the actions without checking; false runs none. The host uses
        /// the verdict it worked out (and sent) for this very call; a joined copy running the host's event uses the
        /// host's; anything else (switch off, an older host, a call nobody decided) is left to the game.
        /// </summary>
        public static bool? ActionsVerdict(bool switchOn, bool decidedForThisCall, int held)
        {
            if (!switchOn || !decidedForThisCall || held == 0) return null;
            return held > 0;
        }

        public static string Describe(Event e) { return (e.Enter ? "enters" : "leaves") + " zone " + e.ZoneId + ": unit " + e.UnitId; }

        /// <summary>
        /// Whether this copy's own AddUnit/RemoveUnit is skipped: on a joined copy with the switch on whose host decides
        /// outcomes, unless it is the host's event being run here.
        /// </summary>
        public static bool SkipLocal(bool joined, bool switchOn, bool hostDecides, bool applyingHost)
        {
            return joined && switchOn && hostDecides && !applyingHost;
        }

        /// <summary>What a joined copy does with one host event now.</summary>
        public enum Step { Run, AlreadyThere, Wait, Drop }

        public static Step Decide(Event e, bool zoneFound, bool unitFound, bool insideNow, double waited)
        {
            if (!zoneFound || !unitFound) return waited >= MaxWaitSeconds ? Step.Drop : Step.Wait;
            return e.Enter == insideNow ? Step.AlreadyThere : Step.Run;
        }

        /// <summary>One zone's inside set as a record payload (unit ids sorted, so equal sets are equal strings).</summary>
        public static string Payload(IEnumerable<string> unitIds)
        {
            var l = unitIds.Where(Plain).Distinct(StringComparer.Ordinal).ToList();
            l.Sort(StringComparer.Ordinal);
            return string.Join(",", l.ToArray());
        }

        public static HashSet<string> Units(string payload)
        {
            var s = new HashSet<string>(StringComparer.Ordinal);
            if (!string.IsNullOrEmpty(payload)) foreach (string u in payload.Split(',')) if (u.Length > 0) s.Add(u);
            return s;
        }

        /// <summary>One unit in or out of one zone on one copy and not the other.</summary>
        public struct Diff
        {
            public string ZoneId, UnitId;
            /// <summary>True: inside on the host, not here. False: inside here, not on the host.</summary>
            public bool HostHas;
            public string Key { get { return ZoneId + "|" + UnitId; } }
        }

        /// <summary>
        /// The differences between the host's inside sets (records) and this copy's, for the zones both know. A zone the
        /// host has no record of (another area, the record not here yet) is not compared, nor a zone this copy lacks.
        /// </summary>
        public static List<Diff> Compare(Dictionary<string, string> hostRecords, Dictionary<string, HashSet<string>> here)
        {
            var d = new List<Diff>();
            if (hostRecords == null || here == null) return d;
            foreach (var kv in here)
            {
                string payload;
                if (!hostRecords.TryGetValue(kv.Key, out payload)) continue;
                HashSet<string> host = Units(payload);
                foreach (string u in host) if (!kv.Value.Contains(u)) d.Add(new Diff { ZoneId = kv.Key, UnitId = u, HostHas = true });
                foreach (string u in kv.Value) if (!host.Contains(u)) d.Add(new Diff { ZoneId = kv.Key, UnitId = u, HostHas = false });
            }
            d.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            return d;
        }
    }

    /// <summary>
    /// A joined copy's queue of the host's zone events and its drift watch (game-free; the game part gives it the
    /// lookups). Events for one zone and unit keep their order: a later one waits behind an earlier one that waits.
    /// </summary>
    public sealed class ZoneFollower
    {
        sealed class Item { public Zonesync.Event E; public double Since; }
        readonly List<Item> _pending = new List<Item>();
        readonly Dictionary<string, double> _driftSince = new Dictionary<string, double>(StringComparer.Ordinal);

        public int Received { get; private set; }
        public int Ran { get; private set; }
        public int AlreadyThere { get; private set; }
        public int Dropped { get; private set; }
        public int Failed { get; private set; }
        public int Overflow { get; private set; }
        public int DriftsFixed { get; private set; }
        public int DriftsSeen { get; private set; }
        public string Last { get; private set; }
        public int Pending { get { return _pending.Count; } }

        public ZoneFollower() { Last = "none"; }

        public void Add(Zonesync.Event e, double now)
        {
            Received++;
            if (_pending.Count >= Zonesync.MaxPending) { _pending.RemoveAt(0); Overflow++; Dropped++; }
            _pending.Add(new Item { E = e, Since = now });
        }

        /// <summary>Lookups the game part provides: does this copy have the zone, the unit; is the unit in the zone's set now.</summary>
        public interface IZones
        {
            bool HasZone(string zoneId);
            bool HasUnit(string unitId);
            bool Inside(string zoneId, string unitId);
            /// <summary>Runs the game's own AddUnit (enter) or RemoveUnit (exit); false when it threw.</summary>
            bool Run(Zonesync.Event e);
        }

        /// <summary>Applies what can be applied now, in order. Returns how many events left the queue.</summary>
        public int Tick(IZones zones, double now, Action<string> log)
        {
            int done = 0;
            var blocked = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < _pending.Count; )
            {
                Item it = _pending[i];
                string key = it.E.ZoneId + "|" + it.E.UnitId;
                if (blocked.Contains(key)) { i++; continue; }
                bool zone = zones.HasZone(it.E.ZoneId), unit = zone && zones.HasUnit(it.E.UnitId);
                Zonesync.Step step = Zonesync.Decide(it.E, zone, unit, zone && unit && zones.Inside(it.E.ZoneId, it.E.UnitId), now - it.Since);
                if (step == Zonesync.Step.Wait) { blocked.Add(key); i++; continue; }
                _pending.RemoveAt(i); done++;
                switch (step)
                {
                    case Zonesync.Step.Drop:
                        Dropped++; Last = "dropped (" + (zone ? "no such unit" : "no such zone") + " here): " + Zonesync.Describe(it.E);
                        if (log != null) log("Co-op: zones: the host's unit " + Zonesync.Describe(it.E) + ", but this copy has no such " + (zone ? "unit" : "zone") + " after " + Zonesync.MaxWaitSeconds.ToString("0", CultureInfo.InvariantCulture) + " s; not run here");
                        break;
                    case Zonesync.Step.AlreadyThere:
                        AlreadyThere++; Last = "already so here: " + Zonesync.Describe(it.E);
                        break;
                    default:
                        if (zones.Run(it.E)) { Ran++; Last = "ran: " + Zonesync.Describe(it.E); }
                        else { Failed++; Last = "failed: " + Zonesync.Describe(it.E); }
                        break;
                }
            }
            return done;
        }

        /// <summary>
        /// Drift watch: the differences that have lasted <see cref="Zonesync.DriftSeconds"/> with nothing waiting for that
        /// zone and unit. Each is returned once (then forgotten, so one that comes back counts again).
        /// </summary>
        public List<Zonesync.Diff> Drift(List<Zonesync.Diff> now, double t)
        {
            var lasting = new List<Zonesync.Diff>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var waiting = new HashSet<string>(_pending.Select(p => p.E.ZoneId + "|" + p.E.UnitId), StringComparer.Ordinal);
            foreach (Zonesync.Diff d in now)
            {
                string k = d.Key;
                if (waiting.Contains(k)) continue;
                seen.Add(k);
                double since;
                if (!_driftSince.TryGetValue(k, out since)) { _driftSince[k] = t; continue; }
                if (t - since < Zonesync.DriftSeconds) continue;
                lasting.Add(d);
            }
            foreach (string k in _driftSince.Keys.ToList()) if (!seen.Contains(k)) _driftSince.Remove(k);
            foreach (Zonesync.Diff d in lasting) _driftSince.Remove(d.Key);
            DriftsSeen += lasting.Count;
            return lasting;
        }

        public void NoteFixed(int n) { DriftsFixed += n; }

        /// <summary>A load or leaving the game: what waits is about the old state.</summary>
        public void Clear() { _pending.Clear(); _driftSince.Clear(); }

        public string Report()
        {
            return "received " + Received + ", ran " + Ran + ", already so " + AlreadyThere + ", dropped " + Dropped + ", failed " + Failed
                + ", waiting " + Pending + ", lasting differences " + DriftsSeen + " (fixed " + DriftsFixed + "); last: " + Last;
        }
    }
}
