using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Switch "rejoinhold", free of game types: a joined player whose connection drops for a moment rejoins by itself
    /// and picks up from the host's state, with no loading screen. Two halves, one per side; the session parts are in
    /// src/Session.cs (Hold* on the joined copy, DropPause* on the host).
    ///
    /// Joined copy (any of N joined players, each on its own): a connection that is lost (not closed by a goodbye) while
    /// this copy was in the session starts a hold of <see cref="HoldSeconds"/>. During the hold the copy does not play
    /// alone: its game is paused as soon as it is in a game and not in a cutscene or conversation (a load that ends in
    /// the hold is paused when it ends), its orders and conversation answers are refused, and the reconnect is tried
    /// quickly (<see cref="TryAt"/>). Back in within the hold, the host's pause state replaces the hold's pause, the host
    /// compares state at once (same area: no save, as for any rejoin), and the snapshots move every unit to the host's
    /// state. A copy that played nothing alone has nothing to back up and nothing to replace. When the hold runs out the
    /// copy plays alone as before this switch (the game stays paused until the player unpauses it); the reconnect keeps
    /// going at the usual pace. The player unpausing during the hold ends it at once (their choice to play alone).
    ///
    /// Host: a player whose connection is lost (not a goodbye) in combat makes the host pause for up to
    /// <see cref="HostPauseSeconds"/>, through the ordinary pause path, so a fight does not run on without them. The pause
    /// ends when every player it waits for is back and in the game, when someone unpauses (their choice stands), or when
    /// the time runs out. A player who comes back into a loading screen hands the pause to the loading pause ("lanes")
    /// instead of an unpause. Not started in a cutscene or conversation, nor out of combat unless asked for.
    /// A link that dies silently (Steam: the host would notice only after PlayerLostSeconds) starts the same wait in a
    /// fight after <see cref="SilenceSeconds"/> of silence, without dropping the player; a word from them ends it, and a
    /// rejoin that replaces a silent connection the silence had not covered starts it too. A player's own pause during
    /// the wait takes the pause over (the end of the wait leaves it), and a new drop after an unpause pauses again.
    /// The host's own short stall needs nothing new: the session clock moves at most 1 s a frame, so no player is dropped
    /// for the host's own frozen frames, and a joined copy waits HostLostSeconds before it counts the host as gone.
    /// </summary>
    public static class Rejoinhold
    {
        /// <summary>Joined copy: how long a dropped copy holds (paused, no orders) while it reconnects.</summary>
        public const double HoldSeconds = 20;
        /// <summary>Host: the longest pause for a player who dropped in combat.</summary>
        public const double HostPauseSeconds = 20;
        /// <summary>Host, in a fight: silence from a player after which the drop wait starts without dropping them (review M7).</summary>
        public const double SilenceSeconds = 5;
        /// <summary>Joined copy, in the hold: the seconds after the drop at which the reconnects are tried; then every TryEverySeconds.</summary>
        public static readonly double[] TryTimes = { 0.5, 1.5, 3, 5, 8 };
        public const double TryEverySeconds = 4;

        /// <summary>When attempt <paramref name="attempt"/> (1 = the first) is due, in seconds after the drop.</summary>
        public static double TryAt(int attempt)
        {
            if (attempt < 1) attempt = 1;
            if (attempt <= TryTimes.Length) return TryTimes[attempt - 1];
            return TryTimes[TryTimes.Length - 1] + (attempt - TryTimes.Length) * TryEverySeconds;
        }

        /// <summary>Joined copy: whether a lost connection starts a hold.</summary>
        public static bool HoldWanted(bool switchOn, bool clean, bool wasJoined, bool canReconnect, double holdSeconds)
        {
            return switchOn && !clean && wasJoined && canReconnect && holdSeconds > 0;
        }

        /// <summary>Host: whether the pause for dropped players is to be taken now.</summary>
        public static bool PauseWanted(bool switchOn, bool combat, bool outOfCombatToo, bool inGame, bool paused, bool storyBusy)
        {
            return switchOn && (combat || outOfCombatToo) && inGame && !paused && !storyBusy;
        }

        /// <summary>Joined copy, in the hold: how long the game may take to show a pause the hold asked for (the game can start
        /// its Pause mode at its next tick, not at once) before the hold counts it as refused.</summary>
        public const double PauseShowSeconds = 1.0;
        /// <summary>Joined copy, in the hold: after a refused pause, the gap before the hold asks again.</summary>
        public const double PauseRetrySeconds = 2.0;

        public enum PauseGone { Wait, Refused, Unpaused }

        /// <summary>
        /// Joined copy, in the hold (PC rerun 2026-12-14 n-drop-map): the game is not paused although the hold paused it.
        /// Before, that was always "you unpaused", and the hold ended at once. On the world map the game never takes the
        /// pause: [IL 2.1.7b] Game.IsPaused = true starts GameModeType.Pause, and Game.DoStartMode refuses Pause unless the
        /// current mode is Default ("Preventing starting {0} over {1}"), so IsPaused stays false over GlobalMap. Only a pause
        /// the game showed and that then went away is the player's unpause; one it never showed is refused (or not shown yet).
        /// </summary>
        public static PauseGone WhyNotPaused(bool seenPaused, double sinceAsked)
        {
#if COOP_MUT
            if (Mut.On("rejoinhold_refused_is_unpause")) return PauseGone.Unpaused;   // twin: the 2026-12-14 world-map hold that ended in 0.0 s
#endif
            if (seenPaused) return PauseGone.Unpaused;
            return sinceAsked < PauseShowSeconds ? PauseGone.Wait : PauseGone.Refused;
        }

        /// <summary>Joined copy: the line said once when the game would not pause for the hold.</summary>
        public const string RefusedLine = "Co-op: rejoin hold: the game would not pause here (the world map takes no pause); holding without a pause, orders held";

        static string Secs(double s) { return ((int)Math.Ceiling(Math.Max(0, s))).ToString(CultureInfo.InvariantCulture); }

        /// <summary>Joined copy: the window line while holding.</summary>
        public static string HoldNotice(double left, int attempts, bool paused, bool storyBusy)
        {
            return "Lost the connection to the host; reconnecting (attempt " + Math.Max(1, attempts) + ", up to " + Secs(left) + " s more). "
                + (paused ? "The game is paused meanwhile" : storyBusy ? "The scene goes on; your answers wait" : "The game pauses as soon as it can")
                + " and your orders are held, so nothing you do here is lost to the host's state. Unpausing plays on alone.";
        }

        /// <summary>Joined copy: the window line when back within the hold.</summary>
        public static string ResumedNotice(double seconds, int attempts)
        {
            return "Back in the session after a short drop (" + Secs(seconds) + " s, " + attempts + " attempt" + (attempts == 1 ? "" : "s")
                + "). Your copy follows the host's state again; nothing was played alone, so nothing is reloaded unless the state check finds a story difference.";
        }

        /// <summary>Joined copy: the window line when the hold ends without the host.</summary>
        public static string EndedNotice(string why, bool stillPaused)
        {
            return "Reconnecting is taking longer (" + why + "): you play on alone now"
                + (stillPaused ? "; the game stays paused until you unpause it" : "")
                + ". Reconnecting goes on in the background.";
        }

        /// <summary>Host: the line while paused for dropped players.</summary>
        public static string PauseNotice(IList<string> names, double left)
        {
            string who = Names(names);
            return "Paused: " + who + " lost the connection; waiting up to " + Secs(left) + " s for " + (names.Count == 1 ? "them" : "them all") + " to reconnect";
        }

        public static string Names(IList<string> names)
        {
            if (names == null || names.Count == 0) return "a player";
            if (names.Count == 1) return names[0];
            return string.Join(", ", names.Take(names.Count - 1).ToArray()) + " and " + names[names.Count - 1];
        }
    }
}
