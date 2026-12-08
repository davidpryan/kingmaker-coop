#if !COOP_STUBS
using System;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic.Buffs;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "dispelhost" part (switch "dispelhost", both copies). The rule and why: src/Dispelres.cs.
    // Hooks (src/Main.cs, owner "dispelhost"): prefix and postfix on RuleDispelMagic.OnTrigger(RulebookEventContext), and
    // prefixes on Buff.Remove() and AreaEffectEntityData.ForceEnd(), which skip only while a joined copy is inside the
    // rule and the host has not said "success" for it. [IL] OnTrigger sets DC, CasterLevel, CheckRoll = d20 and, on
    // Success, calls Buff.Remove() and AreaEffectEntityData.ForceEnd() itself (CheckType 0 removes at once with no roll).
    // Host: after the rule, the result goes out. Joined copy: asks in the prefix (never waits); no answer = nothing removed
    // here (the host's buff list corrects), its own result is kept and compared when the host's comes.
    public partial class GameBridge
    {
        public int DsSeen, DsNoSubject, DsSent, DsOwn, DsBlocked;
        bool _dsOpen, _dsAllow, _dsClient; int _dsFrame; string _dsSubject; long _dsOcc;

        static bool DispelhostOn { get { return FeatureSwitches.On(FeatureSwitches.DispelHost); } }

        string DispelSubject(RuleDispelMagic rule)
        {
            if (rule.Initiator == null) return null;
            string what;
            if (rule.Buff != null) what = rule.Buff.Blueprint != null ? rule.Buff.Blueprint.AssetGuid : "buff";
            else if (rule.AreaEffect != null && rule.AreaEffect.Blueprint != null)
            {
                Vector3 p = rule.AreaEffect.Position;
                UnitEntityData c = rule.AreaEffect.Context != null ? rule.AreaEffect.Context.MaybeCaster : null;
                what = Areadecide.AreaKey(rule.AreaEffect.Blueprint.AssetGuid, c != null ? HostId(c) : null, p.x, p.z);
            }
            else return null;
            UnitEntityData target = rule.Target ?? (rule.Buff != null ? rule.Buff.Owner.Unit : null);
            return Dispelres.Subject(HostId(rule.Initiator), target != null ? HostId(target) : null, what);
        }

        public void DispelBefore(RuleDispelMagic rule)
        {
            _dsOpen = false; _dsAllow = true; _dsClient = false; _dsSubject = null;
            DsSeen++;
            if (!DispelhostOn || rule == null || Session == null) return;
            if (Session.Mode == SessionMode.Host) { _dsOpen = Session.PlayerCount > 1; return; }
            if (Session.Mode != SessionMode.Client || !Main.HostDecidesOutcomes || Session.DecideStore == null) return;
            string subject = DispelSubject(rule);
            if (subject == null) return;
            DecisionAnswer a = Session.DecideStore.Ask(Dispelres.Domain, subject, false, 0, Time.realtimeSinceStartup);
            _dsSubject = subject; _dsOcc = a.Occ; _dsOpen = true; _dsClient = true; _dsFrame = Time.frameCount;
            bool? host = a.Verdict == DecisionVerdict.Use ? Dispelres.Parse(a.Value) : null;
            if (a.Verdict == DecisionVerdict.Use && host == null) Session.DecideStore.Unforced(Dispelres.Domain, subject, a.Occ, "not a dispel result");
            _dsAllow = Dispelres.AllowRemoval(host);
            _dsHost = host;
        }
        bool? _dsHost;

        public void DispelAfter(RuleDispelMagic rule)
        {
            if (!_dsOpen || rule == null || Session == null) return;
            bool client = _dsClient;
            _dsOpen = false; _dsClient = false; _dsAllow = true;
            if (Session.Mode == SessionMode.Host)
            {
                string subject = DispelSubject(rule);
                if (subject == null) DsNoSubject++;
                if (subject != null && Session.DecideHost != null) { Session.DecideHost.Decide(Dispelres.Domain, subject, Dispelres.Value(rule.Success), Time.realtimeSinceStartup); DsSent++; }
                return;
            }
            if (!client || _dsSubject == null) return;
            if (_dsHost == null) { DsOwn++; Session.DecideStore.Own(Dispelres.Domain, _dsSubject, _dsOcc, Dispelres.Value(rule.Success)); Once("dispel-own", "Co-op: a dispel resolved here before the host's result came; nothing was removed here, the host's buff list decides (first time this session)"); }
        }

        /// <summary>Prefix on Buff.Remove and AreaEffectEntityData.ForceEnd: false = skipped (a joined copy inside a dispel the host has not confirmed).</summary>
        public bool DispelRemovalAllowed() { bool block = _dsOpen && _dsClient && !_dsAllow && _dsFrame == Time.frameCount; if (block) DsBlocked++; return !block; }   // the frame check: a rule that threw leaves the scope open
    }
}
#endif
