using System;

namespace KingmakerCoop
{
    /// <summary>
    /// The pause relay reads the game back (review 2026-12-14, pattern E: a write the game refuses, read as the player's act).
    /// The game refuses a pause outside its default mode: a conversation, a cutscene, the world map, the kingdom screens
    /// ([IL] Game.DoStartMode; PR 1013 found it for the rejoin hold). The relay wrote the others' pause and recorded it as
    /// this copy's state without reading it back, so the next frame saw "not paused" and sent it as this player's unpause,
    /// and the host unpaused every copy. Now a pause the mod writes is "wanted" until the game shows it: while it is wanted
    /// and the game is not paused, that is not the player's unpause; the pause is written again once a second (it takes
    /// when the mode allows) and a line says so once. The want ends when the game shows the pause (later changes are the
    /// player's again) or when the mod writes an unpause. The same rule as Rejoinhold.WhyNotPaused. Game-free.
    /// </summary>
    public sealed class Pauseback
    {
        /// <summary>A refused pause is written again this often (seconds).</summary>
        public const double RetrySeconds = 1.0;

        bool _wanted, _said;
        double _since, _triedAt;

        /// <summary>Wanted pauses the game had not shown after Rejoinhold.PauseShowSeconds (each counted once).</summary>
        public int Refusals { get; private set; }

        /// <summary>A pause the mod wrote that the game does not show yet.</summary>
        public bool Pending(bool gamePaused) { return _wanted && !gamePaused; }

        /// <summary>The mod wrote this pause state to the game (the others', or the host's on arrival).</summary>
        public void Wrote(bool paused, double now)
        {
            _wanted = paused; _said = false; _since = now; _triedAt = now;
        }

        /// <summary>
        /// Every frame before this copy's pause is read as the player's: true when the game's "not paused" must not be read as
        /// the player's unpause. retry: write the pause again now. say: say once that the game would not pause.
        /// </summary>
        public bool Holds(bool gamePaused, double now, out bool retry, out bool say)
        {
            retry = false; say = false;
#if COOP_MUT
            if (Mut.On("pauseback_never")) return false;   // twin: a refused pause goes out as the player's unpause
#endif
            if (!_wanted) return false;
            if (gamePaused) { _wanted = false; return false; }   // shown: from now on a change is the player's
            if (now - _triedAt >= RetrySeconds) { retry = true; _triedAt = now; }
            if (!_said && now - _since >= Rejoinhold.PauseShowSeconds) { say = true; _said = true; Refusals++; }
            return true;
        }

        public void Reset() { _wanted = false; _said = false; Refusals = 0; }

        public const string RefusedLine = "Co-op: the game would not pause here (a conversation, a cutscene, the world map or the kingdom screens take no pause); the others' pause is tried again here and is not sent as an unpause";
    }
}
