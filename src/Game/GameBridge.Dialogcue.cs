#if !COOP_STUBS
using System.Collections.Generic;
using Kingmaker.DialogSystem;
using Kingmaker.DialogSystem.Blueprints;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "dialogcue" part (switch "dialogcue", both copies). The rule and why: src/Dialogcue.cs.
    // Hook (src/Main.cs, owner "dialogcue"): prefix and postfix on CueSelection.Select(). [IL] Select walks Cues, keeps those
    // that can show (CanShow), returns the first for Strategy First (0), or Cues[Random.Range(0, count)] for Random (1).
    // Only Random is touched. Host: the pick goes out. Joined copy: the host's cue is returned when it is among the
    // showable ones (the original is skipped); otherwise its own pick is kept and told to the store.
    public partial class GameBridge
    {
        public int DcSent, DcUsed, DcOwn;   // rolls-stats (src/Game/GameBridge.Botrolls.cs)
        string _dcSubject; long _dcOcc; bool _dcClientOwn, _dcHost;

        static bool DialogcueOn { get { return FeatureSwitches.On(FeatureSwitches.DialogCue); } }

        static string DcSubject(CueSelection sel)
        {
            string first = null;
            if (sel.Cues != null) foreach (BlueprintCueBase c in sel.Cues) if (c != null) { first = c.AssetGuid; break; }
            return Dialogcue.Subject(first, sel.Cues != null ? sel.Cues.Count : 0);
        }

        /// <summary>Prefix: true = run the game's own pick; false = <paramref name="result"/> is the host's cue.</summary>
        public bool DialogcueBefore(CueSelection sel, ref BlueprintCueBase result)
        {
            _dcClientOwn = false; _dcHost = false; _dcSubject = null;
            if (!DialogcueOn || sel == null || (int)sel.Strategy != 1 || Session == null) return true;
            if (Session.Mode == SessionMode.Host) { _dcHost = Session.PlayerCount > 1; return true; }
            if (Session.Mode != SessionMode.Client || !Main.HostDecidesOutcomes || Session.DecideStore == null) return true;
            string subject = DcSubject(sel);
            if (subject == null) return true;
            DecisionAnswer a = Session.DecideStore.Ask(Dialogcue.Domain, subject, false, 0, Time.realtimeSinceStartup);
            if (a.Verdict == DecisionVerdict.Use)
            {
                var guids = new List<string>(); var cues = new List<BlueprintCueBase>();
                foreach (BlueprintCueBase c in sel.Cues) if (c != null && c.CanShow()) { guids.Add(c.AssetGuid); cues.Add(c); }
                int i = Dialogcue.IndexOf(guids.ToArray(), a.Value);
                if (i >= 0)
                {
                    result = cues[i]; DcUsed++;
                    Once("dcue-use", Decisions.Line(Dialogcue.Domain, subject, a.Occ, "taking the host's random conversation cue (first time this session)"));
                    return false;
                }
                Session.DecideStore.Unforced(Dialogcue.Domain, subject, a.Occ, "the host's cue is not one this copy can show");
            }
            _dcSubject = subject; _dcOcc = a.Occ; _dcClientOwn = true;
            return true;
        }

        public void DialogcueAfter(CueSelection sel, BlueprintCueBase result)
        {
            if (sel == null || Session == null) return;
            if (_dcHost)
            {
                _dcHost = false;
                string subject = DcSubject(sel);
                if (subject != null && result != null && Session.DecideHost != null) { Session.DecideHost.Decide(Dialogcue.Domain, subject, result.AssetGuid, Time.realtimeSinceStartup); DcSent++; }
                else if (subject != null && Session.DecideHost != null) Session.DecideHost.DecideSkip(Dialogcue.Domain, subject, Time.realtimeSinceStartup);
                return;
            }
            if (!_dcClientOwn || _dcSubject == null) return;
            _dcClientOwn = false;
            if (result != null) { DcOwn++; Session.DecideStore.Own(Dialogcue.Domain, _dcSubject, _dcOcc, result.AssetGuid); }
        }
    }
}
#endif
