using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The swing hold (src/Game/GameBridge.Attackwait.cs) belongs to the switch "attackwait" (see OwnerPart).</summary>
        static readonly OwnerPart AttackwaitOwners = new OwnerPart(FeatureSwitches.AttackWait, "src/Attackwait.cs")
            .Patches("AttackWaitPrefix")
            .Files("GameBridge.Attackwait.cs");
    }

    /// <summary>
    /// Switch "attackwait", game-free part. The problem (first Windows run, 2026-12-08): player 2's copy swings with its
    /// own character at the moment the animation lands, and the host runs the same swing one trip later, so the host's
    /// dice (src/Attackroll.cs, decision channel domain "attack") were never there when player 2's copy needed them.
    /// It rolled its own, the host's result came afterwards ("host 20=17|hit, here 20=9|hit: dropped"), and the state
    /// check then corrected hit points, experience and kills, which showed as flicker and drift.
    ///
    /// The fix: the swing waits. A joined copy does not let an attack command act (the game's UnitCommand.Tick calls
    /// OnAction, which makes the RuleAttackWithWeapon and with it the RuleAttackRoll) until the host's result for that
    /// attacker and target is in the decision store, for at most <see cref="MaxSeconds"/> of real time. The attack roll
    /// then asks the store as before and finds the result at once, replays the host's dice, and every outcome of the
    /// swing (log line, floating text, damage rolled here, on-hit effects) follows the host's dice. After the wait the
    /// swing goes on and rolls its own, as before, and the host's late result is compared and dropped (counted).
    /// The animation keeps playing while the act waits, so the cost is one round trip between the swing landing and its
    /// result showing, not a delay to the order.
    /// Only the hold is here; it asks nothing from the store but <see cref="DecisionStore.Ready"/>, which consumes nothing.
    /// </summary>
    public sealed class AttackWait
    {
        /// <summary>The longest a swing waits. The host sends a skip after 1.0 s for a result that did not fit its frame (Decisions.MaxDelaySeconds); this leaves room for that skip to arrive.</summary>
        public const double MaxSeconds = 1.5;

        /// <summary>Swings held at least one frame, swings let go because the host's result came, swings let go after the wait ran out, frames held, the longest wait that ended with the result.</summary>
        public int Swings, Released, TimedOut, Frames;
        public double LongestSeconds;

        readonly Dictionary<object, double> _since = new Dictionary<object, double>();

        /// <summary>The swings waiting now.</summary>
        public int Waiting { get { return _since.Count; } }

        /// <summary>
        /// Asked each frame a swing is about to act. <paramref name="swing"/> names the command, <paramref name="ready"/>
        /// whether the host's result is here (DecisionStore.Ready), <paramref name="now"/> real seconds. True: do not act
        /// this frame. False: act now (the result is here, the wait ran out, or nothing needed waiting).
        /// </summary>
        public bool Hold(object swing, bool ready, double now)
        {
            if (swing == null) return false;
            double since;
            bool known = _since.TryGetValue(swing, out since);
            if (known && (now < since || now - since > MaxSeconds * 4)) { _since.Remove(swing); known = false; }   // a clock that went back, or a swing whose entry was left behind
            if (ready)
            {
                if (known)
                {
                    _since.Remove(swing); Released++;
                    if (now - since > LongestSeconds) LongestSeconds = now - since;
                }
                return false;
            }
            if (!known) { Prune(now); _since[swing] = now; since = now; Swings++; }
            if (now - since >= MaxSeconds) { _since.Remove(swing); TimedOut++; return false; }
            Frames++;
            return true;
        }

        /// <summary>A swing that stopped asking (interrupted, target gone) leaves an entry; the old ones go.</summary>
        void Prune(double now)
        {
            if (_since.Count < 16) return;
            List<object> old = null;
            foreach (var kv in _since) if (now - kv.Value > MaxSeconds * 4 || now < kv.Value) (old ?? (old = new List<object>())).Add(kv.Key);
            if (old != null) foreach (object o in old) _since.Remove(o);
            if (_since.Count >= 64) _since.Clear();
        }

        public void Clear() { _since.Clear(); }

        public string Report()
        {
            return "swings held " + Swings + " released " + Released + " timedOut " + TimedOut + " frames " + Frames + " longest "
                + LongestSeconds.ToString("0.00", CultureInfo.InvariantCulture) + " s waiting " + Waiting;
        }
    }
}
