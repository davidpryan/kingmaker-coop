using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem.Rules.Abilities;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "castwait" part (switch "castwait", both copies, must match; needs "fizzlehost"). The rule and
    // why: src/Castwait.cs. Read in the 2.1.7b IL (ikdasm), not seen running:
    // - UnitUseAbility.OnAction (the cast point) calls MakeConcentrationCheckIfCastingIsDifficult and
    //   FailIfConcentrationCheckFailed, then Rulebook.Trigger(new RuleCastSpell(spell, target)) and takes its
    //   ExecutionProcess; RuleCastSpell.OnTrigger rolls Use Magic Device and arcane spell failure (d100) and sets Success.
    // - RuleCastSpell has the public fields Spell (AbilityData), SpellTarget, Context (AbilityExecutionContext: the same
    //   context the execution process passes to AbilityExecutionProcess.DoApplyEffect) and IsCutscene, Success (get).
    // Host: a global rulebook listener answers each RuleCastSpell of a character a joined player owns on the decision
    // channel (went/lost); FizzleHostCheck answers "lost" for a failed concentration check of such a cast that has not
    // reached its cast point. Joined copy: the same listener notes its own player's casts; the srwait prefix on
    // DoApplyEffect asks CastwaitHolds first; CastwaitTick settles verdicts and runs or drops the held effects.
    public partial class GameBridge
    {
        static readonly CastWait _castWait = new CastWait();
        static bool _castwaitReplaying, _castwaitSaid;
        readonly Dictionary<string, object> _castwaitDecided = new Dictionary<string, object>();   // host: caster -> the cast (UnitUseAbility) already answered
        readonly Dictionary<string, object> _castwaitActed = new Dictionary<string, object>();     // joined copy: caster -> the cast that reached RuleCastSpell here
        int _castwaitAnswered;

        static bool CastwaitOn { get { return FeatureSwitches.On(FeatureSwitches.CastWait) && FeatureSwitches.On(FeatureSwitches.FizzleHost); } }

        public static string CastwaitReport() { return _castWait.Report(); }
        static void CastwaitMetrics(IDictionary<string, double> m) { _castWait.Metrics(m); }

#if !COOP_STUBS
        sealed class CastwaitWatcher : Kingmaker.PubSubSystem.IGlobalRulebookHandler<RuleCastSpell>
        {
            public GameBridge Bridge;
            public void OnEventAboutToTrigger(RuleCastSpell evt) { }
            public void OnEventDidTrigger(RuleCastSpell evt)
            {
                try { Bridge.CastwaitCast(evt); }
                catch (Exception ex) { Bridge.Once("castwait-cast", "Co-op: a cast could not be matched with the host's verdict: " + ex.Message); }
            }
        }
        CastwaitWatcher _castwaitWatcher;
        bool _castwaitSubscribed;
        static MethodInfo _castwaitApply;

        bool CastwaitHosting { get { return Session != null && Session.Mode == SessionMode.Host && Session.PlayerCount > 1 && CastwaitOn; } }
        bool CastwaitJoined { get { return Session != null && Session.Mode == SessionMode.Client && Main.HostDecidesOutcomes && Session.DecideStore != null && CastwaitOn; } }

        int CastwaitOwner(UnitEntityData unit) { return unit != null && Session != null ? Session.OwnerOf(HostId(unit)) : -1; }

        static object CastwaitRunningCast(UnitEntityData unit)
        {
            return unit != null && unit.Commands != null ? unit.Commands.Standard as Kingmaker.UnitLogic.Commands.UnitUseAbility : null;
        }

        void CastwaitCast(RuleCastSpell evt)
        {
            if (evt == null || evt.Initiator == null || evt.Spell == null || evt.Spell.Blueprint == null || !InGame) return;
            UnitEntityData caster = evt.Initiator;
            string hostId = HostId(caster);
            string subject = CastWait.Subject(hostId, evt.Spell.Blueprint.AssetGuid);
            if (subject == null) return;
            double now = Time.realtimeSinceStartup;
            if (Session.Mode == SessionMode.Host)
            {
                if (!CastWait.HostAnswers(CastwaitOn, true, Session.PlayerCount, CastwaitOwner(caster), Session.LocalId, evt.IsCutscene)) return;
                _castwaitDecided[hostId] = CastwaitRunningCast(caster);
                Session.DecideHost.Decide(CastWait.Domain, subject, CastWait.Answer(evt.Success), now);
                if (_castwaitAnswered++ == 0) Log("Co-op: casts of the joined players' characters are answered for their copies (first: " + caster.CharacterName + ", " + evt.Spell.Blueprint.name + ", " + CastWait.Answer(evt.Success) + ")");
                return;
            }
            int owner = CastwaitOwner(caster);
            if (CastWait.JoinedPasses(CastwaitJoined, true, owner, Session.LocalId, Session.HostId, evt.IsCutscene)) { _castwaitActed[hostId] = CastwaitRunningCast(caster); Session.DecideStore.Pass(CastWait.Domain, subject); return; }   // sync review 2026-12-10: another joined player's cast keeps the count
            if (!CastWait.JoinedHolds(CastwaitJoined, true, owner, Session.LocalId, evt.IsCutscene)) return;
            _castwaitActed[hostId] = CastwaitRunningCast(caster);
            _castWait.Started(subject, evt.Context, now);
        }

        /// <summary>Host, from FizzleHostCheck: a failed concentration check of a joined player's caster whose cast has not been answered yet.</summary>
        void CastwaitHostLost(UnitEntityData caster, string abilityGuid)
        {
            if (!CastwaitHosting || caster == null) return;
            if (!CastWait.HostAnswers(true, true, Session.PlayerCount, CastwaitOwner(caster), Session.LocalId, false)) return;
            string hostId = HostId(caster);
            object cast = CastwaitRunningCast(caster);
            object done;
            if (cast == null || (_castwaitDecided.TryGetValue(hostId, out done) && ReferenceEquals(done, cast))) return;   // past its cast point: already answered
            string subject = CastWait.Subject(hostId, abilityGuid);
            if (subject == null) return;
            _castwaitDecided[hostId] = cast;
            Session.DecideHost.Decide(CastWait.Domain, subject, CastWait.Lost, Time.realtimeSinceStartup);
            _castwaitAnswered++;   // PC run 2026-12-08: the stat counted only answers from RuleCastSpell ("answered 4" for 4 went + 1 lost)
        }

        /// <summary>Joined copy, from FizzleMark: the host's "cast.fizzle" lost this cast here before its cast point, so it never reaches RuleCastSpell; it still takes the host's answer.</summary>
        void CastwaitLostHere(object cast, UnitEntityData caster, string abilityGuid)
        {
            if (!CastwaitJoined || caster == null) return;
            bool passes = CastWait.JoinedPasses(true, true, CastwaitOwner(caster), Session.LocalId, Session.HostId, false);   // sync review 2026-12-10
            if (!passes && !CastWait.JoinedHolds(true, true, CastwaitOwner(caster), Session.LocalId, false)) return;
            object acted;
            if (_castwaitActed.TryGetValue(HostId(caster), out acted) && ReferenceEquals(acted, cast)) return;   // it reached RuleCastSpell: noted there
            string subject = CastWait.Subject(HostId(caster), abilityGuid);
            if (passes) { if (subject != null) Session.DecideStore.Pass(CastWait.Domain, subject); return; }
            _castWait.LostHere(subject, Time.realtimeSinceStartup);
        }

        /// <summary>From the srwait prefix on DoApplyEffect: true when the effect waits for (or is dropped by) the host's verdict on its cast.</summary>
        public static bool CastwaitHolds(Kingmaker.UnitLogic.Abilities.AbilityExecutionContext context, Kingmaker.Utility.TargetWrapper target, Kingmaker.UnitLogic.Abilities.Components.Base.AbilityApplyEffect applyEffect)
        {
            if (_castwaitReplaying || context == null || target == null || applyEffect == null) return false;
            GameBridge b = Main.Bridge;
            if (b == null || !b.CastwaitJoined) return false;
            var source = context.SourceAbility;
            var call = new SrWaitCall { Context = context, Target = target, Apply = applyEffect, Caster = context.MaybeCaster != null ? context.MaybeCaster.CharacterName : "?", Victim = target.Unit != null ? target.Unit.CharacterName : "a point", Spell = source != null ? source.name : "?" };
            if (!_castWait.Holds(context, call)) return false;
            if (!_castwaitSaid)
            {
                _castwaitSaid = true;
                b.Log("Co-op: " + call.Caster + "'s " + call.Spell + " waits for the host's verdict on the cast before it lands (at most " + _castWait.Limit.ToString("0.0") + " s; first time, counted)");
            }
            return true;
        }

        /// <summary>Every frame: listen while it matters; on a joined copy, settle verdicts and run what they release.</summary>
        void CastwaitTick()
        {
            bool want = CastwaitHosting || CastwaitJoined;
            if (want != _castwaitSubscribed)
            {
                _castwaitSubscribed = want;
                try
                {
                    if (want) { if (_castwaitWatcher == null) _castwaitWatcher = new CastwaitWatcher { Bridge = this }; Kingmaker.PubSubSystem.EventBus.Subscribe(_castwaitWatcher); }
                    else if (_castwaitWatcher != null) Kingmaker.PubSubSystem.EventBus.Unsubscribe(_castwaitWatcher);
                }
                catch (Exception ex) { Once("castwait-subscribe", "Co-op: cannot follow casts for the host's verdict (" + ex.Message + "); a spell the host lost may still land here"); }
                if (!want) { _castwaitDecided.Clear(); _castwaitActed.Clear(); }
            }
            if (_castWait.Waiting == 0 && _castWait.HeldEffects == 0) return;
            if (!CastwaitJoined) { foreach (object p in _castWait.TakeAll(false)) CastwaitRun(p, false); return; }
            if (Game.Instance == null || Game.Instance.IsPaused) return;   // the wait stands still (CastWait.PauseGap)
            _castWait.Limit = Session.HostWait(CastWait.Domain, CastWait.MaxSeconds, CastWait.MaxLimitSeconds);
            DecisionStore store = Session.DecideStore;
            double now = Time.realtimeSinceStartup;
            List<object> run = _castWait.Settle(s => store.Ready(CastWait.Domain, s), s => { DecisionAnswer a = store.Ask(CastWait.Domain, s, false, 0, now); return a.Verdict == DecisionVerdict.Use ? a.Value : null; }, now);
            foreach (object p in run) CastwaitRun(p, true);
        }

        void CastwaitRun(object payload, bool settled)
        {
            var call = payload as SrWaitCall;
            if (call == null || call.Context.MaybeCaster == null) return;
            if (call.Target.Unit != null && !call.Target.Unit.IsInGame) return;   // gone meanwhile: the host's corrections cover it
            if (_castwaitApply == null) _castwaitApply = typeof(Kingmaker.Controllers.AbilityExecutionProcess).GetMethod("DoApplyEffect", BindingFlags.Static | BindingFlags.NonPublic);
            _castwaitReplaying = true;   // srwait still applies to the replay (a target with spell resistance waits for that result next)
            try { _castwaitApply.Invoke(null, new object[] { call.Context, call.Target, call.Apply }); }
            catch (Exception ex) { Once("castwait-run", "Co-op: running a spell effect held for the host's verdict failed: " + (ex.InnerException ?? ex).Message); }
            finally { _castwaitReplaying = false; }
        }

        /// <summary>A load: the held casts belong to the area before it.</summary>
        void CastwaitForget() { _castWait.TakeAll(true); _castwaitDecided.Clear(); _castwaitActed.Clear(); }
#else
        void CastwaitTick() { }
        void CastwaitForget() { _castWait.TakeAll(true); }
#endif

        /// <summary>Test bot: castwait-stats.</summary>
        string CastwaitBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "castwait-stats") return null;
            if (!CastwaitOn) return "skip: 'castwait' (or 'fizzlehost') is switched off on this copy";
            return "ok: " + (session != null && session.Mode == SessionMode.Host ? "answered " + _castwaitAnswered + " (went and lost) | " : "") + _castWait.Report();
        }
    }
}
