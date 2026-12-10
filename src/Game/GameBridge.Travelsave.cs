using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Area;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.GameModes;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "travelsave" part (issue #187). Game-facing code lives in src/Game/ and src/Main.cs;
    // the rules (when the save is sent, when the others follow, the lines on screen) are game-free in src/Session.cs.
    //
    // The host travelled into a fight: the game refuses to save in combat, in a conversation and in a cutscene
    // (SaveManager.IsSaveAllowed: no area, Player.IsInCombat, game over, the Dialog and Cutscene modes, a world-map
    // encounter in progress, the dual-companion switch), so the save for the others, made after arrival, could not be
    // made and they stayed in the old area for the whole fight.
    //
    // What the game does itself (2.1.7b, read from the IL of the private Game.LoadArea(BlueprintArea area,
    // BlueprintAreaEnterPoint enterPoint, AutoSaveMode autoSaveMode, bool forceUnload, SaveInfo saveInfo); nothing of
    // this part has run in the game):
    // - an area change is a list of steps queued in LoadingProcess (StartLoadingProcess(IEnumerator, Action,
    //   LoadingProcessTag, float)); LoadingProcess.TickLoading runs the current step by calling MoveNext on it;
    // - AutoSaveMode.BeforeExit queues SaveManager.SaveRoutine(GetNextAutoslot(), false) before the old area is
    //   unloaded: that save is of the OLD area, so a save made when leaving does not load into the destination;
    // - AutoSaveMode.AfterEntry queues the same after the new area is loaded and its time of day matched, directly
    //   before the last step, Game.AreaLoadingComplete() - still in the loading screen, before play resumes;
    // - SaveRoutine itself returns without saving when IsSaveAllowed() is false.
    //
    // So: on the host, with players joined, every area change gets one more step at the place of the game's own
    // after-entry autosave: a co-op save through the same SaveRoutine (two hooks: a prefix on the private LoadArea
    // notes that this is a real area change, a prefix on AreaLoadingComplete - which LoadArea calls to build its last
    // step - queues the save before that step). The session sends that save as soon as the host is in the area and
    // makes no second one. When the game refuses even there (IsSaveAllowed false in the loading screen, e.g. a
    // world-map encounter), the session tells the players left behind the enter point, and their copies make the
    // same area change by themselves (FollowHost: Game.LoadArea(enterPoint, AutoSaveMode.None)).
    public partial class GameBridge : ITravelGame
    {
#if !COOP_STUBS
        bool _travelArmed;
        string _travelPoint, _travelArea, _travelSaveArea;
        SaveInfo _travelMade;

        /// <summary>
        /// Hook, prefix on the private Game.LoadArea(area, enterPoint, autoSaveMode, forceUnload, saveInfo): every copy
        /// notes the point it enters the new area by; the host with players joined arms the save for the loading screen.
        /// Not for a save being loaded (saveInfo given) or the first area from the main menu.
        /// </summary>
        public void TravelsaveOnLoadArea(BlueprintArea area, BlueprintAreaEnterPoint enterPoint, SaveInfo saveInfo, Session session)
        {
            _travelArmed = false;
            Game game = Game.Instance;
            if (saveInfo != null || area == null || game == null || game.CurrentlyLoadedArea == null)
            {
                _travelPoint = null; _travelArea = null;
                // run 906b: a loaded save forgets the save made in an earlier loading screen; ArrivalSavePath gave it
                // again once the host was back in that area, with the game from before the load in it
                if (saveInfo != null) { _travelMade = null; _travelSaveArea = null; }
                return;
            }
            if (game.CurrentlyLoadedArea == area) return;   // a forced reload of the same area: not travel
            _travelPoint = enterPoint != null ? enterPoint.AssetGuid : null;
            _travelArea = area.name;
            _travelMade = null; _travelSaveArea = null;
            if (session == null || session.Mode != SessionMode.Host || session.PlayerCount < 2) return;
            if (!FeatureSwitches.On(FeatureSwitches.TravelSave)) return;
            if (KingdomScreenNoTravelSave(game.CurrentlyLoadedArea.name, area.name, session)) { Log("Co-op: " + area.name + ": a kingdom screen change, no save in this loading screen (#268)"); return; }
            _travelArmed = true;
        }

        /// <summary>
        /// Hook, prefix on Game.AreaLoadingComplete() (LoadArea calls it to build the last step of the loading
        /// process): queue the co-op save before that step, where the game queues its own after-entry autosave.
        /// </summary>
        public void TravelsaveOnAreaComplete()
        {
            if (!_travelArmed) return;
            _travelArmed = false;
            LoadingProcess process = LoadingProcess.Instance;
            if (process == null) return;
            process.StartLoadingProcess(TravelsaveRoutine(_travelArea), null, LoadingProcessTag.None, 2f);
            Log("Co-op: the party is travelling to " + _travelArea + "; the save for the others is made in this loading screen, where the game makes its own autosave after entering an area");
        }

        /// <summary>The queued step: the game's own save routine for a fresh co-op save, followed as BeginSave's is.
        /// Never throws into the game's loading process.</summary>
        IEnumerator TravelsaveRoutine(string area)
        {
            SaveInfo previous, made;
            IEnumerator inner = TravelsaveBegin(area, out previous, out made);
            if (inner == null) yield break;
            while (true)
            {
                bool more;
                try { more = inner.MoveNext(); }
                catch (Exception ex)
                {
                    _saving = false;
                    Log("Co-op: the save in the loading screen failed (" + ex.Message + "); the save for the others is made after arriving, as before");
                    yield break;
                }
                if (!more) break;
                yield return inner.Current;
            }
            try
            {
                CoopSaveDone(previous, made);
                _travelMade = made; _travelSaveArea = area;
                Log("Co-op: the game's save routine for the others' save ran in the loading screen (" + made.Name + "); the save is sent once it is written and the game is in " + area);
            }
            catch (Exception ex) { _saving = false; Log("Co-op: the save in the loading screen could not be followed (" + ex.Message + "); the save for the others is made after arriving, as before"); }
        }

        IEnumerator TravelsaveBegin(string area, out SaveInfo previous, out SaveInfo made)
        {
            previous = _syncSave; made = null;
            try
            {
                Game game = Game.Instance;
                if (_saving || game.SaveManager.CommitInProgress) { Log("Co-op: no save in this loading screen: another save is still being written; the save for the others is made after arriving"); return null; }
                if (game.CurrentlyLoadedArea == null || game.CurrentlyLoadedArea.name != area) { Log("Co-op: no save in this loading screen: the game is not in " + area + " at this step; the save for the others is made after arriving"); return null; }
                if (!game.SaveManager.IsSaveAllowed())
                {
                    Log("Co-op: no save in this loading screen: the game does not allow a save on this arrival (its own rule: " + TravelsaveWhyNot() + "); the others follow by their own area change if it still refuses after arriving");
                    return null;
                }
                made = game.SaveManager.CreateNewSave("Coop sync");
                IEnumerator inner = game.SaveManager.SaveRoutine(made, false);
                _syncSave = made;
                _saving = true;
                _savingSince = Time.realtimeSinceStartup;
                return inner;
            }
            catch (Exception ex)
            {
                _saving = false; _syncSave = previous; made = null;
                Log("Co-op: the save in the loading screen could not be started (" + ex.Message + "); the save for the others is made after arriving, as before");
                return null;
            }
        }

        /// <summary>Which of the game's own rules (SaveManager.IsSaveAllowed) says no, for the log.</summary>
        static string TravelsaveWhyNot()
        {
            try
            {
                Game game = Game.Instance;
                if (game.Player.IsInCombat) return "the party is in combat";
                if (game.IsModeActive(GameModeType.Dialog)) return "a conversation";
                if (game.IsModeActive(GameModeType.Cutscene)) return "a cutscene";
                if (game.Player.GlobalMap != null && game.Player.GlobalMap.CurrentEncounterData != null) return "a world-map encounter is in progress";
                if (game.Player.GameOverReason.HasValue) return "the game is over";
            }
            catch (Exception) { }
            return "not known";
        }

        public string ArrivalSavePath
        {
            get
            {
                Game game = Game.Instance;
                if (_travelMade == null || _saving || game == null || game.SaveManager == null || game.SaveManager.CommitInProgress) return null;
                if (game.CurrentlyLoadedArea == null || game.CurrentlyLoadedArea.name != _travelSaveArea) return null;
                return DlcsaveWrittenPath(_travelMade);
            }
        }

        public string ArrivalPoint
        {
            get
            {
                Game game = Game.Instance;
                if (_travelPoint == null || game == null || game.CurrentlyLoadedArea == null || game.CurrentlyLoadedArea.name != _travelArea) return null;
                if (game.CurrentMode == GameModeType.GlobalMap || game.CurrentMode == GameModeType.CutsceneGlobalMap) return null;   // the world map is not followed onto
                return _travelPoint;
            }
        }

        public bool FollowHost(string point, out string why)
        {
            why = "";
            Game game = Game.Instance;
            if (game == null || game.CurrentlyLoadedArea == null) { why = "this copy is not in an area"; return false; }
            LoadingProcess process = LoadingProcess.Instance;
            if (process != null && process.IsLoadingInProcess) { why = "this copy is loading"; return false; }
            BlueprintAreaEnterPoint enter = ResourcesLibrary.TryGetBlueprint<BlueprintAreaEnterPoint>(point);
            if (enter == null || enter.Area == null) { why = "this copy does not know the place the host entered by"; return false; }
            if (enter.Area == game.CurrentlyLoadedArea) { why = "this copy is in that area already"; return false; }
            if (DungeonkeepRefuses(enter, out why)) return false;   // a dungeon stage would be made here, not the host's (src/Dungeonkeep.cs)
            Log("Co-op: following the host: loading " + enter.Area.name + " at " + enter.name + " (this copy's own area change, no autosave)");
            game.LoadArea(enter, AutoSaveMode.None);
            return true;
        }

        int _travelShown;

        /// <summary>Every frame: the session's newest line about a travel save that cannot be made, once on screen.</summary>
        void TravelsaveTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline) { _travelShown = 0; return; }
            int serial = session.TravelSerial;
            if (serial == _travelShown) return;
            if (serial < _travelShown) { _travelShown = serial; return; }   // a new session counts from 0 again
            if (!InGame) return;   // shown when this copy is back from its own loading screen
            _travelShown = serial;
            if (session.TravelNotice != "") FeedbackShow("Co-op: " + session.TravelNotice);
        }

        /// <summary>Bot: "travel-stats" (the counters and the newest line), "expect-travel-save" (the host sent the
        /// save made in the loading screen, or the players followed), "expect-with-host" (client: in the host's area).</summary>
        string TravelsaveBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "travel-stats" && w[0] != "expect-travel-save" && w[0] != "expect-with-host")) return null;
            if (session == null || session.Mode == SessionMode.Offline) return "fail: no session";
            string here = InGame ? AreaId : "(not in a game)";
            string stats = "arrival saves sent " + session.ArrivalSavesSent + ", follows asked " + session.TravelFollowsAsked + ", follows made here " + session.TravelFollowsDone
                + ", non-party orders kept from players elsewhere " + session.OrdersKeptFromOtherArea + ", in " + here
                + (session.Mode == SessionMode.Client ? ", the host in " + session.HostArea : "") + ", line: '" + session.TravelNotice + "'";
            if (w[0] == "travel-stats") return "ok: " + stats;
            if (w[0] == "expect-with-host")
            {
                if (session.Mode != SessionMode.Client) return "ok: this is the host (" + stats + ")";
                return InGame && !session.AreaMismatch && session.HostArea != "" ? "ok: " + stats : "fail: not in the host's area: " + stats;
            }
            if (session.Mode != SessionMode.Host) return "fail: expect-travel-save is for the host";
            if (!FeatureSwitches.On(FeatureSwitches.TravelSave)) return "skip: the travel save in the loading screen is switched off";
            return session.ArrivalSavesSent + session.TravelFollowsAsked > 0 ? "ok: " + stats : "fail: no save from a loading screen was sent and nobody was told to follow: " + stats;
        }
#else
        public string ArrivalSavePath { get { return null; } }
        public string ArrivalPoint { get { return null; } }
        public bool FollowHost(string point, out string why) { why = "not in this build"; return false; }
        void TravelsaveTick(Session session) { }
        string TravelsaveBotAction(string[] w, Session session) { return null; }
#endif
    }
}
