using System;
using System.Collections.Generic;
#if !COOP_STUBS
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using KingmakerCoop.Net;
using UnityEngine;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "scriptunits" part (issue #389), the camp path of #211 made general. The rules (pair,
    // make, hide, how long anything is kept) are game-free in ScriptMatch (src/Campwire.cs).
    //
    // Units made by level scripts get a new random id on each copy: EntityCreationController.SpawnUnit writes
    // Guid.NewGuid() into the unit. Only ContextActionSpawnMonster summons were made with the host's id (OnHostSummon);
    // the rest were matched only in a fight, by blueprint within 20 m (PairSummons), so a reinforcement wave that
    // only the host's script spawned (a health trigger, #386; a host-only object list, #388; another random branch,
    // #387) was never on player 2's copy.
    //
    // Hooked (2.1.7b, every one a public override of GameAction.RunAction(), read from the IL; nothing here has run
    // in the game):
    //   Spawn.RunAction                       -> UnitSpawner.Spawn -> UnitSpawner.SpawnUnit -> EntityCreationController.SpawnUnit;
    //                                            then ActionsOnSpawn
    //   Summon.RunAction                      -> SummonPoolsManager.Summon or EntityCreationController.SpawnUnit; then OnSummmon
    //   SummonUnitCopy.RunAction              -> SummonUnitCopy.CreateCopy; then OnSummon
    //   RecruitInactive.RunAction             -> EntityCreationController.SpawnUnit into Player.CrossSceneState at
    //                                            Vector3.zero when the companion is not an ex-companion; then OnRecruit
    //   ContextActionSpawnUnlinkedMonster.RunAction -> EntityCreationController.SpawnUnit at a free place near the target
    // Not hooked: ShowExCompanion.RunAction makes no unit (it sets IsInGame and Position on an ex-companion that is
    // already in the save, so its id is the same on every copy).
    //
    // Both sides (switch "scriptunits", opt-in): a prefix notes which units exist (CampunitsAll: State.Units and the
    // creation queue), the postfix of the same action takes the new ones. Nested script actions are left to the
    // outermost (one per frame; a prefix in a later frame starts afresh, should a postfix have been skipped by an
    // exception). Units this copy makes for the host (SpawningForHost) are never counted.
    // Host with players joined: "script.units" (Campwire's format, plus "via" and "make"; RecruitInactive's
    // companion is pair-only: it goes to the roster, not into the area, so it is never made from the list).
    // Joined copy: this copy's own script units go to ScriptMatch too. The script still runs here (its spawner keeps
    // its unit, ActionsOnSpawn run), and ScriptMatch pairs the two in the alias tables (as PairSummons does), makes
    // the host's unit with MakeHostUnit (the camp attackers' path) when this copy made none in GraceSeconds, and
    // hides (IsInGame = false) a twin this copy's own script makes later next to a unit made for the host.
    //
    // Bot: "script-units" (the counts).
    public partial class GameBridge
    {
#if !COOP_STUBS
        readonly ScriptMatch _scriptMatch = new ScriptMatch();
        object _scriptOwner;
        int _scriptFrame = -1;
        HashSet<string> _scriptBefore;
        int _scriptAnnounced;

        bool ScriptunitsActive()
        {
            if (!FeatureSwitches.On(FeatureSwitches.ScriptUnits) || Session == null || SpawningForHost || !InGame) return false;
            if (Session.Mode == SessionMode.Host) return Session.PlayerCount >= 2;
            return Session.HostDecidesOutcomes;
        }

        /// <summary>Hook, prefix on the script actions above: note the units that exist. Never blocks.</summary>
        public void ScriptunitsBefore(object action)
        {
            if (action == null) return;
            if (_scriptOwner != null && _scriptFrame == Time.frameCount) return;   // nested: the outer action takes them
            _scriptOwner = null; _scriptBefore = null;
            if (!ScriptunitsActive()) return;
            var ids = new HashSet<string>();
            foreach (UnitEntityData u in CampunitsAll()) ids.Add(u.UniqueId);
            _scriptOwner = action; _scriptFrame = Time.frameCount; _scriptBefore = ids;
        }

        /// <summary>Hook, postfix on the same actions: the host announces the new units, a joined copy keeps its own.</summary>
        public void ScriptunitsAfter(object action)
        {
            if (action == null || !ReferenceEquals(action, _scriptOwner)) return;
            HashSet<string> before = _scriptBefore;
            _scriptOwner = null; _scriptBefore = null;
            if (before == null || Session == null || !InGame) return;
            string via = action.GetType().Name;
            var made = new List<UnitEntityData>();
            foreach (UnitEntityData u in CampunitsAll())
                if (u != null && !before.Contains(u.UniqueId) && !_aliasToHost.ContainsKey(u.UniqueId) && u.Blueprint != null) made.Add(u);
            if (made.Count == 0) return;
            if (Session.Mode == SessionMode.Host) { ScriptunitsAnnounce(made, via); return; }
            if (Session.Mode != SessionMode.Client) return;
            string area = AreaId;
            foreach (UnitEntityData u in made)
            {
                Vector3 p = u.Position;
                _scriptMatch.LocalMade(area, u.UniqueId, u.Blueprint.AssetGuid, p.x, p.y, p.z, Time.realtimeSinceStartup);
            }
            IdsNote("scriptunits-own", "Co-op: this copy's own " + via + " made " + made.Count + " unit(s); they are paired with the host's when its list comes", 10f);
        }

        /// <summary>Host: name the units a script made (in lists of Campwire.MaxUnits).</summary>
        void ScriptunitsAnnounce(List<UnitEntityData> units, string via)
        {
            bool makeable = via != "RecruitInactive";
            for (int start = 0; start < units.Count; start += Campwire.MaxUnits)
            {
                var list = new List<CampUnit>();
                foreach (UnitEntityData u in units.Skip(start).Take(Campwire.MaxUnits))
                {
                    if (string.IsNullOrEmpty(u.UniqueId)) continue;
                    Vector3 p = u.Position;
                    list.Add(new CampUnit(u.UniqueId, u.Blueprint.AssetGuid, p.x, p.y, p.z));
                }
                if (list.Count == 0) continue;
                Dictionary<string, string> v = Campwire.Encode(AreaId, list);
                v["via"] = via;
                v["make"] = makeable ? "1" : "0";
                string pools = PoolsyncValue(list);   // game data scan row 4: the pools each unit joined (switch "poolsync" on the joined copy)
                if (pools.Length > 0) v[Poolsync.Key] = pools;
                Session.SendGame("script.units", v);   // ScriptMatch.Topic
                _scriptAnnounced += list.Count;
            }
            if (makeable) RejoinunitsNoteList(units);   // switch "rejoinunits"
            IdsNote("scriptunits-sent", "Co-op: a script (" + via + ") made " + units.Count + " unit(s) here; the joined players were told their ids", 10f);
        }

        /// <summary>Client: the host's script made these units.</summary>
        void ScriptunitsOnMessage(Dictionary<string, string> v)
        {
            if (Session == null || Session.Mode != SessionMode.Client) return;
            if (!FeatureSwitches.On(FeatureSwitches.ScriptUnits))
            {
                Once("scriptunits-off", "Co-op: the host named units its scripts made; not used here: 'Units from scripts get the host's ids' is switched off on this copy");
                return;
            }
            string area, why; List<CampUnit> units;
            if (!Campwire.TryDecode(v, out area, out units, out why))
            {
                IdsNote("scriptunits-bad", "Co-op: the host's list of units from a script was not usable (" + why + "); left to the usual matching", 30f);
                return;
            }
            string via = Value(v, "via");
            PoolsyncHostSaid(area, units, Value(v, Poolsync.Key));   // game data scan row 4
            _scriptMatch.HostSaid(area, units, via, Value(v, "make") != "0", Time.realtimeSinceStartup);
            ScriptunitsTick();
        }

        /// <summary>Every frame on a joined copy: pair, make or hide what ScriptMatch says.</summary>
        void ScriptunitsTick()
        {
            if (_scriptMatch.Waiting == 0 && _scriptMatch.LocalWaiting == 0) return;
            if (Session == null || Session.Mode != SessionMode.Client) return;
            bool ready = InGame;
            string dropped;
            _scriptMatch.Closest = FeatureSwitches.On(FeatureSwitches.PairClosest);   // game data scan row 4 (src/Pairing.cs)
            List<ScriptStep> steps = _scriptMatch.Step(ready, ready ? AreaId : null,
                id => _aliasToLocal.ContainsKey(id) || Game.Instance.State.Units.Any(x => x.UniqueId == id), Time.realtimeSinceStartup, out dropped,
                FeatureSwitches.On(FeatureSwitches.SpawnPace) ? _spawnpace.MaxPerFrame : int.MaxValue);   // a few per frame, as spawnpace does for bot and camp units
            if (dropped != null) Log("Co-op: " + dropped);
            foreach (ScriptStep s in steps)
            {
                if (s.Kind == ScriptMatch.Pair)
                {
                    UnitEntityData local = Game.Instance.State.Units.FirstOrDefault(x => x.UniqueId == s.LocalId);
                    if (local == null || _aliasToHost.ContainsKey(local.UniqueId)) continue;   // gone, or paired meanwhile (PairSummons)
                    if (AreaId != _aliasArea) { _aliasToLocal.Clear(); _aliasToHost.Clear(); _aliasMadeAt.Clear(); _aliasArea = AreaId; }
                    _aliasToLocal[s.HostId] = local;
                    _aliasToHost[local.UniqueId] = s.HostId;
                    Log("Co-op: the host's " + local.Blueprint.name + " from " + s.Via + " (" + s.HostId + ") is paired with the one this copy's script made (" + local.UniqueId + ")");
                }
                else if (s.Kind == ScriptMatch.Make)
                {
                    if (!ConfirmFirstSummonSeen(s.HostId)) continue;
                    var bp = ResourcesLibrary.TryGetBlueprint<BlueprintUnit>(s.Blueprint);
                    if (bp == null) { _scriptMatch.MakeFailed(); Log("Co-op: the host's unit " + s.HostId + " from " + s.Via + " is of a kind this copy does not have (" + s.Blueprint + "); not made here"); continue; }
                    string why;
                    UnitEntityData unit = MakeHostUnit(s.HostId, bp, new Vector3(s.X, s.Y, s.Z), "asis", out why);
                    if (unit == null) { _scriptMatch.MakeFailed(); Log("Co-op: units from scripts: " + why); continue; }
                    _scriptMatch.MadeForHost(s.HostId, s.Blueprint, s.X, s.Y, s.Z, Time.realtimeSinceStartup);
                    PoolsyncJoin(s.HostId, unit);   // game data scan row 4: the host's summon pools
                    HostgoneHostSaid(unit);   // hour-of-rage-late: if the host's snapshots never list it (destroyed there at once), it leaves here too
                    Log("Co-op: made the host's " + bp.name + " from " + s.Via + " here under the host's id " + s.HostId + " (this copy's script made none); position, side and combat follow from the host");
                }
                else if (s.Kind == ScriptMatch.Hide)
                {
                    UnitEntityData twin = Game.Instance.State.Units.FirstOrDefault(x => x.UniqueId == s.LocalId);
                    if (twin == null || _aliasToHost.ContainsKey(twin.UniqueId)) continue;
                    twin.IsInGame = false;
                    Log("Co-op: this copy's own script made " + twin.Blueprint.name + " (" + twin.UniqueId + ") after the host's (" + s.HostId + ") was made here; the twin is hidden");
                }
            }
        }

        /// <summary>Bot: "script-units" (the counts of this part).</summary>
        string ScriptunitsBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "script-units") return null;
            if (session == null || session.Mode == SessionMode.Offline) return "fail: no session";
            if (!FeatureSwitches.On(FeatureSwitches.ScriptUnits)) return "skip: 'Units from scripts get the host's ids' is switched off";
            return "ok: " + (session.Mode == SessionMode.Host ? "announced " + _scriptAnnounced : _scriptMatch.Stats());
        }
#else
        public void ScriptunitsBefore(object action) { }
        public void ScriptunitsAfter(object action) { }
        void ScriptunitsOnMessage(Dictionary<string, string> v) { }
        void ScriptunitsTick() { }
        string ScriptunitsBotAction(string[] w, Session session) { return null; }
#endif
    }
}
