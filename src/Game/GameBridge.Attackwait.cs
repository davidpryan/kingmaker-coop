using System;
using System.Reflection;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using UnityEngine;
using KingmakerCoop.Net;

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
    // keeps playing. The next Tick asks again; when the host's result is in the store (DecisionStore.Ready) or the wait has run out (AttackWait.LimitFor: 10 s for a
    // character another player owns, whose owner's copy decides when it lands; 4 s for this player's own, more on a slow
    // link or a late host, up to 5 s) in real time, the Tick goes on, OnAction runs, and the attack roll takes the host's result as usual.
    // Only a swing whose animation acted is held: a command with no animation, or one that "pretends" to act by time, is
    // let through (it rolls its own, as before).
    public partial class GameBridge
    {
        static readonly AttackWait _atkWait = new AttackWait();
        static readonly AttackWait _spellAtkWait = new AttackWait();   // rays and touch spells (below)
        static FieldInfo _atkWaitHandled, _atkWaitPretend, _atkWaitHasAnim;   // HasAnimation is protected, m_PretendActTime private (IL 2.1.7b)
        static bool _atkWaitSaid;

#if !COOP_STUBS
        /// <summary>Hook: prefix on UnitCommand.Tick(). True: go on; false: hold this tick (a swing waits for the host's dice).</summary>
        public static bool AttackWaitHolds(Kingmaker.UnitLogic.Commands.Base.UnitCommand cmd)
        {
            var attack = cmd as Kingmaker.UnitLogic.Commands.UnitAttack;
            if (attack != null && AtkRole != null && FeatureSwitches.On(FeatureSwitches.AttackHost)) AttackRetargetCheck(attack);
            // Full suite 2026-12-09 (attack-wait: 5 late results, 3 timed out): an attack of opportunity is a UnitCommand of
            // its own, not a UnitAttack, and was never held. [IL 2.1.7b] It starts no command animation (OnRun plays one
            // through AnimationManager.ExecuteIfIdle), so UnitCommand.Tick acts on its first tick (HasAnimation false):
            // it is held before that act, the same way and as long as a swing.
            var opportunity = attack == null ? cmd as Kingmaker.UnitLogic.Commands.UnitAttackOfOpportunity : null;
            if ((attack == null && opportunity == null) || AtkRole != "client" || !FeatureSwitches.On(FeatureSwitches.AttackHost) || !FeatureSwitches.On(FeatureSwitches.AttackWait)) return false;
            if (!cmd.IsRunning) return false;
            if (_atkWaitHandled == null) _atkWaitHandled = typeof(Kingmaker.UnitLogic.Commands.Base.UnitCommand).GetField("m_IsAnimationActHandled", BindingFlags.Instance | BindingFlags.NonPublic);
            if (_atkWaitHandled == null || (bool)_atkWaitHandled.GetValue(cmd)) return false;
            if (attack != null)
            {
                // PC round h (q940x002): a swing that acts without its animation's act (no animation, the pretend act time, a
                // finished animation, a one-frame command) was never held and rolled its own dice at once. The same five ways
                // as UnitCommand.Tick (src/Attackwait.cs, ActsThisTick); the time is as it will be in this tick.
                var anim = cmd.Animation;
                if (_atkWaitPretend == null) _atkWaitPretend = typeof(Kingmaker.UnitLogic.Commands.Base.UnitCommand).GetField("m_PretendActTime", BindingFlags.Instance | BindingFlags.NonPublic);
                if (_atkWaitHasAnim == null) _atkWaitHasAnim = typeof(Kingmaker.UnitLogic.Commands.Base.UnitCommand).GetField("HasAnimation", BindingFlags.Instance | BindingFlags.NonPublic);
                float pretend = _atkWaitPretend != null ? (float)_atkWaitPretend.GetValue(cmd) : 0f;
                bool hasAnim = _atkWaitHasAnim == null || (bool)_atkWaitHasAnim.GetValue(cmd);   // not found: as before (animation only)
                float dt = Game.Instance != null && Game.Instance.TimeController != null ? Game.Instance.TimeController.DeltaTime : 0f;
                if (!AttackWait.ActsThisTick(hasAnim, anim != null, anim != null && anim.IsActed, anim != null && anim.IsFinished, cmd.IsOneFrameCommand, pretend, cmd.TimeSinceStart + dt)) return false;
            }
            UnitEntityData from = cmd.Executor, to = attack != null ? attack.Target : opportunity.Target;
            if (from == null || to == null || to.Descriptor == null || to.Descriptor.State.IsDead) return false;
            GameBridge b = Main.Bridge;
            if (b == null || b.Session == null) return false;
            _atkWait.Limit = AttackWait.LimitFor(b.Session, b.Session.AuthorityOf(b.HostId(from)) == b.Session.LocalId);   // review M5: the wait grows with the link; q930005: and with the host's measured lateness
            string subject = Attackroll.Subject(b.HostId(from), b.HostId(to), opportunity != null);
            bool ready = b.Session.DecideStore.Ready(Attackroll.Domain, subject);
            int timedOut = _atkWait.TimedOut;
            bool hold = _atkWait.Hold(cmd, ready, AtkNow);
            if (hold && !_atkWaitSaid) { _atkWaitSaid = true; b.Log("Co-op: attacks: " + from.CharacterName + "'s swing at " + to.CharacterName + " waits for the host's dice (at most " + _atkWait.Limit.ToString("0.0") + " s; first time, counted)"); }
            if (_atkWait.TimedOut != timedOut) b.Once("atkwait-timeout", "Co-op: attacks: no host dice for " + from.CharacterName + "'s swing at " + to.CharacterName + " after " + _atkWait.Limit.ToString("0.0") + " s; it rolls its own (first time; counted)");
            return hold;
        }

        // Round-2 PC rerun (2026-12-14): UnitAttack.UpdateTarget moves a running attack to another enemy when its target
        // dies; the other copies never hear of it (AttackWait.SendRetarget). The copy that decides the attacker's orders
        // sends the new target as an Attack order, the same way OnLocalRun sends a new one.
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, string[]> _atkTargets = new System.Runtime.CompilerServices.ConditionalWeakTable<object, string[]>();
        static int _atkRetargetsSent;

        static void AttackRetargetCheck(Kingmaker.UnitLogic.Commands.UnitAttack attack)
        {
            GameBridge b = Main.Bridge;
            UnitEntityData from = attack.Executor, to = attack.Target;
            if (b == null || b.Session == null || from == null || to == null) return;
            string toId = b.HostId(to);
            string[] seen;
            if (!_atkTargets.TryGetValue(attack, out seen)) { _atkTargets.Add(attack, new[] { toId }); return; }
            if (seen[0] == toId) return;
            string first = seen[0];
            seen[0] = toId;
            Session s = b.Session;
            bool isParty = false;
            foreach (UnitEntityData member in Game.Instance.Player.ControllableCharacters) if (ReferenceEquals(member, from)) { isParty = true; break; }
            bool ownedHere = isParty ? s.AuthorityOf(b.HostId(from)) == s.LocalId : s.Mode == SessionMode.Host;
            bool dead = to.Descriptor == null || to.Descriptor.State.IsDead;
            if (!AttackWait.SendRetarget(ownedHere, first, toId, dead)) return;
            CommandMsg msg = b.Describe(from, attack);
            if (msg == null) return;
            s.OnLocalCommand(b.HostId(from), msg, isParty);
            _atkRetargetsSent++;
            if (_atkRetargetsSent == 1) b.Log("Co-op: attacks: " + from.CharacterName + "'s attack went on at " + to.CharacterName + " after its target fell; the new target is sent to the others (first time; counted)");
        }

        // Rays and touch spells (coordinator's question, 2026-12-09): their attack roll is made by the ability's routine
        // (AbilityExecutionProcess.ProcessRoutine -> AbilityDeliverProjectile.Deliver with NeedAttackRoll, or
        // AbilityDeliverTouch.Deliver: new RuleAttackRoll, 2.1.7b IL), not by a UnitAttack, so the swing hold above never
        // saw them: a joined player's ray rolled its own touch attack one round trip before the host, and could hit on one
        // copy and miss on the other (the spell's effect and its spell resistance check then on one copy only). The
        // routine is held before its first step, the same way and as long as a swing (subject caster>clicked target),
        // until the host's attack dice are in the store. Never held: a process that "delivers instantly" (an item used from
        // the inventory: ItemEntity ticks it in a loop until it ends), one already let go, a spell with no attack roll, a
        // point target, the caster itself, a dead target.
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, object> _spellAtkGone = new System.Runtime.CompilerServices.ConditionalWeakTable<object, object>();
        static FieldInfo _spellAtkInstant;
        static bool _spellAtkSaid;

        static void SpellAttackLetGo(object p) { object x; if (!_spellAtkGone.TryGetValue(p, out x)) _spellAtkGone.Add(p, null); }

        /// <summary>Hook: prefix on AbilityExecutionProcess.Tick(). True: hold this tick (the routine has not started and the host's dice are not here).</summary>
        public static bool SpellAttackWaitHolds(Kingmaker.Controllers.AbilityExecutionProcess p)
        {
            if (p == null || AtkRole != "client" || !FeatureSwitches.On(FeatureSwitches.AttackHost) || !FeatureSwitches.On(FeatureSwitches.AttackWait)) return false;
            object seen;
            if (_spellAtkGone.TryGetValue(p, out seen)) return false;
            var ctx = p.Context;
            if (_spellAtkInstant == null) _spellAtkInstant = typeof(Kingmaker.Controllers.AbilityExecutionProcess).GetField("m_InstantDeliver", BindingFlags.Instance | BindingFlags.NonPublic);
            bool instant = _spellAtkInstant == null || (bool)_spellAtkInstant.GetValue(p);
            if (ctx == null || instant || p.IsEnded || !SpellNeedsAttackRoll(ctx.AbilityBlueprint)) { SpellAttackLetGo(p); return false; }
            UnitEntityData from = ctx.MaybeCaster, to = ctx.ClickedTarget != null ? ctx.ClickedTarget.Unit : null;
            if (from == null || to == null || to == from || to.Descriptor == null || to.Descriptor.State.IsDead) { SpellAttackLetGo(p); return false; }
            GameBridge b = Main.Bridge;
            if (b == null || b.Session == null || b.Session.DecideStore == null) { SpellAttackLetGo(p); return false; }
            _spellAtkWait.Limit = AttackWait.LimitFor(b.Session, b.Session.AuthorityOf(b.HostId(from)) == b.Session.LocalId);
            string subject = Attackroll.Subject(b.HostId(from), b.HostId(to));
            bool ready = b.Session.DecideStore.Ready(Attackroll.Domain, subject);
            int timedOut = _spellAtkWait.TimedOut;
            bool hold = _spellAtkWait.Hold(p, ready, AtkNow);
            if (!hold) { SpellAttackLetGo(p); if (_spellAtkWait.TimedOut != timedOut) b.Once("spellatk-timeout", "Co-op: attacks: no host dice for " + from.CharacterName + "'s " + ctx.AbilityBlueprint.name + " at " + to.CharacterName + " after " + _spellAtkWait.Limit.ToString("0.0") + " s; it rolls its own (first time; counted)"); }
            else if (!_spellAtkSaid) { _spellAtkSaid = true; b.Log("Co-op: attacks: " + from.CharacterName + "'s " + ctx.AbilityBlueprint.name + " at " + to.CharacterName + " waits for the host's attack dice (at most " + _spellAtkWait.Limit.ToString("0.0") + " s; first time, counted)"); }
            return hold;
        }

        /// <summary>A spell whose delivery makes an attack roll: a projectile with NeedAttackRoll (rays) or a touch delivery.</summary>
        static bool SpellNeedsAttackRoll(Kingmaker.UnitLogic.Abilities.Blueprints.BlueprintAbility ability)
        {
            if (ability == null) return false;
            var proj = Kingmaker.Blueprints.BlueprintExtenstions.GetComponent<Kingmaker.UnitLogic.Abilities.Components.AbilityDeliverProjectile>(ability);
            if (proj != null && proj.NeedAttackRoll) return true;
            return Kingmaker.Blueprints.BlueprintExtenstions.GetComponent<Kingmaker.UnitLogic.Abilities.Components.AbilityDeliverTouch>(ability) != null;
        }
#endif
    }
}
