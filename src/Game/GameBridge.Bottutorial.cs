using System;
using System.Collections.Generic;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.GameModes;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the game's own tutorial windows while the test bot runs (test bot only; nothing here runs for
    // players, except TutorialOpen, which the activity part asks to name a tutorial instead of "the Esc menu").
    //
    // Seen on the owner's PC (run q886, main 791b58b, 2026-12-09): in spawn-turns and tb-scripted the first turn-based fight
    // after a fixture load left the host's game in EscMode for minutes ("Pe.. is in the Esc menu" on the host, "the host is
    // in the Esc menu" on the joined copy, both in the same 0.1 s as "Story flag set: TBMStarted"). Nothing ticks units
    // in EscMode, so every later cleanup waited 15 s for a death that never came ("1 deaths still not applied by the host's
    // game") and the next scenarios could not start ("the host's copy: the game is in mode EscMode"). It lasted until the
    // next fixture-load. Ten scenarios of chunks q886x017/x018 failed that way.
    //
    // Why [IL, 2.1.7b]: TurnBased.Controllers.CombatController.HandleCombatStart calls
    // BlueprintRoot.Instance.UITutorials.TBMStarted.Show() at every turn-based fight's start (the fixture saves do not
    // hold the "shown" mark, so it shows again after each load). DescriptionController.HandleOpenDescription shows a
    // full-screen tutorial with Game.StartMode(EscMode) then TutorialFullScreen.ShowWindow; TutorialWindow.CloseWindow
    // stops EscMode again (when it was opened to close by Esc) and sets DescriptionWindowBase.Data to null. Nobody presses
    // a key on a test copy, so it never closes.
    //
    // While the bot runs a run (BotRunning), each half second this closes an open tutorial window the way its close button
    // does and logs one line naming its page; if EscMode is still on afterwards with no Esc menu window shown, the mode is
    // stopped as the Esc menu's own OnHide does. Bot word: "tutorial-close" (any copy) does the same at once and says what
    // it found. Not yet run in the game.
    public partial class GameBridge
    {
        float _botTutorialNext;
        int _botTutorialsClosed;

        /// <summary>Every frame (Main.OnUpdate): while the test bot runs a run, close the game's tutorial windows.</summary>
        public void BotTutorialTick(float dt)
        {
            if (!BotRunningNow()) return;
            _botTutorialNext -= dt;
            if (_botTutorialNext > 0) return;
            _botTutorialNext = 0.5f;
            try
            {
                string closed = BotTutorialClose();
                if (closed != null) { _botTutorialsClosed++; Log("Co-op: test bot: " + closed + " (the bot closes the game's tutorial windows while it runs; " + _botTutorialsClosed + " so far)"); }
            }
            catch (Exception ex) { Once("bot-tutorial-close", "Co-op: test bot: a tutorial window could not be closed: " + ex.Message); }
            try
            {
                // Run 906b: EscMode left on with no tutorial window and no Esc menu the bot opened (src/Escwatch.cs).
                string why = _botEscWatch.Tick(0.5f, BotEscModeOn(), TutorialOpen(), BotOpenedWindow());
                if (why != null) Log("Co-op: test bot: " + why + "; " + BotEscStop() + " (" + _botEscWatch.Stopped + " so far)");
            }
            catch (Exception ex) { Once("bot-esc-watch", "Co-op: test bot: EscMode could not be stopped: " + ex.Message); }
        }

        readonly Escwatch _botEscWatch = new Escwatch();

        static bool BotRunningNow()
        {
            try { return BotRunning != null && BotRunning(); } catch (Exception) { return false; }
        }

#if !COOP_STUBS
        /// <summary>A full-screen tutorial window is open on this copy (it holds the game in EscMode).</summary>
        internal bool TutorialOpen()
        {
            try
            {
                Game game = Game.Instance;
                var dc = game != null && game.UI != null ? game.UI.DescriptionController : null;
                return dc != null && dc.TutorialFullScreen != null && dc.TutorialFullScreen.Data != null;
            }
            catch (Exception) { return false; }
        }

        /// <summary>Closes every open tutorial window; null when none was open, else what was closed.</summary>
        string BotTutorialClose()
        {
            Game game = Game.Instance;
            if (game == null || game.UI == null || !InGame) return null;
            var dc = game.UI.DescriptionController;
            if (dc == null) return null;
            var closed = new List<string>();
            foreach (var pair in new[] { new KeyValuePair<string, Kingmaker.UI.Tooltip.TutorialWindow>("full-screen", dc.TutorialFullScreen), new KeyValuePair<string, Kingmaker.UI.Tooltip.TutorialWindow>("small", dc.TutorialSmall) })
            {
                var win = pair.Value;
                if (win == null || win.Data == null) continue;
                string page = "";
                try
                {
                    var pages = win.Data.TutorialPage;
                    if (pages != null && pages.Length > 0 && pages[0] != null) page = " '" + pages[0].name + "'";
                }
                catch (Exception) { }
                win.CloseWindow();
                closed.Add(pair.Key + page);
            }
            if (closed.Count == 0) return null;
            bool escMenu = false;
            foreach (var m in UnityEngine.Resources.FindObjectsOfTypeAll<Kingmaker.UI.ServiceWindow.EscMenuWindow>())
                if (m != null && m.IsShow) { escMenu = true; break; }
            bool stopped = false;
            if (game.IsModeActive(GameModeType.EscMode) && !escMenu) { game.StopMode(GameModeType.EscMode); stopped = true; }
            return "closed the game's tutorial window" + (closed.Count > 1 ? "s " : " ") + string.Join(", ", closed.ToArray())
                + (stopped ? "; EscMode stopped" : "") + "; mode now " + game.CurrentMode;
        }

        bool BotOpenedWindow() { return _botFullScreenBox != null; }   // "fullscreen EscapeMenu" (n-standin, menu-pause)

        bool BotEscModeOn()
        {
            Game game = Game.Instance;
            return game != null && InGame && game.IsModeActive(GameModeType.EscMode);
        }

        /// <summary>Hides every shown Esc menu window and stops EscMode, as "esc-close" does; says what it did.</summary>
        string BotEscStop()
        {
            Game game = Game.Instance;
            int hidden = 0;
            foreach (var m in UnityEngine.Resources.FindObjectsOfTypeAll<Kingmaker.UI.ServiceWindow.EscMenuWindow>())
                if (m != null && m.IsShow) { m.Show(false); hidden++; }
            if (game.IsModeActive(GameModeType.EscMode)) game.StopMode(GameModeType.EscMode);
            return "Esc menu windows hidden " + hidden + ", EscMode stopped; mode now " + game.CurrentMode;
        }

        /// <summary>Bot word "tutorial-close" (any copy).</summary>
        string BottutorialAction(string[] w)
        {
            if (w.Length == 0 || w[0] != "tutorial-close") return null;
            if (!InGame) return "fail: not in a game";
            string closed = BotTutorialClose();
            return "ok: " + (closed ?? "no tutorial window was open; mode " + (Game.Instance != null ? Game.Instance.CurrentMode.ToString() : "none"));
        }
#else
        bool BotOpenedWindow() { return false; }
        bool BotEscModeOn() { return false; }
        string BotEscStop() { return ""; }
        internal bool TutorialOpen() { return false; }
        string BotTutorialClose() { return null; }
        string BottutorialAction(string[] w) { return null; }
#endif
    }
}
