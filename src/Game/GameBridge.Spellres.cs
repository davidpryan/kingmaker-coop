#if !COOP_STUBS
using System;
using System.Reflection;
using Kingmaker.Blueprints;
using Kingmaker.RuleSystem.Rules;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "srhost" part (switch "srhost", both copies). The rule and why: src/Spellres.cs.
    // Hook (src/Main.cs, owner "srhost"): prefix and postfix on RuleSpellResistanceCheck.OnTrigger(RulebookEventContext).
    // [IL] OnTrigger sets TargetIsImmune, SpellPenetration, SpellResistance and Roll = Dice.D20; IsSpellResisted is
    // computed: false when PrimalMagicEssence or IgnoreSpellResistance, true when TargetIsImmune, else SR > penetration + roll.
    // IgnoreSpellResistance has a public setter, TargetIsImmune a private one (reflection). An area's check
    // (its context's AssociatedBlueprint is a BlueprintAbilityAreaEffect) has its own channel and is left out.
    // Host: after the rule, the result is sent (only when the target has spell resistance or is immune: otherwise no roll).
    // Joined copy: asks in the prefix (never waits here: "srwait", GameBridge.Srwait.cs, holds the effect before the rule
    // until the host's result is in the store), and in the postfix forces its rule to the host's result, also when only
    // one of the two copies had a roll (a NoRoll from the host counts as "overcome").
    public partial class GameBridge
    {
        public int SrSeen, SrNoSubject, SrNoRoll, SrSent, SrForced, SrOwn, SrAgreed;
        string _srSubject; long _srOcc; bool _srUse, _srHostOvercame; bool _srOpen;
        static MethodInfo _srImmuneSetter;

        static bool SrhostOn { get { return FeatureSwitches.On(FeatureSwitches.SrHost); } }

        static bool SrIsAreaCheck(RuleSpellResistanceCheck rule)
        {
            return rule.Context != null && rule.Context.AssociatedBlueprint is Kingmaker.UnitLogic.Abilities.Blueprints.BlueprintAbilityAreaEffect;
        }

        string SrSubject(RuleSpellResistanceCheck rule)
        {
            if (rule.Initiator == null || rule.Target == null) return null;
            string caster = rule.Context != null && rule.Context.MaybeCaster != null ? HostId(rule.Context.MaybeCaster) : HostId(rule.Initiator);
            return Spellres.Subject(caster, HostId(rule.Target), rule.Ability != null ? rule.Ability.AssetGuid : null);
        }

        public void SrCheckBefore(RuleSpellResistanceCheck rule)
        {
            _srOpen = false; _srSubject = null; _srUse = false;
            SrSeen++;
            if (!SrhostOn || rule == null || Session == null || SrIsAreaCheck(rule)) return;
            if (Session.Mode == SessionMode.Host) { _srOpen = Session.PlayerCount > 1; return; }
            if (Session.Mode != SessionMode.Client || !Main.HostDecidesOutcomes || Session.DecideStore == null) return;
            string subject = SrSubject(rule);
            if (subject == null) return;
            DecisionAnswer a = Session.DecideStore.Ask(Spellres.Domain, subject, false, 0, Time.realtimeSinceStartup);
            _srSubject = subject; _srOcc = a.Occ; _srOpen = true;
            if (a.Verdict == DecisionVerdict.Use)
            {
                // NoRoll: the host's target had no spell resistance and was not immune, so the spell got through there
                // (srwait: a target that has spell resistance here and not on the host follows the host's too).
                bool? v = Spellres.IsNoRoll(a.Value) ? true : Areadecide.Parse(a.Value);
                if (v == null) Session.DecideStore.Unforced(Spellres.Domain, subject, a.Occ, "not a spell resistance result");
                else { _srUse = true; _srHostOvercame = v.Value; }
            }
        }

        public void SrCheckAfter(RuleSpellResistanceCheck rule)
        {
            if (!_srOpen || rule == null || Session == null) return;
            _srOpen = false;
            bool roll = rule.HasSpellResistance || rule.TargetIsImmune;
            if (!roll) SrNoRoll++;
            if (Session.Mode == SessionMode.Host)
            {
                // Every check is sent, a check with no roll as NoRoll: the joined copy's prefix has already used an
                // occurrence for it (src/Spellres.cs NoRoll).
                string subject = SrSubject(rule);
                if (subject == null || Session.DecideHost == null) return;
                Session.DecideHost.Decide(Spellres.Domain, subject, roll ? Areadecide.Value(!rule.IsSpellResisted) : Spellres.NoRoll, Time.realtimeSinceStartup);
                if (roll) SrSent++;
                return;
            }
            if (_srSubject == null || Session.Mode != SessionMode.Client) return;
            bool ownResisted = rule.IsSpellResisted;
            if (!_srUse)
            {
                if (!roll) return;   // no roll here and no host result: the occurrence was used by Ask in the prefix, nothing more to count
                SrOwn++; Session.DecideStore.Own(Spellres.Domain, _srSubject, _srOcc, Areadecide.Value(!ownResisted)); return;
            }
            // With the host's result the outcome is the host's even when only one copy had a roll (the target's spell
            // resistance is a buff that one copy did not have yet): Reconcile forces either way.
            switch (Spellres.Reconcile(_srHostOvercame, ownResisted))
            {
                case Spellres.Fix.ForceOvercome: rule.IgnoreSpellResistance = true; break;
                case Spellres.Fix.ForceResisted:
                    if (_srImmuneSetter == null) _srImmuneSetter = typeof(RuleSpellResistanceCheck).GetProperty("TargetIsImmune").GetSetMethod(true);
                    _srImmuneSetter.Invoke(rule, new object[] { true });
                    break;
                default: if (roll) SrAgreed++; return;
            }
            SrForced++;
            Once("sr-force", Decisions.Line(Spellres.Domain, _srSubject, _srOcc, "this copy's spell resistance roll differed; the host's result is used (first time this session)"));
        }
    }
}
#endif
