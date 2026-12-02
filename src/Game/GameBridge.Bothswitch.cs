using System;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    // Part of GameBridge: the "bothswitch" part (#394). Game-facing code lives in src/Game/ and src/Main.cs. The session
    // (game-free) compares the opt-in switches that need both copies with the other copies' and keeps the newest
    // difference in Session.SwitchNotice; this puts it on screen once, so a player with the mod window closed knows.
    public partial class GameBridge
    {
        int _switchNoticeShown;

        void BothswitchTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline) { _switchNoticeShown = 0; return; }
            int serial = session.SwitchNoticeSerial;
            if (serial == _switchNoticeShown) return;
            if (serial < _switchNoticeShown) { _switchNoticeShown = serial; return; }   // a new session counts from 0 again
            _switchNoticeShown = serial;
            if (session.SwitchNotice != "") FeedbackShow("Co-op: " + session.SwitchNotice, ScreenLines.Notice, "bothswitch");
        }
    }
}
