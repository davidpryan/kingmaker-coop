using System;
#if !COOP_STUBS
using Kingmaker;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: Iron Man games (src/Ironman.cs). Never run in the game. Game member: Player.UISettings.IronManMode (PlayerUISettings, read as a bool).
    public partial class GameBridge
    {
        double _ironmanAt;
        bool _ironmanSaid;

#if !COOP_STUBS
        void IronmanTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline || session.Warnings == null) { _ironmanSaid = false; return; }
            double now = UnityEngine.Time.realtimeSinceStartup;
            if (now - _ironmanAt < 5) return;
            _ironmanAt = now;
            if (!InGame || Game.Instance.Player == null) return;
            string w = Ironman.Warning(Game.Instance.Player.UISettings.IronManMode);
            if (w == null) { _ironmanSaid = false; session.Warnings.Remove(Ironman.Text); return; }
            if (_ironmanSaid || session.Warnings.Contains(w)) return;
            _ironmanSaid = true;
            session.Warnings.Add(w);
            Log("Co-op: " + w);
        }
#else
        void IronmanTick(Session session) { }
#endif
    }
}
