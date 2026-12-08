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
    ///
    /// Blueprint scan S3 (switch "clockback"): the same rule made with <c>back: true</c> handles a copy that is a minute to
    /// an hour AHEAD (a <c>TimeSkip</c> in a conversation or a book page that ran on this copy only): it is set back to the
    /// host's in one step, after <see cref="BackHoldSeconds"/> (longer than the forward hold, so the host's own run of the
    /// same skip, a moment later, can arrive first). Further ahead than an hour, story.hours differs and the host's save is
    /// loaded (RepairHours never steps back). Why one step back is safe on a joined copy: buff ends are absolute
    /// (EndTime), so the buffs this copy had before the skip get back exactly the host's time left; a buff added while
    /// ahead lasts longer here, and the host's buff list and "buffends" correct it within two corrections; a lingering
    /// area made while ahead outlives the host's by the step, and "areafollow" ends it as a stray once the host's ends.
    /// What stays this copy's own for up to the step: per-buff ticks (Buff.NextTickTime) and the fatigue timer
    /// (UnitPartWeariness), whose outcomes (damage, healing, fatigue buffs) are the host's on a joined copy anyway.
    /// </summary>
    public sealed class ClockJump
    {
        public const double MinSeconds = ClockFollow.MaxSeconds, MaxSeconds = 3600, HoldSeconds = 5, GapSeconds = 30, BackHoldSeconds = 10;

        /// <summary>True: this rule steps a clock that is ahead back (switch "clockback"); false: forward only (#426).</summary>
        public readonly bool Back;

        double _farSince = double.NaN, _lastJump = double.NegativeInfinity;

        /// <summary>Why the last call did not jump ("" after a jump or when nothing was to do).</summary>
        public string Why { get; private set; }
        public int Jumps { get; private set; }
        public double Moved { get; private set; }

        public ClockJump() : this(false) { }
        public ClockJump(bool back) { Back = back; Why = ""; }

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

        /// <summary>An offset the back rule acts on (a minute to an hour ahead).</summary>
        public static bool CoversAhead(double offset) { return offset > MinSeconds && offset <= MaxSeconds; }

        bool Mine(double offset) { return Back ? CoversAhead(offset) : Covers(offset); }

        public void Reset() { _farSince = double.NaN; Why = ""; }

        /// <param name="now">A real-time clock, seconds.</param>
        /// <param name="known">The offset is known (enough fair readings).</param>
        /// <param name="offset">This copy's game clock minus the host's, seconds (negative: behind).</param>
        /// <param name="canStep">In ordinary play, not paused, no fight: the clock may be moved now.</param>
        /// <returns>Seconds to add to this copy's game clock now (0, or the whole gap: positive forward, negative with Back).</returns>
        public double Decide(double now, bool known, double offset, bool canStep)
        {
            Why = "";
            if (!known || double.IsNaN(offset) || double.IsInfinity(offset)) { _farSince = double.NaN; Why = "offset not known"; return 0; }
#if COOP_MUT
            if (!Back && Mut.On("clockjump_steps_back") && canStep && offset > MinSeconds && offset <= MaxSeconds) { Jumps++; Moved += -offset; return -offset; }
#endif
            if (!Mine(offset))
            {
                _farSince = double.NaN;
                if (!Back && offset < -MaxSeconds) Why = "more than " + MaxSeconds + " s behind: left to the state check (story.hours)";
                if (Back && offset > MaxSeconds) Why = "more than " + MaxSeconds + " s ahead: left to the state check (story.hours: the host's save)";
                return 0;   // in step, eased, or the other direction: not this rule's
            }
#if COOP_MUT
            if (Mut.On("clockjump_while_paused")) canStep = true;
#endif
            if (!canStep) { Why = "not now (paused, a fight or not in ordinary play)"; return 0; }
            if (double.IsNaN(_farSince)) _farSince = now;
#if COOP_MUT
            if (!Mut.On("clockjump_no_hold"))
#endif
            if (now - _farSince < (Back ? BackHoldSeconds : HoldSeconds)) { Why = "waiting to see the gap hold"; return 0; }
            if (now - _lastJump < GapSeconds) { Why = "jumped less than " + GapSeconds + " s ago"; return 0; }
            _lastJump = now; _farSince = double.NaN;
            Jumps++; Moved += -offset;
            return -offset;
        }
    }
}
