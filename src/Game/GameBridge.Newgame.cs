using System;
using System.IO;
using System.Linq;
using Kingmaker;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.Utility;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: "new game from the main menu" for the test bot (rules and answers in src/Newgame.cs, game-free and tested).
    // Test bot only; nothing here runs for players, sends a message or installs a hook.
    //
    // Bot actions:
    //   new-game        a copy at the main menu: starts a new game with the game's own MainMenu.FastStartNewGame (no clicks,
    //                   no character creation): the first pregenerated character of CharGen.GetPregens(0), the new-game
    //                   preset of BlueprintRoot, alignment and name filled in by the game itself. "skip:" in a game.
    //   new-game-state  where that new game is: "wait:" until the first area has loaded and the first quiet moment has
    //                   asked for a "Coop sync" save and it is written, then "ok:". Use `retry 300 H new-game-state`.
    // The host's boot falls back to it: LoadLatestCoopSave at the main menu with no co-op save in the save folder starts
    // a new game (and Tick writes the co-op save once the first area is up), so a test PC needs no save made by hand.
    //
    // Game members used (all read from 2.1.7b's Assembly-CSharp.dll with Mono.Cecil, 2026-12-08): Kingmaker.MainMenu.
    // FastStartNewGame() (public; it sets Game.NewGamePreset from BlueprintRoot.NewGamePreset, raises IUIStartChargen with
    // ChargenUnit(CharGen.GetPregens(DlcType 0).First()), selects alignment 10 / name / the first male voice on the
    // LevelUpController of Game.UI and Commit()s, which ends in MainMenu.HandleLevelUpComplete -> EnterGame -> Game.
    // LoadNewGame()), BlueprintRoot.Instance.CharGen.GetPregens(DlcType). BeginSave is the co-op save of a normal session.
    // Nothing here has run in the game: the order of calls is the game's own, the wait for the first area and the save
    // (a prologue cutscene may hold the first quiet moment) is a guess until a run shows it.
    public partial class GameBridge
    {
        bool _ngStarted, _ngSaveAsked;
        DateTime _ngStartedUtc;
        float _ngStartedAt, _ngNext;
        string _ngSaid = "", _ngFinal;   // _ngFinal: the last word once it is "ok" or "fail"

        string BotNewgameAction(string[] w)
        {
            if (w[0] == "new-game") return NewgameStart();
            if (w[0] == "new-game-state") return NewgameState();
            return null;
        }

        /// <summary>Starts the game's own fast new game from the main menu; the answer is the bot's.</summary>
        string NewgameStart()
        {
            bool atMenu = AtMainMenu;
            bool loading = LoadingProcess.Instance != null && LoadingProcess.Instance.IsLoadingInProcess;
            bool inGame = !atMenu && InGame;
            string error = null, character = "";
            // At the menu a minute after the last start is another run's: the menu shows for a moment after the call as well.
            bool already = _ngStarted && (!atMenu || Time.realtimeSinceStartup - _ngStartedAt < 60f);
            if (atMenu && !already)
            {
                try
                {
                    character = NewgameFirstPregen();
                    MainMenu menu = UnityEngine.Object.FindObjectOfType<MainMenu>();
                    menu.FastStartNewGame();
                    _ngStarted = true; _ngSaveAsked = false; _ngFinal = null; _ngStartedUtc = DateTime.UtcNow; _ngStartedAt = Time.realtimeSinceStartup;
                    Log("Co-op: test bot: new game started from the main menu" + (character != "" ? " as " + character : ""));
                }
                catch (Exception ex) { error = ex.Message; Log("Co-op: test bot: the new game could not be started: " + ex); }
            }
            return Newgame.StartAnswer(atMenu, inGame, loading, already, character, error);
        }

        /// <summary>The name of the pregenerated character the game's fast new game takes (the first of its list), for the log and the answer.</summary>
        static string NewgameFirstPregen()
        {
#if !COOP_STUBS
            try
            {
                var pregens = Kingmaker.Blueprints.Root.BlueprintRoot.Instance.CharGen.GetPregens((Kingmaker.Blueprints.Root.DlcType)0);
                return pregens != null && pregens.Length > 0 ? pregens[0].name : "";
            }
            catch (Exception) { return ""; }
#else
            return "";
#endif
        }

        string NewgameState()
        {
            if (_ngFinal != null) return _ngFinal;
            Newgame.Todo todo;
            return NewgamePoll(out todo);
        }

        string NewgamePoll(out Newgame.Todo todo)
        {
            bool atMenu = AtMainMenu;
            bool inGame = !atMenu && InGame;
            bool saveBusy = inGame && SaveInProgress;
            return Newgame.Poll(_ngStarted, inGame, inGame && Stuck, inGame && QuietMoment, _ngSaveAsked, saveBusy, NewgameSaveWritten(),
                _ngStarted ? Time.realtimeSinceStartup - _ngStartedAt : 0, out todo);
        }

        bool NewgameSaveWritten()
        {
            if (!_ngSaveAsked) return false;
            var dir = new DirectoryInfo(SaveFolder);
            FileInfo newest = dir.Exists ? dir.GetFiles("*Coop_sync*.zks").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault() : null;
            return newest != null && Newgame.SaveIsFresh(newest.LastWriteTimeUtc, _ngStartedUtc);
        }

        /// <summary>Every frame from Tick: once a started new game is in its first area, the co-op save is asked for at the first quiet moment. Nothing unless "new-game" ran.</summary>
        void NewgameTick()
        {
            if (!_ngStarted || Time.realtimeSinceStartup < _ngNext) return;
            _ngNext = Time.realtimeSinceStartup + 1f;
            Newgame.Todo todo;
            string said = NewgamePoll(out todo);
            if (todo == Newgame.Todo.RequestSave && BeginSave()) _ngSaveAsked = true;
            if (said != _ngSaid && !said.StartsWith("wait: loading", StringComparison.Ordinal)) { _ngSaid = said; Log("Co-op: test bot: new game: " + said); }
            if (said.StartsWith("ok", StringComparison.Ordinal) || said.StartsWith("fail", StringComparison.Ordinal)) { _ngFinal = said; _ngStarted = false; }   // the last word: stop watching
        }
    }
}
