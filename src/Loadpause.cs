// C6 of docs/risks/n-player-edge-cases.md: who the host pauses for while a player loads, and for how long, with three
// or four players. Owner's call (2026-12-08):
// - a player at the main menu who has not been sent a save is not loading: a newcomer whose save the host cannot make
//   yet (a fight) no longer pauses everyone else while they wait. Only a player who has been sent a save (one on its
//   way or being loaded) or who has been in the game on this connection (an area change) counts as loading;
// - with two or more other joined players in the game, the pause is let go at the fixed floor, not at the scaled limit
//   (#397: up to twice the slowest player's longest load): two or three people should not sit paused for 20 minutes
//   behind one slow loader. With one joiner (or one other in the game) the scaled limit stays as it was.
// Game-free; the keep-alive's "ingame" flag and the host's save state come from Session.

namespace KingmakerCoop
{
    public static class Loadpause
    {
        /// <summary>From this many joined players in the game (besides the loaders), the pause ends at the floor.</summary>
        public const int FloorFromInGame = 2;

        /// <summary>Whether a joined player counts as loading for the pause: their keep-alive says they are out of the
        /// game, and either a save was sent to them or they were in the game earlier on this connection.</summary>
        public static bool CountsAsLoading(bool saysOutOfGame, bool sentSave, bool wasInGame)
        {
            if (!saysOutOfGame) return false;
#if COOP_MUT
            if (Mut.On("loadpause_menu_counts")) return true;   // twin: a newcomer at the menu with no save pauses everyone
#endif
            return sentSave || wasInGame;
        }

        /// <summary>The time after which the loading pause is let go: the floor once two or more joined players are in
        /// the game, the scaled limit otherwise.</summary>
        public static double MaxSeconds(double floor, double scaled, int joinedInGame)
        {
#if COOP_MUT
            if (Mut.On("loadpause_always_scaled")) return scaled;   // twin: one slow loader holds everyone up to 2x their load
#endif
            return joinedInGame >= FloorFromInGame ? floor : scaled;
        }
    }
}
