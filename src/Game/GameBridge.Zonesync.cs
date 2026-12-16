using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using UnityEngine;
#if !COOP_STUBS
using Kingmaker.UnitLogic.Commands;
using Kingmaker.View.MapObjects.SriptZones;
using Kingmaker.Blueprints.Area;
using Kingmaker.Designers.EventConditionActionSystem.ContextData;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: script zones decided by the host (switch "zonehost", both copies; src/Zonesync.cs has the rule).
    // Read in the 2.1.7b IL on 2026-12-07 (Mono.Cecil over Assembly-CSharp.dll; nothing here has run in the game):
    // - Kingmaker.View.MapObjects.SriptZones.ScriptZone : MapObjectView (the namespace is spelled so in the game).
    //   private void AddUnit(UnitEntityData unit): m_Inside.Add(unit); OnUnitEnter(unit) (the blueprint's EnterActions
    //   under TriggerConditions, in a ScriptZoneTriggerData context); OnUnitEntered.Invoke(unit, this);
    //   EventBus.RaiseEvent<IScriptZoneHandler>(h => h.OnUnitEnteredScriptZone(unit, this)); if (m_OnceOnly) IsActive = false.
    //   private void RemoveUnit(UnitEntityData unit): the same with m_Inside.Remove, OnUnitExit/ExitActions,
    //   OnUnitExited, OnUnitExitedScriptZone and the same once-only switch-off.
    // - Their callers: public void CheckUnit(UnitEntityData unit) (IsActive, IsInterestedInUnit: not dead, players only
    //   when m_PlayersOnly; then ContainsPosition(unit.Position) and not untargetable against m_Inside.Contains), called by
    //   ScriptZoneController.Tick for each awake unit with HasMotionThisTick or when the zone's ActiveChanged; and
    //   HandleUnitDestroyed/HandleUnitDeath (RemoveUnit when active, else m_Inside.Remove alone).
    // - m_Inside is a private HashSet<UnitEntityData>, not saved: OnAreaDidLoad fills it from positions without running
    //   anything, OnAreaBeginUnloading clears it. public bool ContainsUnit(unit) = IsActive && m_Inside.Contains(unit)
    //   (UnitInScriptZone and ScriptZoneUnit read the zone through it).
    // Host: a prefix on AddUnit/RemoveUnit sends the event on the decision channel (domain "zone") before the game runs
    // it, and once a second the inside sets go into the record stream (type "zone").
    // Joined copy (switch on, the host deciding outcomes): the same prefixes return false for this copy's own calls; the
    // host's events are drained every frame into a ZoneFollower, which runs the game's own AddUnit/RemoveUnit for them
    // (_zoneApplying lets them through). Once a second the inside sets are compared with the host's records and a lasting
    // difference is fixed in m_Inside only (no actions).
    public partial class GameBridge
    {
        static bool ZoneOn { get { return FeatureSwitches.On(FeatureSwitches.ZoneHost); } }
        static bool _zoneApplying;
        // reflection over the game's private members (owner "zonehost", src/Zonesync.cs); MethodInfo/FieldInfo are not game types
        static MethodInfo _zoneAdd, _zoneRemove;
        static FieldInfo _zoneInside;
        static bool _zoneLooked;
        readonly ZoneFollower _zoneFollower = new ZoneFollower();
        readonly List<string> _zoneReady = new List<string>();
        int _zoneSent, _zoneSkipped, _zoneNotSent, _zoneFixedSilently;
        double _zoneRecordAt = -1000, _zoneDriftAt = -1000;
        string _zoneArea;
        object _zonePicked;   // ScriptZone (bot "zone-pick"); object-typed, not a core game type
        Vector3 _zoneWalkFrom;
        bool _zoneWalked;
        // Review 2026-12-08, finding 4: the conditions verdict for the AddUnit/RemoveUnit call now running (host: the one it
        // worked out and sent; joined copy: the host's). Object-typed: ScriptZone is not a core game type.
        static object _zoneVerdictZone, _zoneVerdictUnit;
        static bool _zoneVerdictEnter;
        static int _zoneVerdictHeld;
        int _zoneActionsRun, _zoneActionsHeldBack;

#if !COOP_STUBS
        static void ZoneLook()
        {
            if (_zoneLooked) return;
            _zoneLooked = true;
            const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            _zoneAdd = typeof(ScriptZone).GetMethod("AddUnit", f, null, new[] { typeof(UnitEntityData) }, null);
            _zoneRemove = typeof(ScriptZone).GetMethod("RemoveUnit", f, null, new[] { typeof(UnitEntityData) }, null);
            _zoneInside = typeof(ScriptZone).GetField("m_Inside", f);
        }

        static HashSet<UnitEntityData> ZoneInsideSet(ScriptZone zone)
        {
            ZoneLook();
            return _zoneInside != null && zone != null ? _zoneInside.GetValue(zone) as HashSet<UnitEntityData> : null;
        }

        static string ZoneId(ScriptZone zone) { return zone != null && zone.Data != null ? zone.Data.UniqueId : null; }

        static string ZoneName(ScriptZone zone)
        {
            if (zone == null) return "?";
            return zone.name + (zone.Blueprint != null ? " (" + zone.Blueprint.name + ")" : "");
        }

        /// <summary>Every script zone of the loaded area that is in the game, by id.</summary>
        static Dictionary<string, ScriptZone> ZonesHere()
        {
            var d = new Dictionary<string, ScriptZone>(StringComparer.Ordinal);
            foreach (MapObjectEntityData m in Game.Instance.State.MapObjects)
            {
                if (m == null || !m.IsInGame) continue;
                ScriptZone z = m.View as ScriptZone;
                if (z == null || string.IsNullOrEmpty(m.UniqueId)) continue;
                d[m.UniqueId] = z;
            }
            return d;
        }

        /// <summary>
        /// Hook, prefix on ScriptZone.AddUnit (enter = true) and RemoveUnit (enter = false). Host: the event goes to the
        /// others. Joined copy, switch on, host deciding: this copy's own call is skipped (false), the host's runs.
        /// </summary>
        public static bool ZoneBefore(ScriptZone zone, UnitEntityData unit, bool enter)
        {
            GameBridge bridge = Main.Bridge;
            Session session = bridge != null ? bridge.Session : null;
            if (session == null || zone == null || unit == null) return true;
            if (session.Mode == SessionMode.Host) { if (ZoneOn && session.Players.Count > 1) bridge.ZoneSend(zone, unit, enter); return true; }
            if (!Zonesync.SkipLocal(session.Mode == SessionMode.Client, ZoneOn, Main.HostDecidesOutcomes, _zoneApplying)) return true;
            bridge._zoneSkipped++;
            return false;
        }

        void ZoneSend(ScriptZone zone, UnitEntityData unit, bool enter)
        {
            try
            {
                var e = new Zonesync.Event { ZoneId = ZoneId(zone), UnitId = HostId(unit), Enter = enter, Held = ZoneConditionsHold(zone, unit, enter) };
                ZoneVerdictSet(zone, unit, enter, e.Held);   // the host's own OnUnitEnter/Exit uses this very verdict (no second check)
                string subject = Zonesync.Subject(e);
                if (subject == null) { _zoneNotSent++; Once("zone-noid|" + (e.ZoneId ?? "?"), "Co-op: zones: " + ZoneName(zone) + " has no id that can be sent; its enters and exits happen on the host only"); return; }
                Session.DecideHost.Decide(Zonesync.Domain, subject, Zonesync.Value(e), UnityEngine.Time.realtimeSinceStartup);
                _zoneSent++;
                Stalls.Mark("zone " + (enter ? "add " : "remove ") + e.ZoneId + " sent");   // thread "telemetry"
                Once("zone-sent|" + e.ZoneId, "Co-op: zones: " + unit.CharacterName + " " + (enter ? "entered " : "left ") + ZoneName(zone) + " on the host; sent to the others (first time for this zone)");
            }
            catch (Exception ex) { Once("zone-send", "Co-op: zones: an enter or exit was not sent: " + ex.Message); }
        }

        /// <summary>Host and joined copy, every frame: the host's records; the joined copy's queue and drift check.</summary>
        void ZoneTick()
        {
            Session session = Session;
            if (session == null || !InGame || !ZoneOn) return;
            string area = AreaId;
            if (area != _zoneArea) { _zoneArea = area; _zoneFollower.Clear(); _zonePicked = null; }
            double now = UnityEngine.Time.realtimeSinceStartup;
            if (session.Mode == SessionMode.Host)
            {
                if (now - _zoneRecordAt < Zonesync.RecordEverySeconds) return;
                _zoneRecordAt = now;
                var rows = new List<KeyValuePair<string, string>>();
                foreach (var kv in ZonesHere())
                {
                    HashSet<UnitEntityData> inside = ZoneInsideSet(kv.Value);
                    if (inside == null) continue;
                    rows.Add(new KeyValuePair<string, string>(kv.Key, Zonesync.Payload(inside.Where(u => u != null).Select(u => u.UniqueId))));
                }
                session.PutRecords(Zonesync.RecordType, rows);
                return;
            }
            if (session.Mode != SessionMode.Client || !Main.HostDecidesOutcomes) return;
            // n-edge E4: the host's zone events are for the host's area. While this copy is still in another one (the
            // follow path, a slow load), leave them in the store; they are taken in order once it is there, or dropped
            // as stale if it gets there by loading the host's save (which already holds what they did).
            if (session.AreaMismatch) return;
            List<string> ready = session.DecideStore.ReadySubjects(Zonesync.Domain, _zoneReady);
            if (ready.Count > 0)
            {
                ready = new List<string>(ready);
                foreach (string subject in ready)
                {
                    DecisionAnswer a = session.DecideStore.Ask(Zonesync.Domain, subject, false, 0, now);
                    if (a.Verdict != DecisionVerdict.Use)
                    {
                        // The host sent no value (an older host's full frame, or this copy is unsynced): the drift check
                        // repairs the set, but the zone's actions do not run here; say so once per zone.
                        if (a.Verdict == DecisionVerdict.RollOwn) Once("zone-lost|" + subject.Split('|')[0], "Co-op: zones: an enter or exit of zone " + subject.Split('|')[0] + " came from the host without its value (" + (a.Why ?? "skipped") + "); its actions do not run here, only the inside set is repaired");
                        continue;
                    }
                    Zonesync.Event e;
                    if (Zonesync.FromDecision(subject, a.Value, out e)) _zoneFollower.Add(e, now);
                    else Once("zone-bad", "Co-op: zones: an event from the host could not be read; ignored");
                }
            }
            if (_zoneFollower.Pending > 0) _zoneFollower.Tick(new ZoneLookups(this), now, Log);
            if (now - _zoneDriftAt >= 1.0) { _zoneDriftAt = now; ZoneDrift(now); }
        }

        /// <summary>The follower's view of this copy's game (a class of its own: no game type in GameBridge's fields).</summary>
        sealed class ZoneLookups : ZoneFollower.IZones
        {
            readonly GameBridge _b;
            readonly Dictionary<string, ScriptZone> _zones;
            readonly Dictionary<string, UnitEntityData> _units = new Dictionary<string, UnitEntityData>(StringComparer.Ordinal);
            public ZoneLookups(GameBridge b) { _b = b; _zones = ZonesHere(); }
            UnitEntityData U(string id)
            {
                UnitEntityData u;
                if (!_units.TryGetValue(id, out u)) { u = _b.FindUnit(id); _units[id] = u; }
                return u;
            }
            public bool HasZone(string zoneId) { return _zones.ContainsKey(zoneId); }
            public bool HasUnit(string unitId) { return U(unitId) != null; }
            public bool Inside(string zoneId, string unitId)
            {
                HashSet<UnitEntityData> s = ZoneInsideSet(_zones[zoneId]);
                UnitEntityData u = U(unitId);
                return s != null && u != null && s.Contains(u);
            }
            public bool Run(Zonesync.Event e)
            {
                ZoneLook();
                MethodInfo m = e.Enter ? _zoneAdd : _zoneRemove;
                if (m == null) { _b.Once("zone-nomethod", "Co-op: zones: ScriptZone.AddUnit/RemoveUnit not found in this game version; the host's zones cannot run here"); return false; }
                _zoneApplying = true;
                ZoneVerdictSet(_zones[e.ZoneId], U(e.UnitId), e.Enter, e.Held);   // the host's conditions verdict, not this copy's
                try { m.Invoke(_zones[e.ZoneId], new object[] { U(e.UnitId) }); return true; }
                catch (Exception ex)
                {
                    Exception inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                    _b.Once("zone-run|" + e.ZoneId, "Co-op: zones: running the host's " + Zonesync.Describe(e) + " here failed: " + inner.Message);
                    return false;
                }
                finally { _zoneApplying = false; ZoneVerdictSet(null, null, false, 0); }
            }
        }

        static void ZoneVerdictSet(object zone, object unit, bool enter, int held)
        {
            _zoneVerdictZone = held != 0 ? zone : null; _zoneVerdictUnit = held != 0 ? unit : null; _zoneVerdictEnter = enter; _zoneVerdictHeld = held;
        }

        /// <summary>Host: whether the zone blueprint's TriggerConditions hold for this unit now, in the context the game's
        /// OnUnitEnter/OnUnitExit check them in: 1 yes, -1 no, 0 no blueprint (the game runs nothing then).
        /// This runs in the AddUnit/RemoveUnit prefix, before the game changes m_Inside; the game checks after it (IL
        /// above). So the unit is put in (enter) or taken out (exit) of m_Inside for the check and put back after, or a
        /// condition that reads the zone's units (ContainsUnit: "the party is in this zone") gets the wrong answer and
        /// the host holds back its own actions (second review pass, 2026-12-08).</summary>
        static int ZoneConditionsHold(ScriptZone zone, UnitEntityData unit, bool enter)
        {
            BlueprintScriptZone bp = zone != null ? zone.Blueprint : null;
            if (bp == null || unit == null) return 0;
            if (bp.TriggerConditions == null) return 1;
            HashSet<UnitEntityData> inside = ZoneInsideSet(zone);
            bool changed = false;
            try
            {
                if (inside != null) changed = enter ? inside.Add(unit) : inside.Remove(unit);
                using (new ScriptZoneTriggerData(unit))
                    return bp.TriggerConditions.Check(null) ? 1 : -1;
            }
            catch (Exception) { return 0; }   // the game's own check runs (and throws) as before
            finally
            {
                if (changed) { if (enter) inside.Remove(unit); else inside.Add(unit); }
            }
        }

        /// <summary>
        /// Hook, prefix on ScriptZone.OnUnitEnter (enter) / OnUnitExit: with a verdict decided for this very call (the
        /// host's own, or the host's on a joined copy running its event), the zone's actions run or not by it, in the
        /// game's own context, and the game's second check is skipped (false). Otherwise the game checks as before.
        /// </summary>
        public static bool ZoneActionsBefore(ScriptZone zone, UnitEntityData unit, bool enter)
        {
            bool decided = zone != null && unit != null && ReferenceEquals(_zoneVerdictZone, zone) && ReferenceEquals(_zoneVerdictUnit, unit) && _zoneVerdictEnter == enter;
            int held = _zoneVerdictHeld;
            if (decided) ZoneVerdictSet(null, null, false, 0);   // one call only
            bool? run = Zonesync.ActionsVerdict(ZoneOn, decided, held);
            if (run == null) return true;
            GameBridge bridge = Main.Bridge;
            BlueprintScriptZone bp = zone.Blueprint;
            if (bp == null) return true;
            if (!run.Value) { if (bridge != null) bridge._zoneActionsHeldBack++; return false; }
            try
            {
                var list = enter ? bp.EnterActions : bp.ExitActions;
                if (list != null) Stalls.Mark("zone " + (enter ? "enter" : "exit") + " actions begin: " + bp.name + " / " + unit.CharacterName);   // thread "telemetry": a stall line names an unfinished one
                using (new ScriptZoneTriggerData(unit))
                {
                    if (list != null) list.Run();
                }
                if (list != null) Stalls.Mark("zone actions end: " + bp.name);
                if (bridge != null) bridge._zoneActionsRun++;
            }
            catch (Exception ex) { if (bridge != null) bridge.Once("zone-actions|" + ZoneId(zone), "Co-op: zones: the " + (enter ? "enter" : "exit") + " actions of " + ZoneName(zone) + " failed: " + ex.Message); }
            return false;
        }

        void ZoneDrift(double now)
        {
            Dictionary<string, string> host = Session.RecordsOf(Zonesync.RecordType);
            if (host == null || host.Count == 0) return;
            Dictionary<string, ScriptZone> zones = ZonesHere();
            var here = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            foreach (var kv in zones)
            {
                HashSet<UnitEntityData> s = ZoneInsideSet(kv.Value);
                if (s != null) here[kv.Key] = new HashSet<string>(s.Where(u => u != null).Select(u => HostId(u)), StringComparer.Ordinal);
            }
            List<Zonesync.Diff> lasting = _zoneFollower.Drift(Zonesync.Compare(host, here), now);
            int fixedNow = 0;
            foreach (Zonesync.Diff d in lasting)
            {
                HashSet<UnitEntityData> s = ZoneInsideSet(zones[d.ZoneId]);
                // Review 2026-12-08: a member the host does not have is taken from the set itself. FindUnit only sees
                // State.Units, so a unit destroyed here (HandleUnitDestroyed's RemoveUnit is skipped on a joined copy) or
                // one only this copy made stayed in m_Inside for good.
                UnitEntityData u = d.HostHas ? FindUnit(d.UnitId) : ZoneMember(s, d.UnitId);
                if (s == null || u == null) continue;
                if (d.HostHas) s.Add(u); else s.Remove(u);
                fixedNow++;
                Once("zone-drift|" + d.Key, "Co-op: zones: " + u.CharacterName + " was " + (d.HostHas ? "inside " : "outside ") + ZoneName(zones[d.ZoneId]) + " on the host but not here for "
                    + Zonesync.DriftSeconds.ToString("0", CultureInfo.InvariantCulture) + " s; set to match (no actions run)");
            }
            _zoneFollower.NoteFixed(fixedNow);
            _zoneFixedSilently += fixedNow;
        }

        /// <summary>The member of a zone's inside set with this host id, or null (a loop: no lambda over a game type here).</summary>
        UnitEntityData ZoneMember(HashSet<UnitEntityData> s, string hostId)
        {
            if (s == null) return null;
            foreach (UnitEntityData x in s) if (x != null && HostId(x) == hostId) return x;
            return null;
        }

        /// <summary>
        /// Test bot: "zone-state [on]" (counters; "on": skip when the switch is off), "zone-list" (zones of this area), "zone-pick" (a quiet zone: active, not once
        /// only, without enter or exit actions of its own, nearest the main character, ties by id), "zone-walk &lt;unit&gt;
        /// [back]" (into the picked zone, or back to where it started), "zone-inside &lt;unit&gt; yes|no" (fails unless the
        /// unit is / is not in the picked zone's set here).
        /// </summary>
        string ZoneBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || !w[0].StartsWith("zone-", StringComparison.Ordinal)) return null;
            var inv = CultureInfo.InvariantCulture;
            switch (w[0])
            {
                case "zone-state":
                    if (w.Length > 1 && w[1] == "on" && !ZoneOn) return "skip: switch 'zonehost' is off on this copy";
                    return "ok: switch " + (ZoneOn ? "on" : "off") + ", sent " + _zoneSent + ", not sent " + _zoneNotSent + ", own skipped " + _zoneSkipped + ", fixed silently " + _zoneFixedSilently + ", actions by the decided verdict run " + _zoneActionsRun + " / held back " + _zoneActionsHeldBack + "; " + _zoneFollower.Report();
                case "zone-list":
                {
                    if (!InGame) return "skip: not in a game";
                    var lines = new List<string>();   // loops, not lambdas over ScriptZone (tools/coretypes: no delegate cache field of a feature-only type)
                    foreach (ScriptZone z in ZonesHere().Values)
                    {
                        HashSet<UnitEntityData> s = ZoneInsideSet(z);
                        lines.Add(ZoneId(z) + " " + ZoneName(z) + (z.IsActive ? "" : " inactive") + (z.OnceOnly ? " once" : "") + " inside " + (s != null ? s.Count : -1));
                    }
                    lines.Sort(StringComparer.Ordinal);
                    return "ok: " + lines.Count + " zones: " + string.Join("; ", lines.Take(30).ToArray());
                }
                case "zone-pick":
                {
                    if (!InGame) return "skip: not in a game";
                    UnitEntityData main = Game.Instance.Player.MainCharacter.Value;
                    if (main == null) return "fail: no main character";
                    ScriptZone best = null; float bestD = 60f; Vector3 bestP = Vector3.zero;
                    int holdingParty = 0;   // src/Zonewalk.cs: a zone the party stands in is passed over (PC job 2026-12-16 zone-edge)
                    int crossing = 0;       // ... and one whose way from the main character crosses a story zone (PC job 2026-12-16-r16-rerun)
                    Dictionary<string, ScriptZone> all = ZonesHere();
                    var ids = new List<string>(all.Keys);
                    ids.Sort(StringComparer.Ordinal);
                    foreach (string id in ids)
                    {
                        ScriptZone z = all[id];
                        if (!z.IsActive || z.OnceOnly) continue;
                        if (z.Blueprint != null && ((z.Blueprint.EnterActions != null && z.Blueprint.EnterActions.HasActions) || (z.Blueprint.ExitActions != null && z.Blueprint.ExitActions.HasActions))) continue;
                        int inside = 0;
                        foreach (UnitEntityData m in Game.Instance.Player.Party) if (m != null && z.ContainsPosition(m.Position)) inside++;
                        if (Zonewalk.PickWhy(inside) != null) { holdingParty++; continue; }
                        Vector3 p;
                        if (!ZoneInsidePoint(z, out p)) continue;
                        if (StoryZoneOnWay(main.Position, p, z, all) != null) { crossing++; continue; }   // src/Zonewalk.cs IsStory (PC job r16-rerun)
                        float d = Vector3.Distance(p, main.Position);
                        if (d < bestD - 0.5f) { best = z; bestD = d; bestP = p; }
                    }
                    if (best == null) return "skip: no quiet script zone within 60 m" + (holdingParty > 0 ? " that no party member stands in (" + holdingParty + " passed over: " + Zonewalk.PickWhy(1) + ")" : "") + Zonewalk.CrossedNote(crossing);
                    _zonePicked = best;
                    return "ok: picked " + ZoneId(best) + " " + ZoneName(best) + ", " + bestD.ToString("0.0", inv) + " m away";
                }
                case "zone-walk":
                case "zone-inside":
                {
                    ScriptZone z = _zonePicked as ScriptZone;
                    if (z == null) return "fail: no zone picked (zone-pick first)";
                    if (w.Length < 2) return "fail: '" + w[0] + "' needs a party member";
                    UnitEntityData unit = BotUnit(w[1]);
                    if (unit == null) return "fail: no party member '" + w[1] + "'";
                    if (w[0] == "zone-inside")
                    {
                        bool want = w.Length < 3 || w[2] != "no";
                        HashSet<UnitEntityData> s = ZoneInsideSet(z);
                        bool has = s != null && s.Contains(unit);
                        string where = unit.CharacterName + " is " + (has ? "in" : "not in") + " " + ZoneId(z) + " here (stands " + (z.ContainsPosition(unit.Position) ? "inside" : "outside") + " it)";
                        // PC job 2026-12-16-hollow-rerun zone-edge: "still inside" after the walk back; say how far the member is from
                        // where the walk began and whether that point is inside, so a rerun tells a walk that never ran from a zone around it
                        if (_zoneWalked) where += Zonewalk.FromLine(Vector3.Distance(unit.Position, _zoneWalkFrom), z.ContainsPosition(_zoneWalkFrom));
                        if (_zoneWalked && has != want) where += Zonewalk.StateNote(Game.Instance.IsPaused, unit.Commands.Move != null ? "UnitMoveTo" : unit.Commands.Standard != null ? unit.Commands.Standard.GetType().Name : null);   // PC job r15-rerun zone-edge; UnitCommands.Move/.Standard as GameBridge.Motion.cs, Castwait.cs
                        return (has == want ? "ok: " : "fail: ") + where;
                    }
                    if (w.Length > 2 && w[2] == "back")
                    {
                        if (!_zoneWalked) return "fail: no walk to go back from";
                        string back = Zonewalk.BackWhy(unit.CharacterName, z.ContainsPosition(_zoneWalkFrom), ZoneId(z));
                        if (back != null) return back;
                        ScriptZone storyBack = StoryZoneOnWay(unit.Position, _zoneWalkFrom, z, ZonesHere());
                        if (storyBack != null) return Zonewalk.CrossWhy(unit.CharacterName, "where the walk began", ZoneName(storyBack), ZoneId(storyBack));
                        unit.Commands.Run(new UnitMoveTo(_zoneWalkFrom, 0.3f));
                        return "ok: " + unit.CharacterName + " walks back out of " + ZoneId(z);
                    }
                    Vector3 p;
                    if (!ZoneInsidePoint(z, out p)) return "fail: no point inside " + ZoneId(z);
                    string already = Zonewalk.WalkWhy(unit.CharacterName, z.ContainsPosition(unit.Position), ZoneId(z));
                    if (already != null) return already;
                    ScriptZone story = StoryZoneOnWay(unit.Position, p, z, ZonesHere());
                    if (story != null) return Zonewalk.CrossWhy(unit.CharacterName, ZoneId(z), ZoneName(story), ZoneId(story));
                    _zoneWalkFrom = unit.Position; _zoneWalked = true;
                    unit.Commands.Run(new UnitMoveTo(p, 0.3f));
                    return "ok: " + unit.CharacterName + " walks into " + ZoneId(z) + " " + ZoneName(z) + ", " + Vector3.Distance(p, unit.Position).ToString("0.0", inv) + " m";
                }
                default:
                    return null;
            }
        }

        /// <summary>
        /// The first active story zone (src/Zonewalk.cs IsStory: once only or with a blueprint) other than <paramref name="target"/>
        /// that a straight walk from <paramref name="a"/> to <paramref name="b"/> would enter, sampled every half metre; a zone that
        /// already holds <paramref name="a"/> is not entered by the walk and is not counted. Null when there is none. A walk takes
        /// the path finder's way, not always the straight one, so this is a cheap guard, not a proof (PC job 2026-12-16-r16-rerun).
        /// </summary>
        static ScriptZone StoryZoneOnWay(Vector3 a, Vector3 b, ScriptZone target, Dictionary<string, ScriptZone> all)
        {
            List<double[]> pts = Zonewalk.PathPoints(a.x, a.y, a.z, b.x, b.y, b.z, 0.5);
            foreach (ScriptZone z in all.Values)
            {
                if (z == null || z == target || !Zonewalk.IsStory(z.IsActive, z.OnceOnly, z.Blueprint != null)) continue;
                if (z.ContainsPosition(a)) continue;
                foreach (double[] q in pts)
                    if (z.ContainsPosition(new Vector3((float)q[0], (float)q[1], (float)q[2]))) return z;
            }
            return null;
        }

        /// <summary>A point inside the zone: its own position, or one of a few around it.</summary>
        static bool ZoneInsidePoint(ScriptZone z, out Vector3 p)
        {
            Vector3 c = z.transform.position;
            float[] r = { 0f, 1f, 2f, 4f };
            foreach (float d in r)
                for (int k = 0; k < (d == 0f ? 1 : 8); k++)
                {
                    float a = k * Mathf.PI / 4f;
                    p = c + new Vector3(Mathf.Cos(a) * d, 0f, Mathf.Sin(a) * d);
                    if (z.ContainsPosition(p)) return true;
                }
            p = c;
            return false;
        }
#else
        void ZoneTick() { }
        string ZoneBotAction(string[] w, Session session) { return null; }
#endif
    }
}
