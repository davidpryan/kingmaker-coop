using System;
using System.Reflection;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "attackwait" part (switch "attackwait"); the rule and its reasons are in src/Attackwait.cs.
    //
    // Read in 2.1.7b (Assembly-CSharp IL), not seen running:
    // - UnitCommand.Tick() (public, not virtual) runs OnTick, and then, when the animation has acted (Animation.IsActed) or
    //   the command has no animation, sets the private bool m_IsAnimationActHandled and calls the virtual OnAction().
    // - UnitAttack.OnAction() calls TriggerAttackRule(PlannedAttack), which builds a RuleAttackWithWeapon and triggers it:
    //   the RuleAttackRoll (src/Game/GameBridge.Attackroll.cs, the decision channel's "attack" domain) is made there.
    // So a prefix on Tick that returns false for a UnitAttack whose animation has acted and whose act has not been handled
    // holds the whole swing for a frame: nothing is rolled, nothing is applied, TimeSinceStart does not move. The animation
    // keeps playing. The next Tick asks again; when the host's result is in the store (DecisionStore.Ready) or 1.5 s (more on a slow link:
    // Session.LagAllowance, up to 4 s) of real time have passed, the Tick goes on, OnAction runs, and the attack roll takes the host's result as usual.
    // Only a swing whose animation acted is held: a command with no animation, or one that "pretends" to act by time, is
    // let through (it rolls its own, as before).
    public partial class GameBridge
    {
        static readonly AttackWait _atkWait = new AttackWait();
        static FieldInfo _atkWaitHandled;
        static bool _atkWaitSaid;

#if !COOP_STUBS
        /// <summary>Hook: prefix on UnitCommand.Tick(). True: go on; false: hold this tick (a swing waits for the host's dice).</summary>
        public static bool AttackWaitHolds(Kingmaker.UnitLogic.Commands.Base.UnitCommand cmd)
        {
            var attack = cmd as Kingmaker.UnitLogic.Commands.UnitAttack;
            if (attack == null || AtkRole != "client" || !FeatureSwitches.On(FeatureSwitches.AttackHost) || !FeatureSwitches.On(FeatureSwitches.AttackWait)) return false;
            if (!cmd.IsRunning) return false;
            var anim = cmd.Animation;
            if (anim == null || !anim.IsActed) return false;
            if (_atkWaitHandled == null) _atkWaitHandled = typeof(Kingmaker.UnitLogic.Commands.Base.UnitCommand).GetField("m_IsAnimationActHandled", BindingFlags.Instance | BindingFlags.NonPublic);
            if (_atkWaitHandled == null || (bool)_atkWaitHandled.GetValue(cmd)) return false;
            UnitEntityData from = cmd.Executor, to = attack.Target;
            if (from == null || to == null || to.Descriptor == null || to.Descriptor.State.IsDead) return false;
            GameBridge b = Main.Bridge;
            if (b == null || b.Session == null) return false;
            _atkWait.Limit = b.Session.LagAllowance(AttackWait.MaxSeconds, 2, AttackWait.MaxLimitSeconds);   // review M5: the wait grows with the link
            string subject = Attackroll.Subject(b.HostId(from), b.HostId(to));
            bool ready = b.Session.DecideStore.Ready(Attackroll.Domain, subject);
            int timedOut = _atkWait.TimedOut;
            bool hold = _atkWait.Hold(cmd, ready, AtkNow);
            if (hold && !_atkWaitSaid) { _atkWaitSaid = true; b.Log("Co-op: attacks: " + from.CharacterName + "'s swing at " + to.CharacterName + " waits for the host's dice (at most " + _atkWait.Limit.ToString("0.0") + " s; first time, counted)"); }
            if (_atkWait.TimedOut != timedOut) b.Once("atkwait-timeout", "Co-op: attacks: no host dice for " + from.CharacterName + "'s swing at " + to.CharacterName + " after " + _atkWait.Limit.ToString("0.0") + " s; it rolls its own (first time; counted)");
            return hold;
        }
#endif
    }
}
