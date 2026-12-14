namespace KingmakerCoop
{
    /// <summary>
    /// Full suite 2026-12-09 (ch1-fort-checks, ch1-stag-lord-choice: "expect-instep 30 -> differs (no state check arrived)"):
    /// a joined copy holds the host's state checks while a conversation or cutscene is open there, while the host's save is
    /// still arriving, and drops them while it is in another area (Session's MsgType.Digest case). An expect-instep asked
    /// then can only time out, and its answer said nothing about why. The answer now names the reason. Game-free.
    /// </summary>
    public static class Checkwait
    {
        /// <summary>The bot's report when no state check was judged since the expect-instep began.</summary>
        public const string NoCheck = "(no state check arrived)";

        /// <summary>Why the host's state checks are not judged on this copy now; "" when nothing holds them.</summary>
        public static string Why(bool joined, bool held, bool storyBusy, bool receivingSave, bool areaMismatch)
        {
            if (!joined) return "";
            if (areaMismatch) return "this copy is in another area than the host, so its state checks are not compared";
            if (held && storyBusy) return "a conversation or cutscene is open on this copy: the host's state check waits until it ends (end it before expect-instep)";
            if (held && receivingSave) return "the host's save is still arriving: its state check is judged after the load";
            if (held) return "the host's state check is held for a few quiet ticks after a conversation or a load";
            return "";
        }

        /// <summary>
        /// PC rerun 2026-12-14 (ch1-end-chapter-switch, its -4 table, ch7-prize-choice): the host sends no state check while a
        /// conversation or cutscene is open on its own copy, or while it is out of the game (Session's digest tick), so every
        /// joined copy answered "differs (no state check arrived)" with no reason: nothing was held there. After the chapter
        /// switch the party stood in Restov with the next conversation open ("where": mode Dialog on every copy) for the whole
        /// 90 s. The host's bot adds this reason to such an answer. "" when the host sends checks.
        /// </summary>
        public static string HostWhy(bool inGame, bool storyBusy)
        {
            if (!inGame) return "the host is not in a game, so it sends no state check";
            if (storyBusy) return "a conversation or cutscene is open on the host, which sends no state check until it ends: end it before expect-instep (retry 60 H fixture-dialog-close after-cutscene)";
            return "";
        }

        /// <summary>The host's bot: what to add to a joined copy's "differs" answer that says no check arrived.</summary>
        public static string HostNote(string answer, string hostWhy)
        {
            return answer != null && answer.Contains(NoCheck) && !string.IsNullOrEmpty(hostWhy) ? " [" + hostWhy + "]" : "";
        }

        /// <summary>What to add to the bot's expect-instep answer: " (why)" when no check arrived and something held them.</summary>
        public static string Note(string report, string why)
        {
            return report == NoCheck && !string.IsNullOrEmpty(why) ? " (" + why + ")" : "";
        }
    }
}
