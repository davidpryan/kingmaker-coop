#if !COOP_STUBS
using System;
using Kingmaker.EntitySystem.Entities;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "areahost" part (issue #368 step 2, first part; switch "areahost", opt-in, both copies).
    // The rule and why: src/Areadecide.cs. Hooks (src/Main.cs, owner "areahost"): a prefix and a postfix on the private
    // AreaEffectEntityData.TryOvercomeSpellResistance(UnitEntityData unit).
    //
    // Host (postfix): the first result per area and unit (the game keeps it in m_SR and never rolls again for that
    // pair) goes out as a decision in domain "areasr".
    // Joined copy (prefix): a pair settled before answers as before; otherwise the store is asked: the host's result
    // is used (and kept for the area's life), "hold" keeps the unit outside the area this tick (the game asks again on
    // its next tick, since the unit did not enter), "roll own" lets the game roll and the postfix tells the store the
    // result. Only areas whose blueprint has SpellResistance and whose caster is known: the game itself answers "overcome"
    // without a roll for the others, and so does this copy.
    //
    // Game members used (2.1.7b member lists and IL; nothing here has run in the game): AreaEffectEntityData
    // TryOvercomeSpellResistance(UnitEntityData unit) (private, bool; rolls RuleSpellResistanceCheck once per unit and
    // keeps it in m_SR; called only from UpdateSingleUnit before the unit is added to m_UnitsInside), public Blueprint
    // (BlueprintAbilityAreaEffect, public field SpellResistance), Context.MaybeCaster, Position, UniqueId.
    // GUESSED: that skipping the method (no m_SR entry) is harmless: the game reads m_SR only inside this method.
    public partial class GameBridge
    {
        readonly AreaSrTable _areaSr = new AreaSrTable();

        static bool AreahostOn { get { return FeatureSwitches.On(FeatureSwitches.AreaHost); } }

        static bool AreaSrApplies(AreaEffectEntityData area)
        {
            return area != null && area.Blueprint != null && area.Blueprint.SpellResistance && area.Context != null && area.Context.MaybeCaster != null;
        }

        string AreaSrSubject(AreaEffectEntityData area, UnitEntityData unit)
        {
            Vector3 p = area.Position;
            return Areadecide.Subject(Areadecide.AreaKey(area.Blueprint.AssetGuid, HostId(area.Context.MaybeCaster), p.x, p.z), HostId(unit));
        }

        /// <summary>Joined copy, from the prefix: the answer to force, or null to let the game roll.</summary>
        public bool? AreaSrAnswer(AreaEffectEntityData area, UnitEntityData unit)
        {
            if (!AreahostOn || !Main.HostDecidesOutcomes || unit == null || !AreaSrApplies(area)) return null;
            Session session = Session;
            if (session == null || session.Mode != SessionMode.Client || session.DecideStore == null) return null;
            bool known;
            if (_areaSr.TryGet(area.UniqueId, unit.UniqueId, out known)) return known;
            string subject = AreaSrSubject(area, unit);
            if (subject == null) return null;
            DecisionAnswer a = session.DecideStore.Ask(Areadecide.Domain, subject, true, Areadecide.WaitSeconds, Time.realtimeSinceStartup);
            if (a.Verdict == DecisionVerdict.Hold) return false;   // stays outside this tick; asked again next tick
            if (a.Verdict == DecisionVerdict.Use)
            {
                bool? v = Areadecide.Parse(a.Value);
                if (v == null) { session.DecideStore.Unforced(Areadecide.Domain, subject, a.Occ, "not a spell resistance result"); _areaSr.ExpectOwn(area.UniqueId, unit.UniqueId, subject, a.Occ); return null; }
                _areaSr.Set(area.UniqueId, unit.UniqueId, v.Value);
                Once("areasr-use", Decisions.Line(Areadecide.Domain, subject, a.Occ, "taking the host's spell resistance result (" + (v.Value ? "overcome" : "resisted") + "; first time this session)"));
                return v.Value;
            }
            _areaSr.ExpectOwn(area.UniqueId, unit.UniqueId, subject, a.Occ);
            return null;
        }

        /// <summary>From the postfix: the host sends its first result per pair; a joined copy that rolled its own tells the store.</summary>
        public void AreaSrAfter(AreaEffectEntityData area, UnitEntityData unit, bool result)
        {
            if (!AreahostOn || unit == null || !AreaSrApplies(area)) return;
            Session session = Session;
            if (session == null) return;
            if (session.Mode == SessionMode.Host)
            {
                bool sent;
                if (_areaSr.TryGet(area.UniqueId, unit.UniqueId, out sent)) return;
                _areaSr.Set(area.UniqueId, unit.UniqueId, result);
                string subject = AreaSrSubject(area, unit);
                if (subject == null || session.DecideHost == null) return;
                if (session.PlayerCount > 1) session.DecideHost.Decide(Areadecide.Domain, subject, Areadecide.Value(result), Time.realtimeSinceStartup);
                return;
            }
            if (session.Mode != SessionMode.Client || session.DecideStore == null) return;
            string own; long occ;
            if (!_areaSr.TakeOwn(area.UniqueId, unit.UniqueId, out own, out occ)) return;
            _areaSr.Set(area.UniqueId, unit.UniqueId, result);
            session.DecideStore.Own(Areadecide.Domain, own, occ, Areadecide.Value(result));
        }
    }
}
#endif
