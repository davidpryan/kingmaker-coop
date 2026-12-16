namespace KingmakerCoop
{
    /// <summary>
    /// The test bot's "get-flag &lt;name&gt;" answer, free of game types (the game part, src/Game/GameBridge.cs, only reads the
    /// flag), and how "expect-same =" reads it. A set flag answers "ok: story flag X = 3 here"; a flag that is not set (never
    /// unlocked, or locked again by the game's LockFlag) answers "ok: story flag X not set here", with no '=' in it.
    /// PC fixture job 2026-12-15 (build-fixtures3) twins-taldor-leave: the area's exit trigger runs LockFlag
    /// KaessyQ1_CompanionsLeave, so after the travel every copy said "not set", and "expect-same =" failed with
    /// "host '(no '=')', C1 '(no '=')'" although the copies agreed. "expect-same =" now reads a "not set" answer as the value
    /// <see cref="UnsetValue"/>: two unset copies agree, one set and one unset differ. "expect-min = n" is unchanged (a flag
    /// that is not set is still below any minimum).
    /// </summary>
    public static class Flagunset
    {
        public const string UnsetValue = "(not set)";
        const string Head = "ok: story flag ";
        const string UnsetTail = " not set here";

        /// <summary>The bot's answer for a flag (the text every scenario and triage rule reads; keep it word for word).</summary>
        public static string Answer(string flag, bool unlocked, int value)
        {
            return Head + flag + (unlocked ? " = " + value.ToString(System.Globalization.CultureInfo.InvariantCulture) : " not set") + " here";
        }

        /// <summary>For "expect-same &lt;word&gt;": <see cref="UnsetValue"/> when the word is "=" and the answer is get-flag's
        /// "not set"; otherwise null (the caller then reads the words as before).</summary>
        public static string ReadUnset(string answer, string word)
        {
            if (word != "=" || answer == null) return null;
            return answer.StartsWith(Head, System.StringComparison.Ordinal) && answer.EndsWith(UnsetTail, System.StringComparison.Ordinal) ? UnsetValue : null;
        }
    }
}
