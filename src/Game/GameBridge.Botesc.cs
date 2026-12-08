using System;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.GameModes;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the bot word "esc-close" (test bot only; nothing here runs for players).
    //
    // Seen on the owner's PC (2026-12-08, build-dlc3-endless from PR 775): after the new game from the Endless preset the
    // fixture save was refused with "the game cannot be saved now (... game mode EscMode ...)": the game's Esc menu was
    // open. The game's own way out of it [IL, 2.1.7b]: EscMenuWindow.OnHide() calls Game.StopMode(EscMode); a window is
    // hidden by UIWindow.Show(false) (OnHotKeyEscPressed does Show(!IsShow)). This word hides every open EscMenuWindow
    // that way and, if the mode is still on (no window found), stops the mode itself.
    //   esc-close   (any copy) "ok: ..." when EscMode is not active afterwards; "fail: ..." when it still is.
    public partial class GameBridge
    {
#if !COOP_STUBS
        string BotescAction(string[] w)
        {
            if (w.Length == 0 || w[0] != "esc-close") return null;
            Game game = Game.Instance;
            if (game == null) return "fail: no game";
            bool was = game.IsModeActive(GameModeType.EscMode);
            int hidden = 0;
            foreach (var win in UnityEngine.Resources.FindObjectsOfTypeAll<Kingmaker.UI.ServiceWindow.EscMenuWindow>())
            {
                if (win == null || !win.IsShow) continue;
                try { win.Show(false); hidden++; } catch (Exception ex) { Log("Co-op: test bot: esc-close could not hide the Esc menu: " + ex.Message); }
            }
            bool stopped = false;
            if (game.IsModeActive(GameModeType.EscMode)) { game.StopMode(GameModeType.EscMode); stopped = true; }
            bool still = game.IsModeActive(GameModeType.EscMode);
            string what = "Esc menu " + (was ? "was open" : "was not open") + ", windows hidden " + hidden + (stopped ? ", mode stopped directly" : "") + ", mode now " + game.CurrentMode;
            return still ? "fail: " + what + " (EscMode is still active)" : "ok: " + what;
        }
#else
        string BotescAction(string[] w) { return null; }
#endif
    }
}
