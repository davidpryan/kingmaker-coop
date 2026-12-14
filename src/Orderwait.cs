using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "orderwait", game-free part. PC rerun after PR 992 (attack-wait, 2026-12-14, bad-link lag): the joined
    /// player's Vyleen got an AI attack order at the second kobold the moment that kobold entered the area on the joined copy;
    /// the order reached the host at 22:07:53.094, and the host's copy of that kobold entered the host's area only at
    /// 53.130 (the game adds a spawned unit on its next unpaused tick). [IL 2.1.7b] UnitAttack.OnStart interrupts the command
    /// when TryStartNextAttack fails, and the host's Vyleen, whose own AI orders the host cancels (she belongs to the
    /// joined player), stood still for 12 s. The joined copy's Vyleen kept swinging; its swing waited 5 s for the host's
    /// dice, rolled its own, and every later result of hers was one occurrence behind (2 late host results).
    ///
    /// Now an order from another player whose target unit exists on this copy but is not in its area yet waits, up to
    /// <see cref="MaxSeconds"/>, until the target is in (<see cref="Step"/>); a newer order for the same unit replaces the
    /// waiting one (<see cref="Queue"/>). Applies on every copy that runs another player's order (the host for a joined
    /// player's order, each joined copy for the host's), so any number of players.
    /// Game part: src/Game/GameBridge.Orderwait.cs.
    /// </summary>
    public static class OrderWait
    {
        /// <summary>The longest an order waits for its target to enter the area; then it runs as it is (as before).</summary>
        public const double MaxSeconds = 3.0;

        public enum Act { Run, Wait }

        /// <summary>
        /// What to do with an order now: <paramref name="hasTarget"/> it names a target unit, <paramref name="targetFound"/>
        /// that unit exists on this copy, <paramref name="targetInGame"/> it is in this copy's area, <paramref name="waited"/>
        /// seconds since the order came.
        /// </summary>
        public static Act Step(bool hasTarget, bool targetFound, bool targetInGame, double waited)
        {
            if (!hasTarget || !targetFound || targetInGame) return Act.Run;
            return waited >= MaxSeconds ? Act.Run : Act.Wait;
        }

        /// <summary>The waiting orders, at most one per unit (the newest).</summary>
        public sealed class Queue<T>
        {
            sealed class Entry { public string Unit; public T Order; public double Since; }
            readonly List<Entry> _list = new List<Entry>();

            public int Count { get { return _list.Count; } }
            /// <summary>Orders put to wait, replaced by a newer one, and let go (target in, or the wait ran out).</summary>
            public int Waited, Replaced, Released, TimedOut;

            /// <summary>Puts an order to wait; one already waiting for the same unit is dropped.</summary>
            public void Add(string unit, T order, double now)
            {
                if (Forget(unit)) Replaced++;
                _list.Add(new Entry { Unit = unit, Order = order, Since = now });
                Waited++;
            }

            /// <summary>Drops the order waiting for this unit (a newer order for it ran at once). True when there was one.</summary>
            public bool Forget(string unit)
            {
                int i = _list.FindIndex(e => e.Unit == unit);
                if (i < 0) return false;
                _list.RemoveAt(i);
                return true;
            }

            /// <summary>
            /// The orders to run now, in the order they came: <paramref name="ready"/> says whether an order's target is in
            /// (or gone); an order is let go when it is ready or has waited <see cref="MaxSeconds"/>.
            /// </summary>
            public List<T> Due(double now, Func<T, bool> ready)
            {
                var due = new List<T>();
                for (int i = 0; i < _list.Count; i++)
                {
                    Entry e = _list[i];
                    bool isReady = ready(e.Order);
                    if (!isReady && now - e.Since < MaxSeconds) continue;
                    if (isReady) Released++; else TimedOut++;
                    due.Add(e.Order);
                    _list.RemoveAt(i--);
                }
                return due;
            }

            public void Clear() { _list.Clear(); }

            public string Report() { return "waited " + Waited + " replaced " + Replaced + " released " + Released + " timedOut " + TimedOut + " waiting " + Count; }
        }
    }
}
