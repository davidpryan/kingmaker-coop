using Kingmaker.RuleSystem.Rules;

namespace KingmakerCoop
{
    // Part of GameBridge: "dlgdecide" (#433 step 4, switch "dlgdecide", opt-in, both copies). A skill check inside a
    // mirrored conversation used to take the next "dialog.check" result that had come (a FIFO across all checks of the
    // conversation; a missing one made this copy roll its own silently, and a late one then answered the next check:
    // the shift of #429). With the switch on, the host sends each such result on the host decision channel (domain
    // "dlgcheck"), keyed by conversation, cue and skill (Decisions.DialogSubject) and the run of that key; a joined copy
    // takes the result for its own run of the same key, or rolls its own, logs and counts it, and compares a result
    // that comes later (and drops it). Both copies count every check whether the switch is on or off, as in step 3.
    // A check cannot wait: it runs inside the game's answer or cue handling.
    public partial class GameBridge
    {
        static bool DlgDecideOn { get { return FeatureSwitches.On(FeatureSwitches.DialogDecide); } }
        string _dlgDecideSubject;
        long _dlgDecideOcc = -1;
        bool _dlgDecideForced;
        int _dlgDecideOwnSaid;

        string DlgDecideSubject(RuleSkillCheck check)
        {
            var d = Dialogs;
            return Decisions.DialogSubject(d != null ? GuidOf(d.Dialog) : "", d != null ? GuidOf(d.CurrentCue) : "", check.StatType.ToString());
        }

        /// <summary>Joined copy, before a check in a conversation: true when the channel handled it (the old FIFO is not used).</summary>
        bool DlgDecideBefore(RuleSkillCheck check)
        {
            string subject = DlgDecideSubject(check);
            _dlgDecideSubject = subject; _dlgDecideOcc = -1; _dlgDecideForced = false;
            if (!DlgDecideOn) { Session.DecideStore.Pass(Decisions.DlgCheck, subject); return false; }
            DecisionAnswer a = Session.DecideStore.Ask(Decisions.DlgCheck, subject, false, 0, UnityEngine.Time.realtimeSinceStartup);
            _dlgDecideOcc = a.Occ;
            if (a.Verdict != DecisionVerdict.Use) return true;   // rolls its own; AfterSkillCheck keeps the value
            check.EnsureSuccess = a.Value == "1";
            _dlgDecideForced = true;
            ChecksForced++;
            Log("Skill check " + check.StatType + " in the conversation: taking the host's result for run " + a.Occ + " of this cue (" + (a.Value == "1" ? "passed" : "failed") + ")");
            return true;
        }

        /// <summary>Joined copy, after the check: its own roll is kept for the comparison; a forced result the die overruled is counted.</summary>
        void DlgDecideAfterClient(RuleSkillCheck check)
        {
            if (_dlgDecideOcc < 0 || _dlgDecideSubject == null) return;
            string mine = check.IsPassed ? "1" : "0";
            if (_dlgDecideForced) { if ((check.EnsureSuccess == true) != check.IsPassed) Session.DecideStore.Unforced(Decisions.DlgCheck, _dlgDecideSubject, _dlgDecideOcc, "a natural 1 or 20 decides here"); }
            else
            {
                Session.DecideStore.Own(Decisions.DlgCheck, _dlgDecideSubject, _dlgDecideOcc, mine);
                if (_dlgDecideOwnSaid++ < 20) Log("Co-op: conversation check " + check.StatType + ": no result from the host for this cue yet; this copy rolled its own (" + (check.IsPassed ? "passed" : "failed") + ")");
            }
            _dlgDecideOcc = -1; _dlgDecideSubject = null;
        }

        /// <summary>Host, after a check in a conversation: true when the channel sent it (the old "dialog.check" is not sent).</summary>
        bool DlgDecideAfterHost(RuleSkillCheck check)
        {
            string subject = DlgDecideSubject(check);
            if (!DlgDecideOn) { Session.DecideHost.Count(Decisions.DlgCheck, subject); return false; }
            Session.DecideHost.Decide(Decisions.DlgCheck, subject, check.IsPassed ? "1" : "0", UnityEngine.Time.realtimeSinceStartup);
            ChecksSent++;
            Log("Skill check " + check.StatType + " in the conversation " + (check.IsPassed ? "passed" : "failed") + "; telling the others (host decision channel)");
            return true;
        }
    }
}
