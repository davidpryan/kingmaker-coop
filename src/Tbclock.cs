using System;

namespace KingmakerCoop
{
    /// <summary>
    /// Nightly run 2026-12-13, turns-4 (table of four): after "H tb-set on" mid-fight every joined copy's game clock read
    /// 0.00 h against the host's 12.14 h (state check story.hours, three checks in a row; 0.01 h a minute later). Part of the
    /// "turns" feature (switch: the same as TbstartRule's, GameBridge.FollowHostTurns). Game-free; the game side is
    /// TurnsStartTick in src/Game/GameBridge.Turns.cs.
    ///
    /// How the game keeps time in turn-based combat [IL, Assembly-CSharp 2.1.7b]:
    ///   - TimeController.Tick calls CombatController.TickTime whenever CombatController.IsInTurnBasedCombat() is true, in any
    ///     mode. IsInTurnBasedCombat is only Player.IsInCombat and the turn-based setting on and the mode not a cutscene: it
    ///     does not ask whether the controller set the fight up.
    ///   - TickTime writes Player.GameTime = m_StartTime + TimeSinceStart (private TimeSpan field, public float property).
    ///   - m_StartTime is written in one place only: CombatController.Clear(), as Player.GameTime, called from
    ///     HandleCombatStart (and HandleCombatEnd).
    /// So on a copy where the setting came on mid-fight and HandleCombatStart did not run (src/Tbstart.cs: seen on a joined
    /// copy in q931x001), TickTime writes the clock from an m_StartTime that is the controller's default (zero) or the
    /// start of an older fight. When TbstartRule then runs the game's own set-up, Clear() takes that already wrong clock as
    /// the new start, and the copy keeps it for the whole fight: 0.00 h in turns-4. GUESSED: that the joined copies of
    /// turns-4 missed HandleCombatStart (their logs were not brought back); the numbers fit nothing else in TickTime.
    ///
    /// The rule: remember the clock while this copy is not in turn-based combat. In turn-based combat, a fight start
    /// (m_StartTime) earlier than that clock by more than SlackSeconds cannot be right (a fight starts after the last moment
    /// before it): put the start at the remembered clock, so TickTime's next write gives the clock back. Forgotten when the
    /// game is left or loaded (a loaded save has its own clock).
    /// </summary>
    public sealed class TbclockRule
    {
        public const double SlackSeconds = 1.0;

        long _outside;
        bool _known;

        public int Fixes { get; private set; }
        public bool Known { get { return _known; } }
        public long Outside { get { return _outside; } }

        /// <summary>A load or leaving the game: the remembered clock no longer belongs to this game.</summary>
        public void Forget() { _known = false; _outside = 0; }

        /// <summary>
        /// Once a frame. <paramref name="clockTicks"/>: Player.GameTime; <paramref name="startTicks"/>: the controller's
        /// m_StartTime (read only in turn-based combat). Returns the start to write, or null to leave it.
        /// </summary>
        public long? Tick(bool switchOn, bool inGame, bool inTurnBasedCombat, long clockTicks, long startTicks)
        {
            if (!inGame) { Forget(); return null; }
            if (!inTurnBasedCombat) { _outside = clockTicks; _known = true; return null; }
            if (!switchOn || !_known) return null;
#if COOP_MUT
            if (Mut.On("tbclock_never")) return null;
#endif
            if (startTicks + TimeSpan.FromSeconds(SlackSeconds).Ticks >= _outside) return null;
            Fixes++;
            return _outside;
        }

        /// <summary>The log line for a fix (after "Co-op: ").</summary>
        public static string Line(long startTicks, long clockTicks, long newStartTicks)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return "turn-based fight here started from a wrong clock (start " + TimeSpan.FromTicks(startTicks).TotalHours.ToString("0.00", inv)
                + " h, clock " + TimeSpan.FromTicks(clockTicks).TotalHours.ToString("0.00", inv) + " h); its start set to the clock before the fight, "
                + TimeSpan.FromTicks(newStartTicks).TotalHours.ToString("0.00", inv) + " h (the game's set-up had not run here)";
        }
    }
}
