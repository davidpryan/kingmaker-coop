using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Persistence;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "enternow" part (issue #235, item 1). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // Seen in the game: the host's bot spawned an enemy; the host had it in its area ("here"), the joined copy had made
    // it but it was still on the game's list of units to add ("waiting"), and the joined player's attack found nobody.
    // Why (from the code): the host's unit enters its area on the host's next tick; the host's game may then pause (its
    // own auto-pause on an enemy coming into view or engaging, #217, or its player). The spawn announcement and the
    // pause reach the joined copy one after the other, often in the same frame: the unit is made, the game is paused
    // before its next tick, and EntityCreationController is not ticked in the Pause mode. Both copies are paused, one
    // has the unit and one does not, for as long as the pause lasts. The host's real summons (OnHostSummon) take the
    // same road: a summon followed at once by a pause was invisible and untargetable on the joined copy until unpausing.
    //
    // Checked in 2.1.7b:
    //   Game.EntityCreator                       public field, Kingmaker.Controllers.EntityCreationController
    //   EntityCreationController.Tick()          public, no parameters: for every queued entry State.AddEntityData(entity),
    //                                            stops a unit's movement agent, raises IUnitHandler.HandleUnitSpawned (or
    //                                            IMapObjectHandler), then clears the queue. Nothing in it reads the game mode.
    //   The game calls it directly, outside the controller loop, from Game.OnAreaLoaded, Game.HandleAreaBeginUnloading
    //   and RestController (StopRestProcess): its own way of adding queued units at once.
    //   EntityCreationController.CreationQueue   public (used by ConfirmWaitingToEnter).
    // So a joined copy that is paused calls Tick() itself for the units it made for the host. The call adds everything
    // queued (the game would add the same entries on its next unpaused tick). Joined copies only; switch "enternow".
    // Not run in the game: whether every HandleUnitSpawned subscriber is content in the Pause mode is a guess; a
    // failure is caught, counted and logged, and the unit then enters when unpaused as before.
    public partial class GameBridge
    {
#if !COOP_STUBS
        readonly List<KeyValuePair<UnitEntityData, string>> _enterPending = new List<KeyValuePair<UnitEntityData, string>>();
        int _enterNowUnits, _enterNowFailed, _enterWatched;
        float _enterNextTry;

        /// <summary>Joined copy: a unit was just made for the host. Kept until the game has it in the area.</summary>
        void EnterWatch(UnitEntityData made, string name)
        {
            if (made == null || Session == null || Session.Mode != SessionMode.Client || !ConfirmWaitingToEnter(made)) return;
            _enterWatched++;
            _enterPending.Add(new KeyValuePair<UnitEntityData, string>(made, name ?? made.CharacterName));
            _enterNextTry = 0f;
            EnterTick();
        }

        /// <summary>Every frame (one line in the tick); nothing to do unless a unit made for the host still waits.</summary>
        void EnterTick()
        {
            if (_enterPending.Count == 0) return;
            _enterPending.RemoveAll(kv => kv.Key.Destroyed || !ConfirmWaitingToEnter(kv.Key));
            Game game = Game.Instance;
            if (_enterPending.Count == 0 || game == null || game.EntityCreator == null) return;
            if (Session == null || Session.Mode != SessionMode.Client) { _enterPending.Clear(); return; }
            bool loading = LoadingProcess.Instance != null && LoadingProcess.Instance.IsLoadingInProcess;
            if (!Spawnwatch.EnterNowDue(_enterPending.Count, ConfirmPaused, loading, FeatureSwitches.On(FeatureSwitches.EnterNow))) return;
            float now = Time.realtimeSinceStartup;
            if (now < _enterNextTry) return;
            _enterNextTry = now + 2f;   // after a failure: not every frame

            List<KeyValuePair<UnitEntityData, string>> asked = _enterPending.ToList();
            try { game.EntityCreator.Tick(); }
            catch (Exception ex) { _enterNowFailed++; Log("Co-op: adding the host's unit(s) to the area while paused failed (" + ex.GetType().Name + ": " + ex.Message + "); they enter when this game is unpaused"); }
            _enterPending.RemoveAll(kv => kv.Key.Destroyed || !ConfirmWaitingToEnter(kv.Key));
            List<string> entered = asked.Where(kv => !_enterPending.Any(p => ReferenceEquals(p.Key, kv.Key))).Select(kv => kv.Value).ToList();
            _enterNowUnits += entered.Count;
            Log("Co-op: " + Spawnwatch.EnterNowLine(entered, _enterPending.Count, game.CurrentMode.ToString()));
            if (entered.Count == 0) _enterNextTry = now + 30f;   // it did not help: not again (and no log line) for a while
            if (entered.Count > 0) BotspawnLook(true);   // the bot's spawn-check on the other copies hears it at once
        }

        /// <summary>Bot: "enter-stats": how many units made for the host this copy added to its area while paused.</summary>
        string EnterBotAction(string[] w)
        {
            if (w.Length == 0 || w[0] != "enter-stats") return null;
            return "ok: made for the host and watched " + _enterWatched + ", added while paused " + _enterNowUnits + ", attempts that failed " + _enterNowFailed + ", still waiting " + _enterPending.Count
                + ", switch " + (FeatureSwitches.On(FeatureSwitches.EnterNow) ? "on" : "off") + ", paused now " + ConfirmPaused;
        }
#else
        void EnterWatch(UnitEntityData made, string name) { }
        void EnterTick() { }
        string EnterBotAction(string[] w) { return null; }
#endif
    }
}
