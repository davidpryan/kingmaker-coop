using System;

namespace KingmakerCoop
{
    /// <summary>
    /// The test bot's "answer &lt;n&gt; if-open" after an earlier answer of this copy ended the conversation.
    /// PC run 2026-12-16 (job hollow68, main d968183c): six scenarios were HOLLOW on "H answer 0 if-open -> skip: no
    /// conversation is open here (an earlier answer ended it or opened the trade window)" (ch6-house-companions,
    /// ch1-stag-lord-choice, ch1-stag-lord-choice-4, dialog-cue, day-triggered-talk, spawn-dialog). A scenario that does not
    /// know how many answers a conversation takes writes a few "answer 0 if-open" lines; when the second answer already ends
    /// it, the third finds nothing, and that was counted as a skipped step although every answer the conversation had was
    /// given. "if-open" means "while it is still open"; a conversation this copy answered in that has ended since is the
    /// condition met, not a step that could not run.
    ///
    /// So: when this copy gave an answer within <see cref="Window"/> seconds and no conversation has been started by the bot
    /// since (dialog-open, talk, start-dialog, scene-talk, spawn-talk; and a new scenario), "if-open" with nothing open
    /// answers "ok: nothing left to answer: ...". A conversation that never opened (no answer given in it) still skips, so
    /// a scenario whose talk failed stays hollow. Game-free; game part in src/Game/GameBridge.cs ("answer").
    /// </summary>
    public sealed class Answerended
    {
        /// <summary>Seconds after the last answer in which a closed conversation counts as ended by it (scenarios wait 3-6 s between answers).</summary>
        public const double Window = 120;

        /// <summary>Bot actions that start a conversation: after one, an earlier conversation's end no longer counts.</summary>
        public static readonly string[] StartsTalk = { "dialog-open", "start-dialog", "talk", "scene-talk", "spawn-talk", "fresh-counters" };

        string _dialog;
        double _at = -1;

        /// <summary>This copy chose an answer in <paramref name="dialog"/> at <paramref name="now"/> (seconds).</summary>
        public void Answered(string dialog, double now) { _dialog = string.IsNullOrEmpty(dialog) ? "?" : dialog; _at = now; }

        /// <summary>Forget the last answer (a conversation was started, or a scenario begins).</summary>
        public void Reset() { _dialog = null; _at = -1; }

        /// <summary>Called with every bot action's first word: a conversation start forgets the last answer.</summary>
        public void Saw(string verb) { if (verb != null && Array.IndexOf(StartsTalk, verb) >= 0) Reset(); }

        /// <summary>The answer of "answer ... if-open" when no conversation is open: "ok: ..." when an answer of this copy
        /// ended one shortly before, else null (the caller skips as before).</summary>
        public string WhenNoneOpen(double now)
        {
            if (_dialog == null || now < _at || now - _at > Window) return null;
            return "ok: nothing left to answer: '" + _dialog + "' ended after this copy's answer " + (now - _at).ToString("0", System.Globalization.CultureInfo.InvariantCulture)
                + " s ago (or it opened the trade window)";
        }
    }
}
