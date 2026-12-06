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

        /// <summary>The game's reason for a host activity code, or null (not a game-over code, or the "other" end screen).</summary>
        public static string ReasonFor(string code)
        {
            code = code ?? "";
            if (code == Activity.GameOver) return "PartyIsDefeated";
            if (code == Activity.GameOverMain) return "EssentialUnitIsDead";
            if (code == Activity.GameOverKingdom) return "KingdomIsDestroyed";
            if (code == Activity.GameOverQuest) return "QuestFailed";
            return null;
        }

        /// <summary>Re-arms after the host left its game-over screen (it loaded a save), so a later wipe shows again.</summary>
        public static bool Rearm(string hostActivity) { return !Activity.IsGameOver(hostActivity ?? ""); }

        public static string Line(string reason, string describedHost)
        {
            return "Co-op: " + (string.IsNullOrEmpty(describedHost) ? "the host's game is over" : "the host is " + describedHost)
                + "; your game ends with the host's (" + reason + "). Wait for the host to load a save (yours follows).";
        }
    }
}
