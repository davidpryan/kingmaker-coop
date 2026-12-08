using System;

namespace KingmakerCoop
{
    /// <summary>
    /// Lesson 1 of docs/sync-lessons.md, game-free: state that is sent only when it changes needs a level-triggered
    /// backstop, or a copy that missed one change (a load, a late joiner, a third or fourth player arriving while the
    /// first two are already in) keeps the old value until the next change, which may never come. A Backstop says when
    /// to send the whole value again: at the first look, whenever the host's count of arrivals changed (a player came or
    /// came back), and every <see cref="Every"/> seconds. Used by toggles (src/Togglesync.cs) and the weapon set in hand
    /// (GameBridge.Players.cs); declared as Resent(...) in src/Topicdrift.cs.
    /// </summary>
    public sealed class Backstop
    {
        public readonly double Every;
        double _at = double.NegativeInfinity;
        int _arrivals;
        bool _started;
        public int Fired { get; private set; }
        /// <summary>False until the first look after construction or a <see cref="Reset"/>.</summary>
        public bool Started { get { return _started; } }

        public Backstop(double everySeconds) { Every = everySeconds; }

        /// <summary>True when the whole value should be sent again now (and then not again until the next reason).</summary>
        public bool Due(double now, int arrivals)
        {
#if COOP_MUT
            if (Mut.On("backstop_never") && _started) return false;   // twin: only the first look sends everything
#endif
            if (_started && arrivals == _arrivals && now - _at < Every && now >= _at) return false;
            _started = true; _arrivals = arrivals; _at = now; Fired++;
            return true;
        }

        /// <summary>A new session or a load: the next look sends everything.</summary>
        public void Reset() { _started = false; _at = double.NegativeInfinity; }
    }
}
