using System;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "dlgcross" part (issue #148). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // A joined player's click in a conversation is asked of the host (dialog.ask) and comes back a round trip plus
    // 0.4 s later. When the host's player clicked first, or the joined player clicked twice, the host found the
    // conversation past that line and answered with a refusal shown as a warning, although nothing was wrong. Now
    // the host drops a crossed "continue"/"exit" with a log line and no refusal, words the refusal of a real answer
    // as information, and a joined copy sends one request per line in 2 s. Switch "dlgcross"; off: as before.
    // The decisions are in src/Dlgcross.cs.
    public partial class GameBridge
    {
        readonly DialogAskGate _dlgcrossGate = new DialogAskGate();
        int _dlgcrossQuiet, _dlgcrossMark;

        /// <summary>
        /// Host, from the dialog.ask handler, for a request that cannot be run: the reason to refuse with, or null when
        /// nothing is said (a crossed "continue").
        /// </summary>
        string DlgcrossHostReason(bool answerKnown, bool systemAnswer, bool conversationOpen, bool cueIsCurrent, string answerName, int fromPlayer)
        {
            string reason;
            bool suggester = DlgspeakerIsSuggester(fromPlayer);   // thread "dlgspeaker": this player's real answers are suggestions (D9)
            DialogCross.Verdict verdict = DialogCross.Host(answerKnown, conversationOpen, cueIsCurrent, systemAnswer, false, FeatureSwitches.On(FeatureSwitches.DlgCross), suggester, out reason);
            if (verdict != DialogCross.Verdict.Quiet) return reason ?? DialogCross.MovedOnReason;
            _dlgcrossQuiet++;
            if (suggester && !systemAnswer)
            {
                Log("Co-op: " + Session.PlayerName(fromPlayer) + "'s suggestion '" + answerName + "' arrived after " + Session.PlayerName(_dlgspeaker.Speaker) + " already picked; dropped, nothing said (" + _dlgcrossQuiet + " crossed so far)");
                return null;
            }
            FeedbackSay("dlgcross-quiet", "Co-op: '" + answerName + "' asked for by " + Session.PlayerName(fromPlayer) + " for a line the host has already left; nothing to do, nothing said (" + _dlgcrossQuiet + " so far)");
            return null;
        }

        /// <summary>Joined copy, from OnDialogAnswer: false when a request for this line went out less than 2 s ago.</summary>
        bool DlgcrossAskDue(string cue, string answerName)
        {
            if (!FeatureSwitches.On(FeatureSwitches.DlgCross)) return true;
            if (_dlgcrossGate.Due(cue, Time.realtimeSinceStartup)) return true;
            FeedbackSay("dlgcross-held", "Co-op: '" + answerName + "' clicked again at the same line within " + DialogAskGate.RepeatSeconds + " s; the first request is on its way to the host, this one is not sent");
            return false;
        }

        /// <summary>
        /// Bot: "dlgcross-mark" (remembers the refusals received so far), "dlgcross-quiet" (fails when a refusal other
        /// than "the host had already answered this line" arrived since the mark; says what was dropped and held).
        /// </summary>
        string DlgcrossBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "dlgcross-mark" && w[0] != "dlgcross-quiet")) return null;
            if (session == null || session.Mode == SessionMode.Offline) return "fail: no session";
            if (w[0] == "dlgcross-mark") { _dlgcrossMark = session.RefusalsReceived; return "ok: " + _dlgcrossMark + " refusal(s) received so far"; }
            int since = session.RefusalsReceived - _dlgcrossMark;
            string said = since + " refusal(s) since the mark, crossed clicks dropped quietly on this copy as host " + _dlgcrossQuiet + ", repeated clicks held here " + _dlgcrossGate.Held + " of " + (_dlgcrossGate.Held + _dlgcrossGate.Sent);
            if (since == 0) return "ok: " + said;
            // #235: the host's answer may have ended the conversation (a merchant's first answer opens the trade): the
            // joined player's crossed answer is then refused as "over on the host", which is the same crossing.
            if (session.LastRefusal == DialogCross.OverReason) return "ok: " + said + "; the newest is the note '" + session.LastRefusal + "' (a real answer crossed with the host's answer that ended the conversation)";
            if (session.LastRefusal == DialogCross.AlreadyAnsweredReason) return "ok: " + said + "; the newest is the note '" + session.LastRefusal + "' (a real answer crossed)";
            return "fail: " + said + "; newest '" + session.LastRefusal + "'";
        }
    }
}
