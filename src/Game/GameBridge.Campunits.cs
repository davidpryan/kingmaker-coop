using System;
using System.Collections.Generic;
#if !COOP_STUBS
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Controllers.GlobalMap;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.GameModes;
using KingmakerCoop.Net;
using UnityEngine;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "campunits" part (issue #211). The wire format and the kept list are game-free in
    // src/Campwire.cs.
    //
    // A camp attack inside an area: RestController.TryRollRandomEncounter() (the night's roll) and
    // StartRandomEncounter(bool enemiesSpotted) (the hunting critical fail) each call
    // RandomEncounterUnitSelector.SpawnCampRandomEncounter(out int cr) (random picks, each made with
    // EntityCreationController.SpawnUnit into LoadedAreaState.MainState), places the units (PlaceUnitsInCamp /
    // PlaceUnitsOutsideOfCamp), and calls StartCombat(units) (which puts the party into each attacker's memory).
    // That ran on the host only; the game refuses to save in combat, so the joined players fought nothing visible
    // until the save after the fight.
    //
    // Host: the hooks on StartRandomEncounter (hunting critical fail) and TryRollRandomEncounter (the night's roll: it
    // spawns, places and starts the fight itself, without StartRandomEncounter [IL 2.1.7b]; missed until 2026-12-10, see
    // src/Catchpath.cs) have a prefix that notes which units exist; the postfix (AfterCampEncounter) announces the units that are new ("camp.units": area, and per unit the host's id,
    // the blueprint guid and the position after placing). No hook on SpawnCampRandomEncounter itself: its "out"
    // parameter is more than tools/hook-inventory reads today.
    // Client (switch "campunits"): makes each announced unit under the host's id with MakeHostUnit (the making code
    // of the bot's spawn, #141), in the same area only; an announcement that arrives in a loading screen is kept
    // (CampPending) and made when this copy is in the game again. No faction change and no StartCombat here:
    // positions, combat state, hit points and buffs follow by the usual copy from the host, and the save after the
    // fight replaces everything.
    //
    // Bot: "camp-ambush [near <member>]" (host: the same three public statics the game calls, then the announcement),
    // "camp-check" (the announced units are on this copy), "camp-stats".
    //
    // Game members used (2.1.7b, read from the member lists and IL; nothing here has run in the game):
    //   RandomEncounterUnitSelector (Kingmaker.Controllers.GlobalMap): public static List<UnitEntityData>
    //   SpawnCampRandomEncounter(out int cr), PlaceUnitsOutsideOfCamp(IList<UnitEntityData> units, Vector3 campPosition),
    //   StartCombat(IList<UnitEntityData> units); Game.State.Units; Game.EntityCreator.CreationQueue (CreateEntry.Entity).
    public partial class GameBridge
    {
#if !COOP_STUBS
        HashSet<string> _campBefore;                      // host: unit ids before the game's camp encounter code ran
        readonly CampPending _campPending = new CampPending();   // client: announced, not made yet
        List<string> _campLastIds = new List<string>();   // both: the ids of the newest announcement
        int _campAnnounced, _campMade, _campKnown, _campFailed, _campRefused;

        /// <summary>Every unit of the area, with those the game has made and not yet added (its creation queue).</summary>
        static List<UnitEntityData> CampunitsAll()
        {
            Game game = Game.Instance;
            var all = new List<UnitEntityData>();
            foreach (UnitEntityData u in game.State.Units) if (u != null) all.Add(u);
            if (game.EntityCreator != null)
                foreach (Kingmaker.Controllers.EntityCreationController.CreateEntry entry in game.EntityCreator.CreationQueue)
                {
                    var u = entry.Entity as UnitEntityData;
                    if (u != null && !all.Contains(u)) all.Add(u);
                }
            return all;
        }

        /// <summary>Hook, prefix on RestController.StartRandomEncounter (the hunting critical fail) and TryRollRandomEncounter (the
        /// night's roll, which spawns its own attackers) (host with players joined): note the units that exist. Not InGame: the
        /// rest's sleep phase runs between the camp's loading processes, and a missed list means a missed attack.</summary>
        public void BeforeCampEncounter()
        {
            _campBefore = null;
            Game game = Game.Instance;
            if (!Mirroring || Session.Mode != SessionMode.Host || Session.PlayerCount < 2 || game == null || game.Player == null || game.CurrentlyLoadedArea == null) return;
            var ids = new HashSet<string>();
            foreach (UnitEntityData u in CampunitsAll()) ids.Add(u.UniqueId);
            _campBefore = ids;
        }

        /// <summary>From AfterCampEncounter (host, the encounter started): announce the units the game made for it.</summary>
        void CampunitsAfterEncounter()
        {
            HashSet<string> before = _campBefore;
            _campBefore = null;
            if (before == null) return;
            var made = new List<UnitEntityData>();
            foreach (UnitEntityData u in CampunitsAll()) if (!before.Contains(u.UniqueId)) made.Add(u);
            if (made.Count == 0) { Log("Co-op: the camp encounter made no new unit in this area (a world-map camp changes area instead); nothing to announce"); return; }
            CampunitsAnnounce(made);
        }

        /// <summary>Host: tell the joined players which units to make (ids, blueprints, positions as placed).</summary>
        int CampunitsAnnounce(IList<UnitEntityData> units)
        {
            var list = new List<CampUnit>();
            foreach (UnitEntityData u in units)
            {
                if (u == null || string.IsNullOrEmpty(u.UniqueId) || u.Blueprint == null || list.Count >= Campwire.MaxUnits) continue;
                Vector3 p = u.Position;
                list.Add(new CampUnit(u.UniqueId, u.Blueprint.AssetGuid, p.x, p.y, p.z));
            }
            if (list.Count == 0) return 0;
            _campLastIds = list.Select(u => u.Id).ToList();
            _campAnnounced += list.Count;
            var msg = Campwire.Encode(AreaId, list);
            FightclockStamp(msg);   // the host's time: the rest before the attack moved it (src/Fightclock.cs)
            Session.SendGame("camp.units", msg);
            RejoinunitsNoteList(units);   // switch "rejoinunits": sent again (as script units) to a player who comes back here
            Log("Co-op: the camp is attacked by " + list.Count + " unit(s); the joined players were told to make them under the same ids");
            return list.Count;
        }

        /// <summary>Client: the host's camp is attacked by these units. Kept, then made as soon as this copy can.</summary>
        void CampunitsOnMessage(Dictionary<string, string> v)
        {
            if (Session == null || Session.Mode != SessionMode.Client) return;
            if (!FeatureSwitches.On(FeatureSwitches.CampUnits))   // switches: off = as before, the save after the fight brings them
            {
                Once("campunits-off", "Co-op: the host's camp attackers are not made here: 'Camp attackers from the host' is switched off; the save after the fight brings them");
                return;
            }
            string area, why; List<CampUnit> units;
            if (!Campwire.TryDecode(v, out area, out units, out why))
            {
                _campRefused++;
                IdsNote("campunits-bad", "Co-op: the host's list of camp attackers was not usable (" + why + "); none made here, the save after the fight brings them", 30f);
                return;
            }
            _campLastIds = units.Select(u => u.Id).ToList();
            _campAnnounced += units.Count;
            _campPending.Hold(area, units, Time.realtimeSinceStartup);
            FightclockHold(v, area);   // src/Fightclock.cs: the clock is set to the host's before the attackers are made
            FeedbackShow("Co-op: the camp is attacked");
            FightclockTick();
            CampunitsTick();
        }

        /// <summary>Every frame: make the kept units once this copy is in the game in the camp's area.</summary>
        void CampunitsTick()
        {
            if (_campPending.Count == 0) return;
            if (Session == null || Session.Mode != SessionMode.Client) { string gone; _campPending.Take(true, null, Time.realtimeSinceStartup, out gone); return; }
            bool ready = InGame;
            string dropped;
            List<CampUnit> units = _campPending.Take(ready, ready ? AreaId : null, Time.realtimeSinceStartup, out dropped);
            if (dropped != null) Log("Co-op: " + dropped);
            int made = 0, paced = 0;
            foreach (CampUnit u in units)
            {
                if (SpawnpaceAdd(u.Id, new PaceItem { IsCamp = true, Camp = u })) { paced++; continue; }   // #435: a few per frame
                if (CampunitMakeNow(u)) made++;
            }
            if (units.Count > 0 && paced == 0) Log("Co-op: made " + made + " of the host's " + units.Count + " camp attacker(s) here under the host's ids; positions, hit points and combat follow from the host");
            else if (paced > 0) Log("Co-op: making the host's " + units.Count + " camp attacker(s) here under the host's ids, a few per frame; positions, hit points and combat follow from the host");
        }

        /// <summary>Client: make one announced camp attacker now (from the pacer, or at once with switch "spawnpace" off).</summary>
        bool CampunitMakeNow(CampUnit u)
        {
            string hostId = u.Id;
            if (_aliasToLocal.ContainsKey(hostId) || Game.Instance.State.Units.Any(x => x.UniqueId == hostId) || !ConfirmFirstSummonSeen(hostId)) { _campKnown++; return false; }
            var bp = ResourcesLibrary.TryGetBlueprint<BlueprintUnit>(u.Blueprint);
            if (bp == null) { _campFailed++; Log("Co-op: the host's camp attacker " + hostId + " is of a kind this copy does not have (" + u.Blueprint + "); not made here"); return false; }
            string why;
            UnitEntityData unit = MakeHostUnit(hostId, bp, new Vector3(u.X, u.Y, u.Z), "asis", out why);
            if (unit == null) { _campFailed++; Log("Co-op: camp attackers: " + why); return false; }
            _campMade++;
            return true;
        }

        /// <summary>Bot actions of this part; null when the words are not one of them.</summary>
        string CampunitsBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "camp-ambush" && w[0] != "camp-check" && w[0] != "camp-stats")) return null;
            if (session == null || session.Mode == SessionMode.Offline) return "fail: no session";
            string stats = "announced " + _campAnnounced + ", made here " + _campMade + ", here already " + _campKnown + ", not made " + _campFailed + ", lists refused " + _campRefused + ", waiting " + _campPending.Count + "; " + FightclockStats();
            if (w[0] == "camp-stats") return "ok: " + stats;
            if (!InGame) return "fail: not in a game";
            if (w[0] == "camp-check")
            {
                if (session.Mode == SessionMode.Client && !FeatureSwitches.On(FeatureSwitches.CampUnits)) return "skip: 'Camp attackers from the host' is switched off";
                if (_campLastIds.Count == 0) return "skip: no camp attack was announced in this session (" + stats + ")";
                int same = 0, alias = 0; var missing = new List<string>();
                foreach (string id in _campLastIds)
                {
                    UnitEntityData u = FindUnit(id);
                    if (u == null) missing.Add(id); else if (u.UniqueId == id) same++; else alias++;
                }
                string found = _campLastIds.Count + " announced: " + same + " here under the host's id, " + alias + " under an own id, " + missing.Count + " missing"
                    + (missing.Count > 0 ? " (" + string.Join(", ", missing.Take(5).ToArray()) + ")" : "") + "; " + stats;
                return missing.Count == 0 ? "ok: " + found : "fail: " + found;
            }
            // camp-ambush [near <member>]
            if (session.Mode != SessionMode.Host) return "fail: only the host's camp is attacked (clients make the host's units)";
            Game game = Game.Instance;
            if (game.CurrentMode != GameModeType.Default && game.CurrentMode != GameModeType.Pause) return "fail: no camp attack in mode " + game.CurrentMode;
            string near = w.Length > 2 && w[1] == "near" ? w[2] : "0";
            UnitEntityData member = BotUnit(near);
            if (member == null) return "fail: no party member '" + near + "'";
            List<UnitEntityData> units; int cr;
            try { units = RandomEncounterUnitSelector.SpawnCampRandomEncounter(out cr); }
            catch (Exception ex) { return "fail: the game could not pick camp attackers: " + ex.Message; }
            if (units == null || units.Count == 0) return "skip: the game picked no camp attackers in " + AreaId + " (the area has no random-encounter tags, or no unit fits its challenge rating)";
            try
            {
                RandomEncounterUnitSelector.PlaceUnitsOutsideOfCamp(units, member.Position);
                RandomEncounterUnitSelector.StartCombat(units);
            }
            catch (Exception ex) { return "fail: " + units.Count + " camp attacker(s) were made but not placed: " + ex.Message; }
            int told = session.PlayerCount > 1 ? CampunitsAnnounce(units) : 0;
            if (told == 0) _campLastIds = units.Select(u => u.UniqueId).ToList();
            return "ok: " + units.Count + " camp attacker(s) of challenge rating " + cr + " near " + member.CharacterName + ": "
                + string.Join(", ", units.Take(6).Select(u => u.Blueprint.name + " " + u.UniqueId).ToArray()) + (units.Count > 6 ? ", ..." : "")
                + (told > 0 ? "; the joined players were told" : "; nobody is joined, nothing was announced");
        }
#else
        public void BeforeCampEncounter() { }
        void CampunitsAfterEncounter() { }
        void CampunitsOnMessage(Dictionary<string, string> v) { }
        void CampunitsTick() { }
        string CampunitsBotAction(string[] w, Session session) { return null; }
#endif
    }
}
