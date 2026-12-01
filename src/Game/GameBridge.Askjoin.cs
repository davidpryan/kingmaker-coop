using System;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    // Part of GameBridge: the "askjoin" part (issue #49). Game-facing code lives in src/Game/ and src/Main.cs. When a
    // player asks to join a public Steam lobby, the session (game-free, Session.JoinAskNotice) waits for the host's
    // answer in the mod window; this puts one line on the host's screen so a host with the window closed knows.
    public partial class GameBridge
    {
        int _joinAskShown;

        void AskjoinTick(Session session)
        {
            if (session == null || session.Mode != SessionMode.Host) { _joinAskShown = 0; return; }
            int serial = session.JoinAskSerial;
            if (serial == _joinAskShown) return;
            if (serial < _joinAskShown) { _joinAskShown = serial; return; }   // a new session counts from 0 again
            _joinAskShown = serial;
            if (session.JoinAskNotice != "") FeedbackShow("Co-op: " + session.JoinAskNotice, ScreenLines.Notice, "joinask");
        }
    }
}
