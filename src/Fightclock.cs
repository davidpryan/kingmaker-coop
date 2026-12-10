using System;
using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// Verify round 1 (2026-12-10, switch "fightclock"): a fight that starts right after the host's clock jumped
    /// (a camp attack after part of a rest, a world-map encounter after travel) left a joined copy's clock hours behind
    /// for the whole fight. The host's rest or journey moves its clock (RestController.TryRollRandomEncounter itself
    /// calls Game.AdvanceGameTime(TimePassedBeforeEncounter) [IL 2.1.7b]); the joined copy did not rest or travel, and
    /// the save that would bring the time cannot be made in a fight. The state check's in-place repair (RepairHours)
    /// refuses in a fight and outside ordinary play, and ClockJump covers at most an hour, so story.hours differed
    /// (seen: host 18.14, here 12.14 in camp-watch; 18.31 / 12.08 in ch1-thylacine-fork, still after the fight).
    ///
    /// The fix: the host's announcement of the fight (camp.units, map.encounter) carries its game time ("ticks"), and
    /// the joined copy sets its clock forward to it when it makes the fight's units, before its own fight starts.
    /// Forward only (a copy that is ahead is left to ClockBack and the state check), only when the gap is more than
    /// ClockFollow.MaxSeconds (less is the easing's), at most MaxHours, never in turn-based combat (the combat
    /// controller writes the clock there), and never across a kingdom day this copy has not had (the kingdom's day only
    /// runs from the host's save; the game layer answers that). The announced time is the host's when it sent; the
    /// seconds since are left to the easing. Game-free, so the tests run the same rule.
    /// </summary>
    public sealed class FightClock
    {
        public const double MinSeconds = ClockFollow.MaxSeconds;
        /// <summary>A rest is at most a day; a journey on the map a few. Past this, the host's save decides.</summary>
        public const double MaxHours = 72;
        /// <summary>The message key of the host's game time (TimeSpan ticks) in camp.units and map.encounter.</summary>
        public const string TicksKey = "ticks";

        long _hostTicks;
        string _area = "";
        bool _waiting;

        public int Steps { get; private set; }
        public int Refused { get; private set; }
        public double MovedHours { get; private set; }
        public string Last { get; private set; }

        public FightClock() { Last = ""; }

        public bool Waiting { get { return _waiting; } }
        public string Area { get { return _area; } }
        /// <summary>The held host time (ticks), for the game layer's kingdom-day test.</summary>
        public long HeldTicks { get { return _hostTicks; } }

        /// <summary>The host's time from a message's values, or -1 (none: an older host, or not readable).</summary>
        public static long ReadTicks(System.Collections.Generic.IDictionary<string, string> v)
        {
            string s; long t;
            if (v == null || !v.TryGetValue(TicksKey, out s) || !long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out t) || t <= 0) return -1;
            return t;
        }

        public static string WriteTicks(long ticks) { return ticks.ToString(CultureInfo.InvariantCulture); }

        /// <summary>Client: a fight in <paramref name="area"/> was announced with the host's time then. A newer one replaces it.</summary>
        public void Hold(long hostTicks, string area)
        {
            if (hostTicks <= 0) return;
            _hostTicks = hostTicks; _area = area ?? ""; _waiting = true;
        }

        public void Clear() { _waiting = false; }

        /// <summary>
        /// The ticks to add to this copy's clock now (0: nothing), when this copy is making the fight's units in
        /// <paramref name="areaHere"/>. The held time is used once: taken whether it steps or not, unless the area is
        /// not the fight's yet (then kept).
        /// </summary>
        /// <param name="turnBased">This copy is in turn-based combat (its clock is the combat controller's).</param>
        /// <param name="kingdomDayAhead">The host's time is past a kingdom day this copy has not had.</param>
        public long Take(string areaHere, long hereTicks, bool turnBased, bool kingdomDayAhead, out string why)
        {
            why = "";
            if (!_waiting) { why = "nothing held"; return 0; }
            if (_area != "" && areaHere != _area) { why = "not in the fight's area yet"; return 0; }
            _waiting = false;
            double gap = TimeSpan.FromTicks(_hostTicks - hereTicks).TotalSeconds;
            string gapText = (gap / 3600.0).ToString("0.00", CultureInfo.InvariantCulture) + " h";
            if (gap <= MinSeconds)
            {
                why = gap < -MinSeconds ? "this copy is ahead of the host's time (" + gapText + "); left to the step back and the state check" : "in step (the easing's)";
                Last = why;
                return 0;
            }
            if (gap > MaxHours * 3600.0) { why = "the host is " + gapText + " ahead, more than " + MaxHours + " h: left to the host's save"; Refused++; Last = why; return 0; }
            if (turnBased) { why = "turn-based combat here (its clock is the combat's)"; Refused++; Last = why; return 0; }
            if (kingdomDayAhead) { why = "the host's time is past a kingdom day this copy has not had: left to the host's save"; Refused++; Last = why; return 0; }
            Steps++; MovedHours += gap / 3600.0;
            Last = "set forward " + gapText;
            return _hostTicks - hereTicks;
        }

        public string Stats()
        {
            return "fight clock: steps " + Steps + " (" + MovedHours.ToString("0.00", CultureInfo.InvariantCulture) + " h), refused " + Refused
                + (_waiting ? ", one waiting" : "") + (Last != "" ? ", last: " + Last : "");
        }
    }
}
