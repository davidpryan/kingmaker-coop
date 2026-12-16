using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Test bot: which answer "answer check|fresh" takes, and what a host's "answer" says when switch "dlgspeaker" makes it
    /// only a suggestion. Game-free; the game part is the "answer" action in src/Game/GameBridge.cs.
    ///
    /// Rerun of 2026-12-14 (ch7-word-battle, ch7-prize-choice, ch7-storyteller, ch1-end-chapter-switch): each scenario gave
    /// the main character to a joined player and opened the conversation with "dialog-open", whose initiator is the main
    /// character, so that player picked the answers (dlgspeaker, decision D1) and every "H answer" was a suggestion that
    /// ran nothing. The steps still said "ok: chose ..." (or failed 60-120 tries later with "still open"); a ShowOnce
    /// answer (LK_FinalDungeon_FinalDialog Answer_0008, OlegDialog_OTPnormal Answer_0020) was still offered after being
    /// "chosen". Now a host answer that is only a suggestion says so, and fails at once where the step needs it to run
    /// ("until-closed", "walk").
    ///
    /// Separately, "answer 0 until-closed" can go round a hub list for ever (Collector_FinalDungeon_dialog: Answer_0014 ->
    /// Cue_0015 -> the same AnswersList_0003), and "answer check" took the same check answer each time. "fresh" takes the
    /// first answer not chosen yet in this conversation, then one that ends it (no next cue), then the last; "check"
    /// prefers a check answer not chosen yet, then does what "fresh" does.
    ///
    /// Hollow-pass round of 2026-12-16 (spawn-dialog, dialog-cue: "no conversation is open here" at the joined player's
    /// answer): "answer 0" between two steps took an answer that ended the conversation, so the steps after it had nothing to
    /// answer. "stay" takes an answer that leads on (has a next cue), not chosen yet if there is one; only when every answer
    /// ends the conversation does it take what "fresh" takes. "answer seek" on a line that offers only the game's Continue
    /// (Oleg's Dialogue_Start-NEW_Oleg-Tuskgutter: two lines before its answers) continues when the line's own next cues
    /// lead to what it seeks (<see cref="SeekOrContinue"/>), and says "fail: not yet" so "retry" walks on.
    /// </summary>
    public static class Answerpick
    {
        public struct Option
        {
            /// <summary>The answer leads to a skill check (a BlueprintCheck among its next cues).</summary>
            public bool Check;
            /// <summary>Chosen before in this conversation (DialogController.LocalSelectedAnswers).</summary>
            public bool Chosen;
            /// <summary>No next cue: choosing it ends the conversation.</summary>
            public bool Ends;
        }

        /// <summary>The modes this class decides; any other word is not one of them.</summary>
        public static bool IsMode(string word) { return word == "check" || word == "fresh" || word == "stay"; }

        /// <summary>The index to take, or -1 when nothing is offered.</summary>
        public static int Pick(string mode, IList<Option> options)
        {
            if (options == null || options.Count == 0) return -1;
            if (mode == "check")
                for (int i = 0; i < options.Count; i++) if (options[i].Check && !options[i].Chosen) return i;
            if (mode == "stay")
            {
                for (int i = 0; i < options.Count; i++) if (!options[i].Ends && !options[i].Chosen) return i;
                for (int i = 0; i < options.Count; i++) if (!options[i].Ends) return i;
            }
            for (int i = 0; i < options.Count; i++) if (!options[i].Chosen) return i;
            for (int i = 0; i < options.Count; i++) if (options[i].Ends) return i;
            return options.Count - 1;
        }

        /// <summary>"answer seek": what <see cref="SeekOrContinue"/> answers when the game's Continue is to be taken.</summary>
        public const int SeekContinue = -2;

        /// <summary>
        /// "answer seek <kind>": <paramref name="seekPick"/> is the answer nearest to the kind (-1 none). When none leads there
        /// and the only offer is the game's Continue (<paramref name="onlyContinue"/>), the line's own next cues are measured
        /// instead (<paramref name="viaContinue"/>, int.MaxValue for none): reachable, take the Continue (SeekContinue).
        /// </summary>
        public static int SeekOrContinue(int seekPick, bool onlyContinue, int viaContinue)
        {
            if (seekPick >= 0) return seekPick;
            return onlyContinue && viaContinue != int.MaxValue ? SeekContinue : -1;
        }

        /// <summary>The words a result line has when the host's answer was only a suggestion (TestBot.RetryNever looks for them).</summary>
        public const string SuggestionWords = "only a suggestion here";

        /// <summary>
        /// The host's "answer" when another player picks the answers. mustRun: the step needs the answer to run
        /// ("until-closed", "walk"), so it fails and nothing is chosen; else the click is made and shown as a suggestion.
        /// </summary>
        public static string SuggestionResult(string answer, string speaker, bool mustRun)
        {
            string why = "'" + answer + "' is " + SuggestionWords + ": " + speaker + " picks the answers in this conversation (switch dlgspeaker; the character that began it is theirs";
            return mustRun
                ? "fail: " + why + "); nothing chosen. Hand it over first ('H dlgspeaker hand host') or answer from that copy"
                : "ok: " + why + "); shown as the host's suggestion, not run";
        }
    }
}
