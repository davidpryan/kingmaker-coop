using System;

namespace KingmakerCoop
{
    /// <summary>
    /// The order of the test bot's <c>fixture-preset</c> (host): never a new game started over a loaded game.
    ///
    /// PC fixtures job 2026-12-16-fixtures-r17 (build-prologue-start, host log coop-20261216-191409-17756): fixture-preset
    /// called Game.LoadNewGame(preset, null) while OlegsTradingPost was loaded. LoadNewGame keeps the loaded game's
    /// PersistentState (it only calls Player.Initialize, and SavedAreaStates is not cleared) and then calls
    /// AreaDataStash.ClearAll(), which deletes the stash files [IL 2.1.7b, Game.LoadNewGame]. The early save had been in
    /// JamandisMansionThroneroom (the prologue), so its old area state was still listed, its file was gone,
    /// DeserializeAreaJson caught the missing file and gave null ("No json state for ..."), and UnstashAreaState threw a
    /// NullReferenceException on it [IL: set_SavedFogOfWarMask on the null]; the load died with "game yes, player yes,
    /// area no" until the 300 s watchdog. build-dungeon-stage's preset loaded (PC qa1b081641001) because that save had
    /// never been in DungeonStartHub_Roguelike.
    ///
    /// The game's own new game from a preset over a running game, the developers' CheatsTransfer.NewGameCoroutine, does:
    /// if an area is loaded, Game.ResetToMainMenu(null, null) (which disposes the state and makes a new Game with
    /// Game.Reset); wait while loading; then MainMenu.EnterGame(() => Game.Instance.LoadNewGame(preset, null)) [IL].
    /// This class is that order, game-free; GameBridge.BotFixtureEdit.cs runs the acts it names, every frame from Tick,
    /// because the test bot holds its steps while the host is out of the game (a "retry" could never ask again).
    /// </summary>
    public sealed class Presetstart
    {
        public enum Act { Nothing, ResetToMenu, EnterGame, GiveUp }

        /// <summary>How long the host may take to reach the main menu before the start is given up (logged; the bot's own 300 s hold ends the run).</summary>
        public const float MenuLimitSeconds = 240f;

        /// <summary>The preset waiting for the main menu, or null.</summary>
        public string Pending { get; private set; }
        float _since;

        /// <summary>
        /// fixture-preset asked for <paramref name="preset"/> (already resolved and allowed). Returns what to do now; the answer
        /// is the bot's. A game loaded: go to the main menu first and start from there (Tick). At the main menu: start now.
        /// </summary>
        public Act Ask(string preset, bool loading, bool areaLoaded, bool atMenu, float now, out string answer)
        {
            if (string.IsNullOrEmpty(preset)) { answer = "fail: no preset"; return Act.Nothing; }
            if (Pending != null) { answer = "fail: a new game from preset " + Pending + " is already under way (the host is going to the main menu first)"; return Act.Nothing; }
            if (loading) { answer = "fail: still loading"; return Act.Nothing; }
            if (areaLoaded)
            {
                Pending = preset; _since = now;
                answer = "ok: a game is loaded, so the host goes to the main menu first (as the game's own new game from a preset does), then a new game from preset " + preset + "; wait for the load";
                return Act.ResetToMenu;
            }
            if (atMenu) { answer = "ok: at the main menu: new game from preset " + preset + "; wait for the load"; return Act.EnterGame; }
            answer = "fail: neither in an area nor at the main menu (a load that died leaves a game with no area); go back with backup-load, or to the menu with `H to-menu force`";
            return Act.Nothing;
        }

        /// <summary>
        /// Every frame while a preset waits: at the main menu and not loading, start it (<paramref name="preset"/> names it;
        /// the wait is over). Past <see cref="MenuLimitSeconds"/> give up. Never starts while an area is loaded.
        /// </summary>
        public Act Tick(bool loading, bool areaLoaded, bool atMenu, float now, out string preset, out string say)
        {
            preset = Pending; say = null;
            if (Pending == null) return Act.Nothing;
            if (atMenu && !loading && !areaLoaded)
            {
                Pending = null;
                say = "at the main menu after " + Math.Max(0f, now - _since).ToString("0") + " s: new game from preset " + preset;
                return Act.EnterGame;
            }
            if (now - _since > MenuLimitSeconds)
            {
                Pending = null;
                say = "gave up the new game from preset " + preset + ": the main menu was not reached in " + MenuLimitSeconds.ToString("0") + " s (loading " + (loading ? "yes" : "no") + ", area " + (areaLoaded ? "yes" : "no") + ")";
                return Act.GiveUp;
            }
            return Act.Nothing;
        }
    }
}
