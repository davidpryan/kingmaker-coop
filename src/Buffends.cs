using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    // Issue #324 item 1 (switch "buffends", opt-in, joined copy only): a buff that both the host and this copy have
    // ends when the host's ends (game-free half).
    //
    // MatchBuffs matches buffs by blueprint only. A buff each copy cast itself (a party spell runs on every copy;
    // a host's enemy cast is replayed here) has each copy's own duration: rolled dice (2d4 rounds) and the moment it
    // landed. When the joined copy's ends first, the buff is removed here (its end actions run here), and the next
    // correction adds it again with the caster set to the target (#324 item 1); when the host's ends first, this copy
    // keeps it until two corrections remove it. Either way the buff flickers and its remove actions run on this copy
    // only. With the switch on, a joined copy sets the end of such a buff to the host's (Buff.RemoveAfterDelay with the
    // host's seconds left, the game's own public way to set an end) once the two have differed by more than a round
    // in two corrections in a row. Permanent buffs (no end on either side) and buffs only one side has are left to
    // MatchBuffs as before. Nothing is sent: the host's seconds left are already in every snapshot (BuffSnapshot).
    //
    // How it maps onto the host-decisions channel (docs/design/host-decisions.md, #433, step 1 not merged yet): a
    // buff's end is a host value the joined copy already receives with each correction, not a new roll to wait for.
    // When the channel lands, this stays as the joined copy's apply step; the channel's counters can count its sets.
    public sealed class Buffends
    {
        /// <summary>A difference up to this many seconds is left alone: one round, more than a snapshot's lag.</summary>
        public const double ToleranceSeconds = 6.0;
        /// <summary>The second sighting must come within this many seconds of the first to count as "in a row".</summary>
        public const double RowSeconds = 2.0;
        /// <summary>After setting a buff's end, leave that buff alone this long.</summary>
        public const double QuietSeconds = 6.0;

        readonly Dictionary<string, double> _seen = new Dictionary<string, double>();
        readonly Dictionary<string, double> _setAt = new Dictionary<string, double>();
        public int Sets { get; private set; }

        /// <summary>
        /// Whether the two ends differ enough to be set: both timed (not negative) and further apart than the tolerance.
        /// </summary>
        public static bool Differs(double hostSecondsLeft, double hereSecondsLeft, bool herePermanent)
        {
            if (herePermanent || hostSecondsLeft < 0 || hereSecondsLeft < 0) return false;
            if (double.IsNaN(hostSecondsLeft) || double.IsNaN(hereSecondsLeft) || double.IsInfinity(hostSecondsLeft) || double.IsInfinity(hereSecondsLeft)) return false;
            return Math.Abs(hostSecondsLeft - hereSecondsLeft) > ToleranceSeconds;
        }

        /// <summary>
        /// One correction's look at one buff (key: unit id and buff guid). True when this copy should set the buff's
        /// end to the host's now: it differed in this correction and in the one before (within RowSeconds), and the
        /// buff was not set in the last QuietSeconds. Counts the set.
        /// </summary>
        public bool ShouldSet(string key, double hostSecondsLeft, double hereSecondsLeft, bool herePermanent, double now)
        {
            if (key == null) return false;
            if (!Differs(hostSecondsLeft, hereSecondsLeft, herePermanent)) { _seen.Remove(key); return false; }
            double set;
            if (_setAt.TryGetValue(key, out set) && now - set < QuietSeconds && now >= set) return false;
            double first;
            if (!_seen.TryGetValue(key, out first) || now - first > RowSeconds || now < first) { _seen[key] = now; return false; }
            _seen.Remove(key);
            _setAt[key] = now;
            Sets++;
            return true;
        }

        /// <summary>The seconds to hand to the game: the host's, at least one (the game ends a buff at zero at once).</summary>
        public static double SecondsToSet(double hostSecondsLeft) { return Math.Max(1.0, hostSecondsLeft); }

        /// <summary>A new area or session: forget everything.</summary>
        public void Reset() { _seen.Clear(); _setAt.Clear(); }

        /// <summary>Keeps the tables small: drops entries older than a minute.</summary>
        public void Trim(double now)
        {
            if (_seen.Count + _setAt.Count < 256) return;
            foreach (string k in new List<string>(_seen.Keys)) if (now - _seen[k] > 60 || now < _seen[k]) _seen.Remove(k);
            foreach (string k in new List<string>(_setAt.Keys)) if (now - _setAt[k] > 60 || now < _setAt[k]) _setAt.Remove(k);
        }
    }
}
