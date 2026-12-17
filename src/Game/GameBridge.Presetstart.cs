using System;
using Kingmaker;
using Kingmaker.EntitySystem.Persistence;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the order of the test bot's "fixture-preset" (rule and why in src/Presetstart.cs, game-free and tested).
    // Test bot only; nothing here runs for players, sends a message or installs a hook. Nothing runs unless fixture-preset asked.
    //
    // Game members used (2.1.7b Assembly-CSharp IL, read 2026-12-17 with ikdasm; none of this has run in the game):
    // Game.ResetToMainMenu(string, Action) (StopAll, then SceneLoader.LoadMainMenuCoroutine: UnloadArea, DisposeState, Game.Reset
    // = a new Game instance, MainMenu scene), MainMenu.EnterGame(Action) (public; "Double game start detected!" on a second call;
    // EnterGameCoroutine: loading screen, MainMenu.Dispose, LoadBaseMechanics, then Runner.Run(action)),
    // CheatsTransfer.NewGameCoroutine (the order copied: CurrentlyLoadedArea != null -> ResetToMainMenu(null, null); yield while
    // LoadingProcess.IsLoadingInProcess; FindObjectOfType<MainMenu>().EnterGame(() => Game.Instance.LoadNewGame(preset, null))).
    public partial class GameBridge
    {
        readonly Presetstart _presetStart = new Presetstart();

        /// <summary>fixture-preset's last part, after the preset is resolved and allowed: the answer is the bot's.</summary>
        string PresetstartAsk(string name)
        {
            string answer;
            bool loading = LoadingProcess.Instance.IsLoadingInProcess;
            var act = _presetStart.Ask(name, loading, Game.Instance.CurrentlyLoadedArea != null, !loading && AtMainMenu, Time.realtimeSinceStartup, out answer);
            try
            {
                if (act == Presetstart.Act.ResetToMenu) Game.Instance.ResetToMainMenu(null, null);
                else if (act == Presetstart.Act.EnterGame && !FixtureBlueprints.EnterGameFromMenu(name)) return "fail: no main menu to start the preset from";
            }
            catch (Exception ex) { return "fail: " + act + " threw " + ex.GetType().Name + ": " + ex.Message + " (go back with `H backup-load " + _botgiveBackupName + "`)"; }
            return answer;
        }

        /// <summary>Every frame from Tick: a preset waiting for the main menu is started once the menu is up. Nothing unless fixture-preset asked.</summary>
        void PresetstartTick()
        {
            if (_presetStart.Pending == null) return;
            bool loading = LoadingProcess.Instance.IsLoadingInProcess;
            string preset, say;
            var act = _presetStart.Tick(loading, Game.Instance.CurrentlyLoadedArea != null, !loading && AtMainMenu, Time.realtimeSinceStartup, out preset, out say);
            if (act == Presetstart.Act.EnterGame && !FixtureBlueprints.EnterGameFromMenu(preset)) say = "no main menu found to start preset " + preset;
            if (say != null) Log("Co-op: test bot: fixture-preset: " + say);
        }
    }
}
