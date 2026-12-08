using System;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "dlgcross" (issue #148): in a shared conversation every player may click "continue" or an answer; a
    /// joined player's click is asked of the host. Clicks cross (the host's player was faster) or repeat (the first
    /// seemed to do nothing). This is the game-free part: what the host does with a request it cannot run, and when a
    /// joined copy holds a repeated click back.
    /// </summary>
    public static class DialogCross
    {
        public enum Verdict
        {
            /// <summary>The answer is offered at the current line: run it.</summary>
            Run,
            /// <summary>"Continue" or "exit" for a line the host has already left: the wish is fulfilled; say nothing.</summary>
            Quiet,
            /// <summary>Not run; the asking player is told why.</summary>
            Refuse,
        }

        public const string OverReason = "the conversation is over on the host";
        public const string MovedOnReason = "the conversation moved on: that answer is no longer offered on the host";
        public const string AlreadyAnsweredReason = "the host had already answered this line";
        public const string NotOfferedReason = "that answer is not offered on the host at this line";

        /// <summary>How long a joined copy lets the host's last answer close the conversation by itself before it steps in.</summary>
        public const double EndAfterAnswerSeconds = 4;
        /// <summary>The same when no answer was played just before: the host ended it some other way (#235).</summary>
        public const double EndAloneSeconds = 0.5;

        /// <summary>
        /// Joined copy (#235): the time (on the same clock as the arguments) from which a conversation still open here
        /// is closed after the host's end. <paramref name="endSince"/>: when the end's turn came; <paramref name="answerPlayedAt"/>:
        /// when the host's last answer was played here. An exit answer normally closes it here too, so an end that
        /// follows an answer waits EndAfterAnswerSeconds from that answer; an end with no answer shortly before it
        /// (the host's StopDialog without an answer) waits only EndAloneSeconds. Never later than before #235.
        /// </summary>
        public static double EndCloseAt(double endSince, double answerPlayedAt)
        {
            double alone = endSince + EndAloneSeconds;
            if (answerPlayedAt > endSince || endSince - answerPlayedAt >= EndAfterAnswerSeconds) return alone;
            return Math.Min(endSince + EndAfterAnswerSeconds, Math.Max(alone, answerPlayedAt + EndAfterAnswerSeconds));
        }

        /// <summary>
        /// Host: what to do with a joined player's request. <paramref name="quietCrossing"/> is the feature switch: off
        /// gives the behaviour before #148 (every request that cannot be run is refused with the old wording).
        /// </summary>
        public static Verdict Host(bool answerKnown, bool conversationOpen, bool cueIsCurrent, bool systemAnswer, bool offered, bool quietCrossing, out string reason)
        {
            return Host(answerKnown, conversationOpen, cueIsCurrent, systemAnswer, offered, quietCrossing, false, out reason);
        }

        /// <summary>
        /// The same, knowing whether the asking player is only a suggester (thread "dlgspeaker" on and another player
        /// picks the answers in this conversation). A suggester's real answer for a line the host has left crossed the
        /// speaker's pick: it was only ever a suggestion, so it is dropped with a log line on the host and no refusal
        /// (D9). Before, it was refused with <see cref="AlreadyAnsweredReason"/>, which named the wrong player.
        /// </summary>
        public static Verdict Host(bool answerKnown, bool conversationOpen, bool cueIsCurrent, bool systemAnswer, bool offered, bool quietCrossing, bool fromSuggester, out string reason)
        {
            reason = null;
#if COOP_MUT
            if (Mut.On("dlg_not_offered_runs") && answerKnown && conversationOpen && cueIsCurrent) return Verdict.Run;
            if (Mut.On("dlg_stale_cue_runs") && answerKnown && conversationOpen && (systemAnswer || offered)) return Verdict.Run;
#endif
            if (answerKnown && conversationOpen && cueIsCurrent && (systemAnswer || offered)) return Verdict.Run;
            if (!quietCrossing)
            {
                reason = conversationOpen ? MovedOnReason : OverReason;
                return Verdict.Refuse;
            }
            // "Go on" for a line that is no longer the host's (or a conversation that has ended there): already done.
            if (answerKnown && systemAnswer && (!conversationOpen || !cueIsCurrent)) return Verdict.Quiet;
            // A suggestion that crossed the speaker's pick: the line moved on, nothing to suggest any more (D9).
#if COOP_MUT
            if (!Mut.On("dlgcross_crossed_suggestion_refused"))
#endif
            if (fromSuggester && answerKnown && conversationOpen && !cueIsCurrent) return Verdict.Quiet;
            if (!conversationOpen) reason = OverReason;
            else if (!cueIsCurrent) reason = AlreadyAnsweredReason;
            else reason = NotOfferedReason;   // the same line, but this answer is not among the host's (or is unknown there)
            return Verdict.Refuse;
        }
    }

    /// <summary>
    /// Joined copy: after a request for a line was sent, another click at the same line is held back until the line
    /// changes or RepeatSeconds pass (the first is still on its way: one round trip plus the step delay).
    /// </summary>
    public sealed class DialogAskGate
    {
        public const double RepeatSeconds = 2;
        string _cue;
        double _at = -1000;

        /// <summary>Requests sent on.</summary>
        public int Sent { get; private set; }
        /// <summary>Repeated clicks held back.</summary>
        public int Held { get; private set; }

        /// <summary>True: send the request for this line now. False: one for the same line went out less than RepeatSeconds ago.</summary>
        public bool Due(string cue, double now)
        {
            cue = cue ?? "";
            if (_cue == cue && now - _at < RepeatSeconds && now >= _at) { Held++; return false; }
            _cue = cue; _at = now; Sent++;
            return true;
        }

        /// <summary>The conversation ended or a new session began: the next click is sent whatever the line.</summary>
        public void Forget() { _cue = null; _at = -1000; }
    }
}
