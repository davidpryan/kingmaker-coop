#if !COOP_STUBS
using System;
using System.Linq;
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
    // With the host's answer (review 2026-12-08, low on 674): a prefix on RuleDispelMagic.get_Success (no setter; [guess]
    // computed from CheckRoll, CasterLevel, Bonus and DC) reports the host's result for that rule object during its frame,
    // so the rule's own removal and ContextActionDispelMagic's OnSuccess/OnFail, dispel-failed trigger and "stop after
    // the first removed" follow the host ([guess] both read Success; members only, no IL read for this). If the buff is
    // still there after a host success (the getter could not be patched or was inlined, or the rule removes by another
    // path), the postfix removes it with Buff.Remove()/ForceEnd() itself. Any failure: once-log, today's behaviour.
    public partial class GameBridge
    {
        public int DsSeen, DsNoSubject, DsSent, DsOwn, DsBlocked;   // rolls-stats (src/Game/GameBridge.Botrolls.cs)
        bool _dsOpen, _dsAllow, _dsClient; int _dsFrame; string _dsSubject; long _dsOcc;
        object _dsRule; bool _dsOwnRead; bool _dsForceBroken;   // the joined copy's rule whose Success is the host's (object: coretypes)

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
            _dsOpen = false; _dsAllow = true; _dsClient = false; _dsSubject = null; _dsRule = null; _dsHost = null;
            if (!DispelhostOn || rule == null || Session == null) return;
            DsSeen++;
            if (Session.Mode == SessionMode.Host) { _dsOpen = Session.PlayerCount > 1; return; }
            if (Session.Mode != SessionMode.Client || !Main.HostDecidesOutcomes || Session.DecideStore == null) return;
            string subject = DispelSubject(rule);
            if (subject == null) { DsNoSubject++; return; }
            DecisionAnswer a = Session.DecideStore.Ask(Dispelres.Domain, subject, false, 0, Time.realtimeSinceStartup);
            _dsSubject = subject; _dsOcc = a.Occ; _dsOpen = true; _dsClient = true; _dsFrame = Time.frameCount;
            bool? host = a.Verdict == DecisionVerdict.Use ? Dispelres.Parse(a.Value) : null;
            if (a.Verdict == DecisionVerdict.Use && host == null) Session.DecideStore.Unforced(Dispelres.Domain, subject, a.Occ, "not a dispel result");
            _dsAllow = Dispelres.AllowRemoval(host);
            _dsHost = host;
            if (host != null) _dsRule = rule;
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
                if (subject != null && Session.DecideHost != null) { Session.DecideHost.Decide(Dispelres.Domain, subject, Dispelres.Value(rule.Success), Time.realtimeSinceStartup); DsSent++; }
                return;
            }
            if (!client || _dsSubject == null) return;
            if (_dsHost != null) { DispelFollowHost(rule); return; }
            if (_dsHost == null) { DsOwn++; Session.DecideStore.Own(Dispelres.Domain, _dsSubject, _dsOcc, Dispelres.Value(rule.Success)); Once("dispel-own", "Co-op: a dispel resolved here before the host's result came; nothing was removed here, the host's buff list decides (first time this session)"); }
        }

        /// <summary>Joined copy, after a rule the host answered: remove what the host removed if the game's own path did not; log a difference once.</summary>
        void DispelFollowHost(RuleDispelMagic rule)
        {
            try
            {
                bool own;
                _dsOwnRead = true;
                try { own = rule.Success; } finally { _dsOwnRead = false; }
                Dispelres.Follow f = Dispelres.Compare(_dsHost, own);
                if (f == Dispelres.Follow.HostRemoved) Once("dispel-hostremoved", "Co-op: a dispel failed here but succeeded on the host; the host's result is used here (first time this session)");
                else if (f == Dispelres.Follow.HostKept) Once("dispel-hostkept", "Co-op: a dispel succeeded here but failed on the host; the host's result is used here (first time this session)");
                if (_dsForceBroken) return;
                bool stillThere;
                if (rule.Buff != null) stillThere = !rule.Buff.IsDisposed && rule.Buff.Owner != null && rule.Buff.Owner.Buffs.Enumerable.Contains(rule.Buff);
                else if (rule.AreaEffect != null) stillThere = !rule.AreaEffect.IsEnded;
                else return;
                if (!Dispelres.RemoveHere(_dsHost, stillThere)) return;
                Once("dispel-removehere", "Co-op: the host's dispel success did not remove the buff through the game's rule here; the mod removed it itself (first time this session)");
                if (rule.Buff != null) rule.Buff.Remove(); else rule.AreaEffect.ForceEnd();
            }
            catch (Exception ex)
            {
                _dsForceBroken = true;
                Once("dispel-follow-failed", "Co-op: following the host's dispel result failed here; from now on only removals the host did not make are blocked (the host's buff list corrects the rest): " + ex.Message);
            }
            // _dsRule stays set for the rest of the frame: ContextActionDispelMagic reads Success after the rule returns.
        }

        /// <summary>Prefix on RuleDispelMagic.get_Success: the host's result for the joined copy's answered rule during its frame; null = the game's own.</summary>
        public bool? DispelReportedSuccess(object rule)
        {
            if (_dsOwnRead || _dsForceBroken || _dsRule == null || !ReferenceEquals(rule, _dsRule)) return null;
            if (_dsFrame != Time.frameCount || _dsHost == null) { _dsRule = null; return null; }
            return Dispelres.Reported(_dsHost, false);
        }

        /// <summary>Prefix on Buff.Remove and AreaEffectEntityData.ForceEnd: false = skipped (a joined copy inside a dispel the host has not confirmed).</summary>
        public bool DispelRemovalAllowed() { bool ok = !(_dsOpen && _dsClient && !_dsAllow && _dsFrame == Time.frameCount); if (!ok) DsBlocked++; return ok; }   // the frame check: a rule that threw leaves the scope open
    }
}
#endif
