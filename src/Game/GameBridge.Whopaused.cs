using System;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    // Part of GameBridge: the "whopaused" part (issue #35, the naming part). Game-facing code lives in src/Game/ and
    // src/Main.cs. When another player's pause or unpause reaches this copy (Session.PauseByNotice, game-free), one
    // line on screen says who, through the same path as the host's refusals (FeedbackShow: the game's own warning
    // line and the combat log). The game's own auto-pause is named as such (#217 step 2, GameBridge.Autopause.cs).
    public partial class GameBridge
    {
        int _whoPausedShown;

        void WhopausedTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline) { _whoPausedShown = 0; return; }
            int serial = session.PauseBySerial;
            if (serial == _whoPausedShown) return;
            if (serial < _whoPausedShown) { _whoPausedShown = serial; return; }   // a new session counts from 0 again
            _whoPausedShown = serial;
            if (session.PauseBySeconds > 2 || session.PauseByNotice == "") return;   // old news (a loading screen in between)
            FeedbackShow("Co-op: " + session.PauseByNotice, ScreenLines.Notice, "pause");   // #225: a newer pause line takes a waiting one's place
        }

        /// <summary>Bot: "expect-paused-by <name|none> [auto]" (the newest "Paused by"/"Unpaused by" line names that player;
        /// with "auto" it must be that player's auto-pause, #217).</summary>
        string WhopausedBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "expect-paused-by") return null;
            if (session == null || session.Mode == SessionMode.Offline) return "fail: no session";
            bool auto = w.Length > 2 && w[w.Length - 1] == "auto";   // #217: "expect-paused-by <name> auto" wants the auto-pause wording
            string want = w.Length > 1 ? string.Join(" ", w, 1, w.Length - 1 - (auto ? 1 : 0)) : "none";
            string now = session.PauseByNotice;
            if (want == "none") return now == "" ? "ok: nobody else paused" : "fail: " + now;
            bool isAuto = now.StartsWith("Paused by " + want + "'s auto-pause", StringComparison.Ordinal);
            if (auto) return isAuto ? "ok: " + now : "fail: newest is '" + now + "', not " + want + "'s auto-pause";
            return now.EndsWith(" by " + want, StringComparison.Ordinal) || isAuto ? "ok: " + now : "fail: newest is '" + now + "'";
        }
    }
}
