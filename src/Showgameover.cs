namespace KingmakerCoop
{
    /// <summary>
    /// Issue #532, free of game types: the host decides when the game is over, and every copy shows it.
    /// A joined copy's own party-defeated check is off (GameBridge.AllowGameOverCheck) and the story's GameOver action
    /// waits for the host (switch "hostgameover"), so player 2 never saw the game-over screen. With switch "showgameover"
    /// (client side, on by default) a welcomed joined copy that hears the host is on a game-over screen ends its own
    /// game with the host's reason (Player.GameOver), once per game over, so player 2 sees the same screen.
    /// </summary>
    public static class Showgameover
    {
        /// <summary>
        /// The game's GameOverReasonType name this copy ends its game with now, or null for none. Null when: not a welcomed
        /// joined copy, the switch is off, the host is not on a game-over screen, the reason has no mapping (the game's
        /// end screen for another reason), this copy is on a game-over screen already, or it already did for this one.
        /// </summary>
        public static string ReasonToShow(bool welcomedClient, bool switchOn, string hostActivity, bool localOver, bool alreadyShown)
        {
            if (!welcomedClient || !switchOn || localOver || alreadyShown) return null;
#if COOP_MUT
            if (Mut.On("showgameover_ignores_host")) return "PartyIsDefeated";
#endif
            return ReasonFor(hostActivity);
        }

        /// <summary>The game's reason for a host activity code, or null (not a game-over code, or the "other" end screen).
        /// "Won" (the story's end after the epilogue) is copied: without it a joined copy whose own Epilogues conversation
        /// ended before the host's had its GameOver action refused ("hostgameover") and then never ended at all.</summary>
        public static string ReasonFor(string code)
        {
            code = code ?? "";
            if (code == Activity.GameOver) return "PartyIsDefeated";
            if (code == Activity.GameOverMain) return "EssentialUnitIsDead";
            if (code == Activity.GameOverKingdom) return "KingdomIsDestroyed";
            if (code == Activity.GameOverQuest) return "QuestFailed";
#if COOP_MUT
            if (Mut.On("showgameover_won_unmapped")) return null;
#endif
            if (code == Activity.GameOverWon) return "Won";   // the epilogue's end (chapter 7 thread, 2026-12-08)
            return null;
        }

        /// <summary>
        /// A joined copy on its own game-over screen asks for the host's save (at most once a minute), so it does not stay
        /// stuck there while the host plays on. Run C (2026-12-07): it asked also while the host's game was over, so the
        /// game-over screen this copy had just shown for the host's (above) was replaced by the host's save at once, and
        /// the copy was back in mode Default ("game over shown 2 times", mode-check GameOver failed). While the host is on
        /// a game-over screen it does not ask: the host loads a save and this copy follows.
        /// </summary>
        public static bool AskHostSave(bool welcomedClient, bool localGameOver, string hostActivity, double secondsSinceLastAsk)
        {
            if (!welcomedClient || !localGameOver || secondsSinceLastAsk <= 60) return false;
#if COOP_MUT
            if (Mut.On("showgameover_asks_while_host_over")) return true;
#endif
            return !Activity.IsGameOver(hostActivity ?? "");
        }

        /// <summary>Re-arms after the host left its game-over screen (it loaded a save), so a later wipe shows again.</summary>
        public static bool Rearm(string hostActivity) { return !Activity.IsGameOver(hostActivity ?? ""); }

        public static string Line(string reason, string describedHost)
        {
            string head = "Co-op: " + (string.IsNullOrEmpty(describedHost) ? "the host's game is over" : "the host is " + describedHost);
            if (reason == "Won") return head + "; your game ends with the host's (Won): the story is finished.";
            return head + "; your game ends with the host's (" + reason + "). Wait for the host to load a save (yours follows).";
        }
    }
}
