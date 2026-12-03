using System;

namespace KingmakerCoop
{
    /// <summary>
    /// Issue #426 (thread "time", switch "clockjump"): a joined copy whose game clock is far BEHIND the host's is set
    /// to the host's in one step. ClockFollow eases only within ClockFollow.MaxSeconds (a minute); the state check
    /// compares story.hours only to within an hour (Session.CloseEnough) and its in-place repair (RepairHours) starts
    /// above that. A gap between a minute and an hour (seen: 976-1053 s after a 927 s load while the host played on)
    /// was repaired by nothing. This rule fills exactly that hole:
    /// - forward only: a copy that is ahead is never stepped back (buffs and "time since" readers; see GameBridge.Time);
    /// - only between MinSeconds and MaxSeconds behind; above MaxSeconds story.hours differs and its repair moves the
    ///   clock (at most RepairMaxHours) or the host's save is loaded;
    /// - only after the gap has been seen for HoldSeconds in a row (the estimate is the median of several readings,
    ///   and this rules out a one-off reading just after a load), and at most once per GapSeconds;
    /// - the game layer calls it only in ordinary play, not paused, not in a fight, not in turn-based combat.
    /// The jump is the host's offset in full; the easing then takes care of what is left. Game-free, so the tests run
    /// the same rule.
    /// </summary>
    public sealed class ClockJump
    {
        public const double MinSeconds = ClockFollow.MaxSeconds, MaxSeconds = 3600, HoldSeconds = 5, GapSeconds = 30;

        double _farSince = double.NaN, _lastJump = double.NegativeInfinity;

        /// <summary>Why the last call did not jump ("" after a jump or when nothing was to do).</summary>
        public string Why { get; private set; }
        public int Jumps { get; private set; }
        public double Moved { get; private set; }

        public ClockJump() { Why = ""; }

        /// <summary>
        /// The bot's "clock-offset within &lt;behind&gt; [ahead &lt;ahead&gt;]" (#450): true when this copy's clock is at most
        /// <paramref name="behind"/> seconds behind the host's and at most <paramref name="ahead"/> ahead (offset: this
        /// copy minus the host, positive ahead). A joined copy may start a little ahead after a load (16.7 s was seen);
        /// the jump only ever moves a clock forward, and the easing brings it back slowly.
        /// </summary>
        public static bool OffsetWithin(double offset, double behind, double ahead)
        {
#if COOP_MUT
            if (Mut.On("clockjump_offset_ahead_ignored")) ahead = behind;
#endif
            return offset >= -behind && offset <= ahead;
        }

        /// <summary>An offset this rule acts on (a minute to an hour behind).</summary>
        public static bool Covers(double offset) { return offset < -MinSeconds && offset >= -MaxSeconds; }

        public void Reset() { _farSince = double.NaN; Why = ""; }

        /// <param name="now">A real-time clock, seconds.</param>
        /// <param name="known">The offset is known (enough fair readings).</param>
        /// <param name="offset">This copy's game clock minus the host's, seconds (negative: behind).</param>
        /// <param name="canStep">In ordinary play, not paused, no fight: the clock may be moved now.</param>
        /// <returns>Seconds to add to this copy's game clock now (0 or a positive value).</returns>
        public double Decide(double now, bool known, double offset, bool canStep)
        {
            Why = "";
            if (!known || double.IsNaN(offset) || double.IsInfinity(offset)) { _farSince = double.NaN; Why = "offset not known"; return 0; }
#if COOP_MUT
            if (Mut.On("clockjump_steps_back") && canStep && offset > MinSeconds && offset <= MaxSeconds) { Jumps++; Moved += -offset; return -offset; }
#endif
            if (!Covers(offset))
            {
                _farSince = double.NaN;
                if (offset < -MaxSeconds) Why = "more than " + MaxSeconds + " s behind: left to the state check (story.hours)";
                return 0;   // in step, eased, or ahead: not this rule's
            }
#if COOP_MUT
            if (Mut.On("clockjump_while_paused")) canStep = true;
#endif
            if (!canStep) { Why = "not now (paused, a fight or not in ordinary play)"; return 0; }
            if (double.IsNaN(_farSince)) _farSince = now;
#if COOP_MUT
            if (!Mut.On("clockjump_no_hold"))
#endif
            if (now - _farSince < HoldSeconds) { Why = "waiting to see the gap hold"; return 0; }
            if (now - _lastJump < GapSeconds) { Why = "jumped less than " + GapSeconds + " s ago"; return 0; }
            _lastJump = now; _farSince = double.NaN;
            Jumps++; Moved += -offset;
            return -offset;
        }
    }
}
