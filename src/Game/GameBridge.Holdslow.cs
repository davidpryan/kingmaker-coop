using System;
using Kingmaker;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    // Part of GameBridge: the "holdslow" part (issue #380). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // The game's hold-to-play key pair (key settings "UnpauseOn"/"UnpauseOff") sets Game.InvertPauseButtonPressed;
    // UnpauseController.Tick (modes Default and Pause) unpauses the game on a change of it (with a mouse controller)
    // and then, every tick, sets TimeController.PlayerTimeScale to 0.6 while it is set and to 1 otherwise. The pause
    // change reaches the other copies through the pause relay; the speed did not. Here this copy's key goes to the
    // session every frame (Session.NoteOwnHold, which tells the others), and a postfix on UnpauseController.Tick sets
    // the same slowed speed while another player holds the key (Session.HoldScale). On release the game's own next
    // tick puts 1 back. Opt-in switch "holdslow" (both copies).
    //
    // Game members used (2.1.7b member lists and the IL of UnpauseController.Tick and TimeController.Tick; nothing here
    // has run in the game): Game.InvertPauseButtonPressed (public field, bool), Game.TimeController (public field),
    // TimeController.PlayerTimeScale (public property, float, set by UnpauseController.Tick and read by
    // TimeController.Tick for Time.timeScale and the game clock), UnpauseController.Tick() (public, no parameters).
    public partial class GameBridge
    {
        void HoldslowTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline) return;
#if !COOP_STUBS
            Game game = Game.Instance;
            session.NoteOwnHold(InGame && game != null && game.InvertPauseButtonPressed || BotswitchesHoldKeyOn);   // the bot's "hold-key" stands in for the key
#endif
        }

        /// <summary>Postfix of UnpauseController.Tick: another player holds the hold-to-play key, so this copy runs slowed too.</summary>
        public static void HoldslowApply()
        {
            Session s = Main.Bridge == null ? null : Main.Bridge.Session;
            if (s == null) return;
            float scale = s.HoldScale;
            if (scale <= 0f) return;
#if !COOP_STUBS
            Game game = Game.Instance;
            if (game == null || game.TimeController == null || game.InvertPauseButtonPressed) return;   // this player's own hold: the game set it already
            if (game.TimeController.PlayerTimeScale != scale) game.TimeController.PlayerTimeScale = scale;
            HoldslowApplied++;
#endif
        }

        /// <summary>Ticks this copy ran slowed for another player's hold.</summary>
        public static int HoldslowApplied;
    }
}
