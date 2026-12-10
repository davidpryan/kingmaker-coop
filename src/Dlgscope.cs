namespace KingmakerCoop
{
    /// <summary>
    /// Thread "dlgspeaker", D11 in docs/risks/n-player-edge-cases.md: which answers the speaker rule judges on the
    /// host. Only an answer of the conversation on screen: the main DialogController's conversation is the one the rule
    /// announced, and the answer is a system answer (continue/exit) or one offered at its current line. Any other
    /// answer runs untouched: [IL, 2.1.7b] HeadlessDialog.RunDialog (kingdom AI ruler intervention, cutscene rank-up)
    /// makes its own DialogController and calls SelectAnswer on it with an answer from that controller's Answers, so
    /// the main controller's conversation can be the open one while the answer is not one of its answers. Game-free;
    /// tests/DlgscopeTest.cs.
    /// </summary>
    public static class DialogScope
    {
        /// <summary>True when the speaker rule decides this answer (it may then be a suggestion); false: let it run.</summary>
        /// <param name="screenDialog">guid of the main controller's conversation ("" or null: none)</param>
        /// <param name="ruleDialog">guid of the conversation the speaker rule announced</param>
        /// <param name="systemAnswer">continue/exit (the rule lets these run anyway)</param>
        /// <param name="offered">the answer is among the main controller's answers at its current line</param>
        public static bool Judged(string screenDialog, string ruleDialog, bool systemAnswer, bool offered)
        {
#if COOP_MUT
            if (Mut.On("dlgscope_any_answer")) return !string.IsNullOrEmpty(screenDialog) && screenDialog == ruleDialog;
#endif
            if (string.IsNullOrEmpty(screenDialog) || screenDialog != ruleDialog) return false;   // another conversation (a new one)
            return systemAnswer || offered;   // not offered here: a HeadlessDialog's answer
        }

        /// <summary>Sync review 2026-12-10: the refusal for an answer asked from a copy not in the host's area.</summary>
        public const string OtherAreaRefusal = "not chosen: you are not in the area of the host's conversation yet; it plays on your copy once you arrive";

        /// <summary>
        /// Joined copy (sync review 2026-12-10): the host's conversation steps wait while this copy is not in the host's
        /// area. Before, a copy still on the world map (the host had entered a location that opens with a conversation,
        /// and the start overtook the save on the faster lane) or left behind by a travel opened the conversation where
        /// it stood, ran its cues there, and used up the start, so the later answers found no line once it arrived.
        /// </summary>
        public static bool HoldForArea(bool areaMismatch)
        {
#if COOP_MUT
            if (Mut.On("dialog_plays_in_other_area")) return false;   // twin: the conversation opens wherever the copy is
#endif
            return areaMismatch;
        }
    }
}
