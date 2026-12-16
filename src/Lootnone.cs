namespace KingmakerCoop
{
    /// <summary>
    /// The test bot's "loot-body &lt;member&gt; none": a step that wants NO body with loot near the member (game part: the
    /// "loot-body" case in src/Game/GameBridge.cs). Game-free.
    /// PC run 2026-12-16 (hollow68) ch5-irovetti-revive: the scenario checks that Irovetti's first "defeat" at 1 hit point
    /// leaves no body to loot, and wrote that as "C loot-body {mine}" whose "skip: no body with anything on it" was the
    /// expected answer. A skip skips the rest of the scenario: 29 steps were never run and the pass was hollow. "none"
    /// makes the expected outcome a pass and a body with loot a failure.
    /// </summary>
    public static class Lootnone
    {
        /// <summary>True when the last word of a "loot-body" step is "none".</summary>
        public static bool Wanted(string[] w) { return w != null && w.Length > 2 && w[0] == "loot-body" && w[w.Length - 1] == "none"; }

        /// <summary>The answer for "none": <paramref name="bodyName"/> null when no body with loot lies within the radius.</summary>
        public static string Answer(string member, string bodyName, int stacks, int radius)
        {
            if (bodyName == null) return "ok: no body with anything on it within " + radius + " m of " + member + " (none wanted)";
            return "fail: " + bodyName + " lies dead with " + stacks + " stack(s) on it within " + radius + " m of " + member + " (wanted none)";
        }
    }
}
