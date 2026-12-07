using System;
using System.Linq;
using Kingmaker;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    // Part of GameBridge: the "partywipe" part (gap 2 of 2026-12-07). Rules are game-free in src/Partywipe.cs.
    //
    // Prefix on GameOverController.Tick(), the game's own party-defeated check: on a welcomed joined copy with switch
    // "partywipe" (on by default) it does not run; the host's game decides, and a host game over reaches this copy
    // through "showgameover" (src/Showgameover.cs). While every character here is down and the host plays on, one line
    // (at most every 30 s) says this copy waits. Game members (2.1.7b): GameOverController.Tick() (the hooked method),
    // Player.Party (units), UnitEntityData.Descriptor.State.IsDead. The "all down" test is the guessed part: it counts
    // IsDead only, not other down states. Not run in the game (tests/scenarios/party-wipe.txt never ran).
    public partial class GameBridge
    {
#if !COOP_STUBS
        float _wipeNoticeAt = -1000f;

        /// <summary>Hook, prefix on GameOverController.Tick: false skips the game's own party-defeated check.</summary>
        public bool AllowGameOverCheck()
        {
            Partywipe.Check check = Partywipe.OwnCheck(Session != null && Session.Mode == SessionMode.Client && Session.Welcomed, FeatureSwitches.On(FeatureSwitches.PartyWipe),
                Session == null ? "" : Session.HostActivity);
            if (check == Partywipe.Check.Run) return true;
            if (check == Partywipe.Check.WaitForHost)
            {
                float now = UnityEngine.Time.realtimeSinceStartup;
                if (Partywipe.NoticeDue(check, EveryoneDownHere(), now - _wipeNoticeAt))
                {
                    _wipeNoticeAt = now;
                    Log(Partywipe.WaitLine());
                    FeedbackShow(Partywipe.WaitLine());
                }
            }
            return false;
        }

        static bool EveryoneDownHere()
        {
            Game game = Game.Instance;
            if (game == null || game.Player == null) return false;
            var party = game.Player.Party;
            return party != null && party.Count > 0 && party.All(u => u.Descriptor.State.IsDead);
        }
#else
        public bool AllowGameOverCheck() { return true; }
#endif
    }
}
