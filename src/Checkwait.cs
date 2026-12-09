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

        /// <summary>What to add to the bot's expect-instep answer: " (why)" when no check arrived and something held them.</summary>
        public static string Note(string report, string why)
        {
            return report == NoCheck && !string.IsNullOrEmpty(why) ? " (" + why + ")" : "";
        }
    }
}
