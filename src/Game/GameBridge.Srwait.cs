using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "srwait" part (switch "srwait", joined copy; needs "srhost" on every copy). The rule and why:
    // src/Srwait.cs. Read in 2.1.7b (Assembly-CSharp IL with ikdasm), not seen running:
    // - private static void AbilityExecutionProcess.DoApplyEffect(AbilityExecutionContext context, TargetWrapper target,
    //   AbilityApplyEffect applyEffect) is where an ability's effect reaches one target (ApplyEffect, ApplyEffectImmediate,
    //   ScheduleEffect and the approaching effects of ProcessRoutine all end there). It returns at once without a caster;
    //   for a target unit that is not the caster and an ability without StickyTouch it triggers
    //   new RuleSpellResistanceCheck(context, target.Unit) and returns when IsSpellResisted; else it runs
    //   applyEffect.Apply(context, target), spawns the hit effects and raises OnAbilityEffectAppliedToTarget.
    // - RuleSpellResistanceCheck.OnTrigger reads UnitPartSpellResistance (IsImmune, GetValue) and draws a d20 unless the
    //   target is immune or IgnoreSpellResistance is set; with no UnitPartSpellResistance there is no roll and the spell
    //   is never resisted. So only a target with that part can have an outcome to wait for.
    // The hook (src/Main.cs, owner "srwait") is a prefix on DoApplyEffect: on a joined copy, for such a target whose host
    // result is not in the store, the call waits in _srWait and the prefix skips it; SrWaitTick runs it again (through
    // reflection, so the "srhost" hooks on the rule run as usual) when the result came or the wait ran out. Not held: the
    // host, a target without spell resistance, the caster itself, a StickyTouch spell, an effect that is being run again.
    public partial class GameBridge
    {
        static readonly SrWait _srWait = new SrWait();
        static bool _srWaitReplaying, _srWaitSaid;
        static MethodInfo _srWaitApply;

        /// <summary>The counters line (bot "rolls-stats").</summary>
        public static string SrWaitReport() { return _srWait.Report(); }

#if !COOP_STUBS
        sealed class SrWaitCall
        {
            public Kingmaker.UnitLogic.Abilities.AbilityExecutionContext Context;
            public Kingmaker.Utility.TargetWrapper Target;
            public Kingmaker.UnitLogic.Abilities.Components.Base.AbilityApplyEffect Apply;
            public string Caster, Victim, Spell;
        }

        static bool SrWaitRole(GameBridge b)
        {
            return b != null && b.Session != null && b.Session.Mode == SessionMode.Client && Main.HostDecidesOutcomes && b.Session.DecideStore != null
                && FeatureSwitches.On(FeatureSwitches.SrHost) && FeatureSwitches.On(FeatureSwitches.SrWait);
        }

        /// <summary>Hook: prefix on AbilityExecutionProcess.DoApplyEffect. True: the effect waits (skip it now); false: go on.</summary>
        public static bool SrWaitHolds(Kingmaker.UnitLogic.Abilities.AbilityExecutionContext context, Kingmaker.Utility.TargetWrapper target, Kingmaker.UnitLogic.Abilities.Components.Base.AbilityApplyEffect applyEffect)
        {
            if (_srWaitReplaying || context == null || target == null || applyEffect == null) return false;
            if (CastwaitHolds(context, target, applyEffect)) return true;   // switch "castwait": the cast's verdict first (one prefix: Harmony here runs every prefix)
            GameBridge b = Main.Bridge;
            if (!SrWaitRole(b)) return false;
            UnitEntityData caster = context.MaybeCaster, unit = target.Unit;
            if (caster == null || unit == null || unit == caster) return false;
            var ability = context.AbilityBlueprint;
            if (ability != null && ability.StickyTouch != null) return false;   // the game makes no check for these
            string dispelKey = DispelWaitKey(b, context, caster, unit);   // a dispel: the host's result is the "dispel" domain's, whatever the target's spell resistance
            if (!SrWait.Holds(dispelKey != null, unit.Get<Kingmaker.UnitLogic.Parts.UnitPartSpellResistance>() != null, ability != null && ability.SpellResistance)) return false;   // fourth review pass O3: the host's target may have it already
            // The same subject as the rule's (GameBridge.Spellres.cs SrSubject: the context's caster, the target, rule.Ability = context.SourceAbility).
            var source = context.SourceAbility;
            string subject = dispelKey ?? Spellres.Subject(b.HostId(caster), b.HostId(unit), source != null ? source.AssetGuid : null);
            if (subject == null) return false;
            _srWait.Limit = b.Session.HostWait(Spellres.Domain, SrWait.MaxSeconds, SrWait.MaxLimitSeconds);
            bool ready = SrWaitReady(b.Session.DecideStore, subject);
            var call = new SrWaitCall { Context = context, Target = target, Apply = applyEffect, Caster = caster.CharacterName, Victim = unit.CharacterName, Spell = source != null ? source.name : "?" };
            if (!_srWait.Defer(subject, ready, call, Time.realtimeSinceStartup)) return false;
            if (!_srWaitSaid)
            {
                _srWaitSaid = true;
                b.Log("Co-op: spell resistance: " + call.Caster + "'s " + call.Spell + " on " + call.Victim + " waits for the host's spell resistance result (at most " + _srWait.Limit.ToString("0.0") + " s; first time, counted)");
            }
            return true;
        }

        const string DispelKeyPrefix = "dispel:";

        /// <summary>
        /// A spell that dispels (switch "dispelhost" on, "srwait" on): the key "dispel:caster>target>" of its wait, else null. The
        /// buff the rule will pick is not known before it runs, so the host's result is found by the part before the buff
        /// (SrWaitReady). [guess] ContextActionDispelMagic sits in the ability's AbilityEffectRunAction actions, possibly
        /// inside a conditional; a spell that dispels in another way is not held (its own roll, as before).
        /// </summary>
        static string DispelWaitKey(GameBridge b, Kingmaker.UnitLogic.Abilities.AbilityExecutionContext context, UnitEntityData caster, UnitEntityData unit)
        {
            if (!FeatureSwitches.On(FeatureSwitches.DispelHost)) return null;
            var source = context.SourceAbility;
            if (source == null) return null;
            bool dispels = false;
            foreach (var run in source.GetComponents<Kingmaker.UnitLogic.Abilities.Components.AbilityEffectRunAction>())
                if (run != null && run.Actions != null && TrapHasDispel(run.Actions.Actions, 0)) { dispels = true; break; }
            if (!dispels) return null;
            string c = b.HostId(caster), t = b.HostId(unit);
            if (c == null || t == null) return null;
            return DispelKeyPrefix + c + ">" + t + ">";
        }

        static bool TrapHasDispel(Kingmaker.ElementsSystem.GameAction[] actions, int depth)
        {
            if (actions == null || depth > 5) return false;
            foreach (var a in actions)
            {
                if (a == null) continue;
                if (a is Kingmaker.UnitLogic.Mechanics.Actions.ContextActionDispelMagic) return true;
                foreach (var list in TrapNestedLists(a)) if (TrapHasDispel(list.Actions, depth + 1)) return true;
            }
            return false;
        }

        readonly List<string> _srWaitReadyDispels = new List<string>();

        /// <summary>The host's result for a held effect: the spell resistance subject itself, or any dispel subject starting with the key.</summary>
        static bool SrWaitReady(DecisionStore store, string subject)
        {
            if (!subject.StartsWith(DispelKeyPrefix, StringComparison.Ordinal)) return store.Ready(Spellres.Domain, subject);
            GameBridge b = Main.Bridge;
            if (b == null) return false;
            store.ReadySubjects(Dispelres.Domain, b._srWaitReadyDispels);
            string head = subject.Substring(DispelKeyPrefix.Length);
            foreach (string s in b._srWaitReadyDispels) if (s.StartsWith(head, StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>Every frame: run the effects whose host result came or whose wait ran out; the session over: run them all here.</summary>
        void SrWaitTick()
        {
            if (_srWait.Waiting == 0) return;
            if (!SrWaitRole(this)) { foreach (SrWait.Entry e in _srWait.TakeAll(false)) SrWaitRun(e); return; }
            if (Game.Instance == null || Game.Instance.IsPaused) return;   // the wait stands still (SrWait.PauseGap)
            DecisionStore store = Session.DecideStore;
            foreach (SrWait.Entry e in _srWait.Due(s => SrWaitReady(store, s), Time.realtimeSinceStartup)) SrWaitRun(e);
        }

        void SrWaitRun(SrWait.Entry e)
        {
            var call = e.Payload as SrWaitCall;
            if (call == null) return;
            UnitEntityData unit = call.Target.Unit;
            if (unit == null || !unit.IsInGame || call.Context.MaybeCaster == null) { _srWait.Dropped++; return; }   // gone meanwhile: the host's corrections cover it
            if (e.TimedOut) Once("srwait-timeout", "Co-op: spell resistance: no host result for " + call.Caster + "'s " + call.Spell + " on " + call.Victim + " after " + _srWait.Limit.ToString("0.0") + " s; this copy rolls its own (first time; counted)");
            if (_srWaitApply == null) _srWaitApply = typeof(Kingmaker.Controllers.AbilityExecutionProcess).GetMethod("DoApplyEffect", BindingFlags.Static | BindingFlags.NonPublic);
            _srWaitReplaying = true;
            try { _srWaitApply.Invoke(null, new object[] { call.Context, call.Target, call.Apply }); }
            catch (Exception ex) { Once("srwait-run", "Co-op: spell resistance: running a held spell effect failed: " + (ex.InnerException ?? ex).Message); }
            finally { _srWaitReplaying = false; }
        }

        /// <summary>A load: the held effects belong to the area before it; they go (the host's save or corrections have them).</summary>
        void SrWaitForget() { _srWait.TakeAll(true); }

        /// <summary>The bot's METRICS (GameBridge.Scenarios.cs).</summary>
        static void SrWaitMetrics(IDictionary<string, double> m) { _srWait.Metrics(m); }
#else
        void SrWaitTick() { }
        void SrWaitForget() { _srWait.TakeAll(true); }
        static void SrWaitMetrics(IDictionary<string, double> m) { _srWait.Metrics(m); }
#endif
    }
}
