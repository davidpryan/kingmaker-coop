using System.Collections.Generic;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
#if !COOP_STUBS
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.RuleSystem.Rules;
#endif
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "d20chance" part (blueprint scan 2026-12-08, row 1, switch "d20chance", both copies).
    // Read in 2.1.7b IL, not seen running: ModifyD20.OnEventAboutToTrigger(RuleRollD20 evt) (public override) first
    // checks the previous event's rule (CheckRule), then, when WithChance is set, draws UnityEngine.Random.Range(0, 101)
    // and returns when the draw is not below the Chance value; otherwise it sets its private field m_Roll to evt (cleared
    // in OnEventDidTrigger) and either calls evt.Override(Roll) (Replace) or sets rerolls. So "the chance passed" is
    // m_Roll == evt after the call. The draw is not a RulebookEvent.Dice.D draw, so "attackhost" never replays it.
    // - Host: a prefix remembers nothing; the postfix sends m_Roll == evt on the host decision channel (domain "d20mod",
    //   subject unit id | buff name), for components with WithChance only.
    // - Joined copy: the prefix asks the store (never waits: the roll runs inside a rule). "0": the call is skipped;
    //   "1": WithChance is switched off for the call, so the draw is not made and the replacement is applied (the rest of
    //   the method, CheckRule and the rerolls, runs as the game's own); no answer: this copy draws its own and keeps the
    //   result for the comparison. The postfix puts WithChance back.
    public partial class GameBridge
    {
        int _d20Sent, _d20Used, _d20Own, _d20Skipped, _d20Forced;

        static bool D20On { get { return FeatureSwitches.On(FeatureSwitches.D20Chance); } }

        /// <summary>Test bot: "d20chance-state".</summary>
        string D20ChanceBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "d20chance-state") return null;
            return "ok: " + D20chance.Report(_d20Sent, _d20Used, _d20Own, _d20Skipped, _d20Forced) + "; switch " + (D20On ? "on" : "off");
        }

#if !COOP_STUBS
        static readonly System.Reflection.FieldInfo D20RollField = typeof(ModifyD20).GetField("m_Roll", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        /// <summary>State carried from the prefix to the postfix: what to put back, and the joined copy's own draw to compare.</summary>
        public sealed class D20State { public ModifyD20 Comp; public bool Restore; public string Subject; public long Occ = -1; public UnitEntityData Unit; }

        static string D20Name(ModifyD20 c)
        {
            try { return c.Fact != null && c.Fact.Blueprint != null ? c.Fact.Blueprint.name : c.GetType().Name; } catch (System.Exception) { return c.GetType().Name; }
        }

        /// <summary>Prefix on ModifyD20.OnEventAboutToTrigger (via Hooks): false skips the component (the host's chance did not pass).</summary>
        public bool D20Before(ModifyD20 comp, RuleRollD20 evt, out D20State state)
        {
            state = null;
            if (comp == null || evt == null || !comp.WithChance || !D20On) return true;
            Session session = Session;
            if (session == null || session.Mode != SessionMode.Client || !Main.HostDecidesOutcomes || evt.Initiator == null) return true;
            string subject = D20chance.Subject(HostId(evt.Initiator), D20Name(comp));
            DecisionAnswer a = session.DecideStore.Ask(Decisions.D20Chance, subject, false, 0, Time.realtimeSinceStartup);
            if (a.Verdict == DecisionVerdict.Use)
            {
                switch (D20chance.PlanFor(a.Value))
                {
                    case D20chance.Plan.Skip:
                        _d20Used++; _d20Skipped++;
                        return false;
                    case D20chance.Plan.ForceApply:
                        _d20Used++; _d20Forced++;
                        comp.WithChance = false;
                        state = new D20State { Comp = comp, Restore = true };
                        return true;
                }
            }
            _d20Own++;
            state = new D20State { Comp = comp, Subject = subject, Occ = a.Occ, Unit = evt.Initiator };
            if (_d20Own <= 5) Log("Co-op: d20 chance: no answer from the host for " + evt.Initiator.CharacterName + " (" + D20Name(comp) + "); this copy draws its own");
            return true;
        }

        /// <summary>Postfix on ModifyD20.OnEventAboutToTrigger (via Hooks): the host sends whether the chance passed; a joined copy puts back what it changed.</summary>
        public void D20After(ModifyD20 comp, RuleRollD20 evt, D20State state)
        {
            if (comp == null) return;
            if (state != null && state.Restore) { comp.WithChance = true; return; }
            Session session = Session;
            if (session == null || evt == null || evt.Initiator == null || D20RollField == null || !D20On) return;
            bool applied;
            try { applied = ReferenceEquals(D20RollField.GetValue(comp), evt); } catch (System.Exception) { return; }
            if (session.Mode == SessionMode.Host)
            {
                if (!comp.WithChance) return;
                session.DecideHost.Decide(Decisions.D20Chance, D20chance.Subject(evt.Initiator.UniqueId, D20Name(comp)), D20chance.Value(applied), Time.realtimeSinceStartup);
                if (_d20Sent++ == 0) Log(D20chance.Line(evt.Initiator.CharacterName, D20Name(comp), applied));
            }
            else if (state != null && state.Occ >= 0) session.DecideStore.Own(Decisions.D20Chance, state.Subject, state.Occ, D20chance.Value(applied));
        }
#endif
    }
}
