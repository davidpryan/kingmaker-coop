using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "onesided" part (issue #194). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // A living, in-game unit that only the host or only this copy has was shown as info.units.onlyHost / onlyHere
    // and never counted, so "in step" could hide a ghost (clickable here, unknown to the host) or an unseen unit
    // (acting on the host, invisible here). Here the client's state check gets one counted key, units.oneSided:
    // "0" on the host and on a client without such a unit, else the number with up to three names. The rule when
    // a unit counts is game-free (src/Onesided.cs): one-sided for 10 s of running game and two looks. The clock
    // stands still for any stretch in which this copy was seen paused (a unit made while paused enters the area on the next unpaused tick),
    // dead units are left out (units.dead covers them), and party members are left out (story.party covers them).
    // What follows a difference is the session's usual path for a value that is not story: three checks in a row,
    // then a catch-up from the host's full state (its snapshot now names every unit's blueprint, so PairSummons can
    // pair a unit both copies have under different ids), and only if that leaves it, the host's save (Session.
    // OneSidedLastResort; twice a session at most). Switch "onesided" (client): off makes the key report-only.
    //
    // Bot actions:
    //   onesided [expect <n>]     the tracker's picture on this copy; with expect: fail unless exactly n units count
    //   onesided after-save [repaired]  #323: after a load of the host's save for the unit the bot spawned and hid here:
    //                             REPAIRED (the save brought it back) or EXCUSED (still there after loading); waits
    //                             ("fail: waiting") until that load and two looks after it; "repaired": EXCUSED fails
    //   spawn-hide | spawn-show   this copy only: take the unit the bot last spawned out of the game / put it back
    //                             (UnitEntityData.IsInGame, a public property with a public setter in 2.1.7b);
    //                             makes a one-sided unit on purpose; spawn-show finds the hidden unit in
    //                             State.Units.All (walking State.Units skips units out of the game, 2.1.7b)
    // #284: a unit that a load of the host's save left one-sided is excused from then on (Session.OneSidedNotFixedBySave),
    // said once; and the save asked for it is made fresh (the one kept ready may predate the unit).
    // No hook, no reflection lookup, no message. Nothing here has run in the game.
    public partial class GameBridge
    {
        readonly Onesided _onesided = new Onesided();
        float _onesidedPausedAt = -100f, _onesidedLookAt = -50f;

        /// <summary>Every frame: remember when this copy was last seen paused.</summary>
        void OnesidedTick() { if (ConfirmPaused) _onesidedPausedAt = Time.realtimeSinceStartup; }

        OnesidedUnit OnesidedHostUnit(UnitSnapshot s)
        {
            string name = "";
            if (!string.IsNullOrEmpty(s.BlueprintGuid))
            {
                BlueprintUnit blueprint = ResourcesLibrary.TryGetBlueprint<BlueprintUnit>(s.BlueprintGuid);
                if (blueprint != null) name = blueprint.name;
            }
            return new OnesidedUnit { Id = s.UnitId, Name = name, HostOnly = true };
        }

        /// <summary>Client with a fresh picture of the host's units: units.oneSided and its note.</summary>
        void OnesidedKeys(Dictionary<string, string> d, List<OnesidedUnit> oneSided, Dictionary<string, UnitEntityData> byId, HashSet<UnitEntityData> matched)
        {
            HashSet<UnitEntityData> party = null;
            try { party = new HashSet<UnitEntityData>(Game.Instance.Player.ControllableCharacters); } catch (Exception) { }
            _onesided.NoteMatched(matched.Select(u => u.UniqueId));   // #744: units the host has (had)
            foreach (UnitEntityData unit in byId.Values)
            {
                if (matched.Contains(unit) || unit.Descriptor.State.IsDead) continue;
                if (party != null && party.Contains(unit)) continue;   // who is in the party is story.party's
                oneSided.Add(new OnesidedUnit { Id = unit.UniqueId, Name = AuditBlueprintName(unit), HostOnly = false });
            }
            int before = _onesided.Count;
            // Not running when this copy is paused now or was seen paused since the last look (the summary may be
            // read only once per state check, #155): that stretch does not count towards the settle time.
            float now = Time.realtimeSinceStartup;
            bool running = !ConfirmPaused && _onesidedPausedAt < _onesidedLookAt;
            _onesidedLookAt = now;
            _onesided.NotFixedBySave = Session != null ? Session.OneSidedNotFixedBySave : null;   // #284
            _onesided.Observe(now, running, oneSided);
            d[Session.OneSidedKey] = _onesided.Value;
            if (_onesided.Note != "") d["info.units.oneSidedNote"] = _onesided.Note;
            if (_onesided.Count > 0) d[Session.OneSidedIdsKey] = string.Join(",", _onesided.Counted.ToArray());   // #284: which units a save is asked for
            foreach (string key in _onesided.NotFixedNow)
                Once("onesided-notfixed-" + key, "Co-op: a unit only one copy has (" + key + ", " + _onesided.Note + ") was still there after loading the host's save for it; "
                    + "no further catch-up or save is asked for it this session (press 'Out of step?' if it matters)");
            OnesidedTakeOutGone(byId);
            if (_onesided.Count > 0 && _onesided.Count != before)
                Once("onesided-" + _onesided.Value, "Co-op: " + _onesided.Count + " living unit(s) on one copy only for " + _onesided.SettleSeconds.ToString("0") + " s or more: " + _onesided.Value
                    + (FeatureSwitches.On(FeatureSwitches.Onesided) ? "; the state check counts it" : "; shown only (the switch 'onesided' is off)"));
        }

        /// <summary>
        /// #744 (4-player soak, 2026-12-08): a unit this copy still has alive that was matched to one of the host's units
        /// and that the host's game no longer has (it died and was removed there) is taken out of this copy's game too
        /// (UnitEntityData.IsInGame = false, as the bot's spawn-hide). Switch "onesided". Joined copies only (the host
        /// has no picture to compare with).
        /// </summary>
        void OnesidedTakeOutGone(Dictionary<string, UnitEntityData> byId)
        {
            if (!FeatureSwitches.On(FeatureSwitches.Onesided)) return;
            foreach (string id in _onesided.GoneOnHost())
            {
                UnitEntityData unit;
                if (!byId.TryGetValue(id, out unit) || unit == null || !unit.IsInGame) continue;
                string name = AuditBlueprintName(unit);
                try { unit.IsInGame = false; }
                catch (Exception ex) { Once("onesided-gone-fail-" + id, "Co-op: could not take out " + name + " (" + id + "), which the host's game no longer has: " + ex.Message); continue; }
                OnesidedTakenOut++;
                Log("Co-op: took " + name + " (" + id + ") out of the game here: the host's game had it and no longer has it (" + OnesidedTakenOut + " this session)");
            }
        }

        /// <summary>#744: units taken out because the host's game no longer had them.</summary>
        public int OnesidedTakenOut { get; private set; }

        /// <summary>The host, or a client without a fresh picture of the host's units (another area, loading, an old snapshot).</summary>
        void OnesidedNoPicture(Dictionary<string, string> d)
        {
            _onesided.Reset();
            d[Session.OneSidedKey] = "0";
        }

        string OnesidedBotAction(string[] w, Session session)
        {
            if (w[0] == "onesided")
            {
                string text = "units on one copy only: " + _onesided.Count + " counted (" + _onesided.Value + "), " + _onesided.Waiting + " not settled yet, " + _onesided.Excused + " excused"
                    + (_onesided.Note != "" ? " [" + _onesided.Note + "]" : "") + "; settle " + _onesided.SettleSeconds.ToString("0") + " s; switch " + (FeatureSwitches.On(FeatureSwitches.Onesided) ? "on" : "off")
                    + (session != null ? "; saves asked for this: " + session.OneSidedSaves : "");
                if (w.Length > 1 && w[1] == "after-save")   // #323
                {
                    string spawned = ""; bool? here = null;
#if !COOP_STUBS
                    spawned = _botspawnLastId;
                    if (spawned != "") { UnitEntityData u = FindUnit(spawned); here = u != null && u.IsInGame; }
#endif
                    if (session == null) return "fail: no session";
                    return Onesided.AfterSave(spawned, session.OneSidedSaves, session.MaxOneSidedSaves, session.OneSidedNotFixedBySave, _onesided.LooksSinceLoad,
                        _onesided.Count, _onesided.Value, _onesided.NotFixedNow, _onesided.Note, here, w.Length > 2 && w[2] == "repaired");
                }
                int want;
                if (w.Length > 2 && w[1] == "expect" && int.TryParse(w[2], out want))
                    return (_onesided.Count == want ? "ok: " : "fail: expected " + want + " counted; ") + text;
                return "ok: " + text;
            }
#if !COOP_STUBS
            if (w[0] == "spawn-hide" || w[0] == "spawn-show")
            {
                if (_botspawnLastId == "") return "skip: nothing was spawned on this copy";
                bool show = w[0] == "spawn-show";
                // #284: the game's unit list (EntityPool) skips a unit that is out of the game when walked (its
                // enumerator reads IsInGame), so the hidden unit is looked up in the pool's whole set (All) as well.
                UnitEntityData unit = FindUnit(_botspawnLastId);
                if (unit == null) unit = Game.Instance.State.Units.All.FirstOrDefault(u => u != null && u.UniqueId == _botspawnLastId);
                if (unit == null) return "fail: the spawned unit " + _botspawnLastId + " is not in this area";
                if (unit.IsInGame == show) return "ok: " + unit.CharacterName + " was already " + (show ? "in the game" : "out of the game") + " on this copy";
                unit.IsInGame = show;
                return "ok: " + unit.CharacterName + " (" + AuditBlueprintName(unit) + ", " + unit.UniqueId + ") is now " + (show ? "in the game again" : "out of the game") + " on this copy only";
            }
#endif
            return null;
        }
    }
}
