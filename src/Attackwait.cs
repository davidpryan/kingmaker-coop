using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The swing hold (src/Game/GameBridge.Attackwait.cs) belongs to the switch "attackwait" (see OwnerPart).</summary>
        static readonly OwnerPart AttackwaitOwners = new OwnerPart(FeatureSwitches.AttackWait, "src/Attackwait.cs")
            .Patches("AttackWaitPrefix", "SpellAttackWaitPrefix")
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
    ///
    /// Second review pass, M5: a swing this copy made and the host never ran (the order was cancelled there) left this
    /// copy one ahead for that attacker and target for good: every later swing waited for a result that was the host's
    /// next swing, timed out, rolled its own, and the host's dice came late and were dropped. The store's drift rule is
    /// now on for the attack domain (<see cref="DriftRun"/> late results in a row that differ, Session.DecideReset), in
    /// its waiting form (DecisionStore.SetDrift): the swing waiting now takes the late result, and the pair is back in
    /// step from then on. And the wait grows with the link (<see cref="Limit"/>, set from Session.LagAllowance), so a
    /// slow link does not time out swings, which is also what keeps the drift rule from firing there. Left open: a
    /// slow link whose host results still come after the wait <see cref="DriftRun"/> times in a row, with the next
    /// swing already waiting, would put the copy one behind (the copy cannot tell that from one ahead).
    /// The other way round (a swing only the host made, an attack of opportunity) still uses the host's previous dice.
    /// </summary>
    public sealed class AttackWait
    {
        /// <summary>The wait of a bare <see cref="AttackWait"/> (<see cref="Limit"/> before the game part sets it from <see cref="LimitFor"/>). The host sends a skip after 1.0 s for a result that did not fit its frame (Decisions.MaxDelaySeconds); this leaves room for that skip to arrive.</summary>
        public const double MaxSeconds = 1.5;
        /// <summary>The wait grows with the round trip up to this (Session.LagAllowance(base, 2, MaxLimitSeconds)).</summary>
        public const double MaxLimitSeconds = 5;
        /// <summary>
        /// The base wait the game part uses (<see cref="LimitFor"/>) for a swing of a character another player owns (the host's,
        /// or a third player's), and for one this copy's player owns. PC run q930005 (attack-wait, 2026-12-10, one PC, round
        /// trip about 0 ms): swings of the host's characters whose result was not here yet got it within 1.4 s, except the
        /// first of the fight (2.8 s); the joined player's own character's swings got theirs 3.1-3.6 s after they swung, every
        /// time. Its order goes to the host first and the host's character only then starts it, so the host's dice for it are
        /// later by the order's trip plus the time the host's character takes from standing to the blow. With the 1.5 s wait
        /// all four timed out, rolled their own dice, and the host's results came late and were dropped.
        /// </summary>
        public const double BaseSeconds = 3.0, OwnBaseSeconds = 4.0;

        /// <summary>
        /// The wait for one swing. A character another player owns: <see cref="OthersSeconds"/>. This copy's player's own:
        /// <see cref="OwnBaseSeconds"/>, grown
        /// with the round trip (Session.HostWait, up to <see cref="MaxLimitSeconds"/>) and with the host's measured delay
        /// (HostLag.WaitFor over every result, and HostLag.WaitForLate over the results that were not here when asked; up to
        /// HostLag.MaxWaitSeconds).
        /// </summary>
        public static double LimitFor(Session session, bool ownAttacker)
        {
            if (!ownAttacker) return OthersSeconds;
            double b = BaseFor(ownAttacker);
            if (session == null) return b;
            return LimitOf(session.HostWait(Attackroll.Domain, b, MaxLimitSeconds), session.DecideStore == null ? null : session.DecideStore.Lag, b);
        }

        /// <summary>
        /// The wait for a swing of a character this copy's player does not own (the host's, a third player's, the host's AI
        /// units). PC rerun (attack-wait, 2026-12-13, bad-link lag, normal frame rate): the host's Dog got its order at host
        /// 96.45 s and swung at 101.59 s (5.1 s, walking from the kobold that had just died); this copy got the same order
        /// 0.6 s later and its Dog reached the target first, timed out after 4.2 s, rolled its own (miss), and the host's hit
        /// came 1.8 s later and was dropped. Such a swing is never this player's to time: its owner's copy decides when it
        /// lands, and if that copy gives up the swing its next order replaces this command (nothing rolled here). So the
        /// wait is long; it ends early only when the result is here. Kept finite for a lost message or a host that stalled.
        /// </summary>
        public const double OthersSeconds = 10.0;

        public static double BaseFor(bool ownAttacker) { return ownAttacker ? OwnBaseSeconds : BaseSeconds; }

        /// <summary>The game-free part of <see cref="LimitFor"/>: the session's wait (<paramref name="hostWait"/>) or the late results' wait, whichever is longer.</summary>
        public static double LimitOf(double hostWait, HostLag lag, double baseSeconds)
        {
            if (lag == null) return hostWait;
            return System.Math.Max(hostWait, lag.WaitForLate(Attackroll.Domain, baseSeconds, HostLag.MaxWaitSeconds));
        }

        /// <summary>
        /// Whether the game's UnitCommand.Tick acts this tick ([IL 2.1.7b]: it calls OnAction and sets m_IsAnimationActHandled
        /// when any of these holds): the animation handle has acted, or it finished without acting (logged as an error and
        /// acted anyway), or the command is a one-frame command, or there is no animation handle and m_PretendActTime (above 0)
        /// is reached (<paramref name="timeSinceStart"/> as it will be in this tick), or the command's HasAnimation flag is off.
        /// PC round h (q940x002): the swing hold looked only at the first, so swings that act another way were never held.
        /// </summary>
        public static bool ActsThisTick(bool hasAnimationFlag, bool animHandle, bool animActed, bool animFinished, bool oneFrame, float pretendActTime, float timeSinceStart)
        {
            if (!hasAnimationFlag || oneFrame) return true;
            if (animHandle) return animActed || animFinished;
            return pretendActTime > 0f && timeSinceStart >= pretendActTime;
        }

        /// <summary>
        /// Whether a running attack whose target changed is sent to the others as a new order (round-2 PC rerun, 2026-12-14:
        /// attack-wait, 2 late host results; and the first rerun's Dog). [IL 2.1.7b] UnitAttack.UpdateTarget, when its target
        /// is dead (or out of reach in a full attack), takes another enemy from the group's memory and goes on in the same
        /// command; nothing new is run, so OnLocalRun never sends it. Vyleen's attack at the first kobold went on at the
        /// second on the joined copy when the first died there; on the host her command had ended, and she stood still
        /// until her next order 5 s later, so the joined copy's swing timed out, rolled its own, and her next result was one
        /// occurrence behind. Now the copy that owns the attacker sends the new target as an Attack order, once per change
        /// (<paramref name="ownedHere"/>: this copy decides the unit's orders: its player's character, or the host for
        /// the units the host decides; <paramref name="firstTarget"/>: the target when this copy first saw the command).
        /// </summary>
        public static bool SendRetarget(bool ownedHere, string firstTarget, string nowTarget, bool nowTargetDead)
        {
            return ownedHere && !string.IsNullOrEmpty(firstTarget) && !string.IsNullOrEmpty(nowTarget) && firstTarget != nowTarget && !nowTargetDead;
        }

        /// <summary>Late results in a row that differ before the attack domain's drift rule puts a pair back in step.</summary>
        public const int DriftRun = 3;

        /// <summary>The wait now: <see cref="MaxSeconds"/>, or more on a slow link (set each frame by the game part).</summary>
        public double Limit = MaxSeconds;

        /// <summary>Swings held at least one frame, swings let go because the host's result came, swings let go after the wait ran out, frames held, the longest wait that ended with the result.</summary>
        public int Swings, Released, TimedOut, Frames;
        public double LongestSeconds;
        /// <summary>
        /// The delay counter (mod-lag run, 2026-12-08: the extra delay before a joined player's swing resolves could not be
        /// reported): swings whose host result was already there when they were about to act (no delay), and the real
        /// seconds all held swings waited in total (released and timed out alike). Every swing that asked is
        /// <see cref="Immediate"/> + <see cref="Swings"/>.
        /// </summary>
        public int Immediate;
        public double HeldSeconds;

        /// <summary>A gap between two asks of one swing longer than this is time the game did not run (a pause, a load
        /// hitch); it is not counted towards the wait (third review pass: a pause of 1.5-6 s timed out a held swing at once).</summary>
        public const double PauseGap = 0.25;

        sealed class Held { public double Since, Last; }
        readonly Dictionary<object, Held> _since = new Dictionary<object, Held>();

        /// <summary>The swings waiting now.</summary>
        public int Waiting { get { return _since.Count; } }

        /// <summary>
        /// Asked each frame a swing is about to act. <paramref name="swing"/> names the command, <paramref name="ready"/>
        /// whether the host's result is here (DecisionStore.Ready), <paramref name="now"/> real seconds. True: do not act
        /// this frame. False: act now (the result is here, the wait ran out, or nothing needed waiting). Only time
        /// between asks counts: a gap over <see cref="PauseGap"/> (the game paused) is left out of the wait.
        /// </summary>
        public bool Hold(object swing, bool ready, double now)
        {
            if (swing == null) return false;
            Held h;
            bool known = _since.TryGetValue(swing, out h);
            if (known && (now < h.Last || now - h.Last > Limit * 4 + 60)) { _since.Remove(swing); known = false; }   // a clock that went back, or a swing whose entry was left behind
            if (known && now - h.Last > PauseGap) h.Since += now - h.Last;   // paused: the wait stands still
            if (ready)
            {
                if (known)
                {
                    _since.Remove(swing); Released++; HeldSeconds += now - h.Since;
                    if (now - h.Since > LongestSeconds) LongestSeconds = now - h.Since;
                }
                else Immediate++;
                return false;
            }
            if (!known) { Prune(now); h = new Held { Since = now }; _since[swing] = h; Swings++; }
            h.Last = now;
            if (now - h.Since >= Limit) { _since.Remove(swing); TimedOut++; HeldSeconds += now - h.Since; return false; }
            Frames++;
            return true;
        }

        /// <summary>A swing that stopped asking (interrupted, target gone) leaves an entry; the old ones go.</summary>
        void Prune(double now)
        {
            if (_since.Count < 16) return;
            List<object> old = null;
            foreach (var kv in _since) if (now - kv.Value.Last > Limit * 4 || now < kv.Value.Last) (old ?? (old = new List<object>())).Add(kv.Key);
            if (old != null) foreach (object o in old) _since.Remove(o);
            if (_since.Count >= 64) _since.Clear();
        }

        public void Clear() { _since.Clear(); }

        /// <summary>
        /// The bot's "attack-wait expect" counts from the last mark ("attack-log reset"), not from the session's start. PC run
        /// q886 (2026-12-09): the scenario attack-wait failed with "4 host results came after this copy rolled its own", but
        /// all 4 (and all 4 timeouts) were from area-moving-target and attack-agree before it in the same chunk (one epoch:
        /// the decision counters and this wait are not reset between scenarios); attack-wait itself had none.
        /// </summary>
        int _markSwings, _markLate;

        /// <summary>Remembers the swings held and the late host results (<paramref name="lateNow"/>, the store's count) as of now.</summary>
        public void Mark(int lateNow) { _markSwings = Swings; _markLate = lateNow; }

        /// <summary>
        /// Since the last <see cref="Mark"/>: swings held (<paramref name="held"/>) and host results that came after an own
        /// roll (<paramref name="late"/>; the whole count when the store's counter went below the mark). True when at least
        /// one swing was held and at most <paramref name="maxLate"/> came late.
        /// </summary>
        public bool ExpectSinceMark(int lateNow, int maxLate, out int held, out int late)
        {
            held = Swings - _markSwings;
            late = lateNow >= _markLate ? lateNow - _markLate : lateNow;
            return held > 0 && late <= maxLate;
        }

        /// <summary>Every swing that asked (held or not).</summary>
        public int Asked { get { return Immediate + Swings; } }

        /// <summary>The mean extra delay per swing that asked, in milliseconds (held ones count their wait, the others 0).</summary>
        public double MeanMs { get { return Asked == 0 ? 0 : HeldSeconds * 1000.0 / Asked; } }

        /// <summary>The mean wait of the held swings only, in milliseconds.</summary>
        public double MeanHeldMs { get { return Swings == 0 ? 0 : HeldSeconds * 1000.0 / Swings; } }

        /// <summary>
        /// The bot's METRICS keys (src/TestBot.cs): counters (per minute in a METRICS line) atkwait.swings (every swing that
        /// asked), .held, .timedout, .wait_s (seconds waited in total); levels (the session's value at the end, as every
        /// key ending in _ms) atkwait.mean_ms (per swing that asked), .meanheld_ms (per held swing), .longest_ms.
        /// </summary>
        public void Metrics(IDictionary<string, double> m)
        {
            if (m == null) return;
            m["atkwait.swings"] = Asked;
            m["atkwait.held"] = Swings;
            m["atkwait.timedout"] = TimedOut;
            m["atkwait.wait_s"] = HeldSeconds;
            m["atkwait.mean_ms"] = System.Math.Round(MeanMs);
            m["atkwait.meanheld_ms"] = System.Math.Round(MeanHeldMs);
            m["atkwait.longest_ms"] = System.Math.Round(LongestSeconds * 1000.0);
        }

        public string Report()
        {
            return "swings asked " + Asked + " held " + Swings + " released " + Released + " timedOut " + TimedOut + " frames " + Frames + " longest "
                + LongestSeconds.ToString("0.00", CultureInfo.InvariantCulture) + " s waiting " + Waiting
                + " delay mean " + MeanMs.ToString("0", CultureInfo.InvariantCulture) + " ms per swing, " + MeanHeldMs.ToString("0", CultureInfo.InvariantCulture) + " ms per held swing, total "
                + HeldSeconds.ToString("0.00", CultureInfo.InvariantCulture) + " s";
        }
    }
}
