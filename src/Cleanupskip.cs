namespace KingmakerCoop
{
    /// <summary>
    /// A "skip:" answered by an "always" line (a put-back at the end of a scenario) means there was nothing to put back.
    /// PC run 2026-12-16 (job hollow68, main d968183c): castwait, castwait-4, fizzle, ch5-dominate-owned and confusion-cast
    /// passed every step they test and were still listed HOLLOW (PASS-SKIPS), each because of one line only:
    /// "always H buff-drop {caster} EntangleBuff -> skip: Valerie has no buff named like 'EntangleBuff'". The buff had run out
    /// (castwait: 40 s), or a step of the scenario had taken it off already (ch5-dominate-owned's own "H buff-drop"). An always
    /// line runs after a FAIL or SKIP too, so it cannot know whether there is anything left; nothing left is the good case.
    ///
    /// The answer becomes "ok: nothing to put back: ..." with the game's reason, so a scenario whose real steps all ran passes
    /// cleanly, and a scenario whose real steps skipped is still HOLLOW through those steps. Not for a load: an "always H
    /// fixture-load x" that skips (no such save) leaves the next scenario in the wrong state, so it stays a skip.
    /// Game-free; the bot uses it on the host's always lines and on each joined copy's answer to one (src/TestBot.cs).
    /// </summary>
    public static class Cleanupskip
    {
        /// <summary>Put-back actions whose skip still counts as one: a load that found no save is not "nothing to put back".</summary>
        public static readonly string[] KeepSkip = { "fixture-load", "backup-load", "load-save", "load-latest" };

        /// <summary>The answer an always line's action <paramref name="verb"/> gives instead of <paramref name="result"/>, or null to keep it.</summary>
        public static string Settle(string verb, string result)
        {
            if (result == null || !result.StartsWith("skip", System.StringComparison.Ordinal)) return null;
            if (verb != null && System.Array.IndexOf(KeepSkip, verb) >= 0) return null;
            int colon = result.IndexOf(':');
            string why = colon >= 0 ? result.Substring(colon + 1).Trim() : "";
            return "ok: nothing to put back: " + (why.Length > 0 ? why : "the action had nothing to do") + " (an always line)";
        }

        /// <summary>The action word of a script line ("always C3 buff-drop 1 X" -> "buff-drop"), or null when it is not an always line.</summary>
        public static string AlwaysVerb(string scriptLine)
        {
            if (scriptLine == null) return null;
            string[] w = scriptLine.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
            if (w.Length < 3 || w[0] != "always") return null;
            int i = 1;
            if (w[i] == "retry" && w.Length > i + 3) i += 2;
            return w.Length > i + 1 ? w[i + 1] : null;
        }
    }
}
