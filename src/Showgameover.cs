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

        /// <summary>
        /// Where this copy is after the story's own end. Run 906b q906b019 (epilogue-end, never passed): GameOver(Won) does not
        /// start the GameOver mode; Player.GameOver calls Game.ResetToMainMenu for Won (IL, 2.1.7b) and the game goes to the
        /// main menu. Out of a game the activity code was "", so the host looked like it was loading: no joined copy heard
        /// that the story was over (they stayed in the last scene), and the bot held its steps 300 s for the host to come
        /// back. Ended: GameOver(Won) ran here; AtMenu: then this copy left the game; None again once a game is loaded.
        /// </summary>
        public enum StoryEnd { None, Ended, AtMenu }

        /// <summary>The story-end state for this frame (see <see cref="StoryEnd"/>).</summary>
        public static StoryEnd StoryEndNext(StoryEnd now, bool inGame)
        {
            if (now == StoryEnd.Ended && !inGame) return StoryEnd.AtMenu;
            if (now == StoryEnd.AtMenu && inGame) return StoryEnd.None;   // a save was loaded: a new game
            return now;
        }

        /// <summary>This copy's activity code out of a game: "gameover-won" after the story's end (so every joined copy
        /// follows the host to the end, src/Showgameover.cs ReasonFor), else "" as before.</summary>
        public static string OutOfGameActivity(StoryEnd state)
        {
#if COOP_MUT
            if (Mut.On("storyend_silent")) return Activity.None;
#endif
            return state == StoryEnd.None ? Activity.None : Activity.GameOverWon;
        }

        /// <summary>The bot does not hold its steps for a host out of the game when the host is at the main menu because the
        /// story ended there (no load will bring it back by itself; the scenario's next steps check the end and load a save).</summary>
        public static bool BotHoldsForHost(bool hostInGame, bool storyEndedAtMenu) { return !hostInGame && !storyEndedAtMenu; }

        /// <summary>Bot "story-end" on either side: ok when this copy reached the story's end (its own GameOver(Won) or the
        /// host's, copied) and is at the main menu or on its way there.</summary>
        public static string StoryEndAnswer(StoryEnd state, bool atMainMenu, bool inGame, string hostActivity, bool client)
        {
            string where = atMainMenu ? "at the main menu" : inGame ? "still in a game" : "loading";
            string host = client ? "; host " + (string.IsNullOrEmpty(hostActivity) ? "none" : hostActivity) : "";
            if (state == StoryEnd.None) return "fail: this copy did not reach the story's end (" + where + host + ")";
            return (atMainMenu || !inGame ? "ok: " : "fail: ") + "the story ended here (GameOver Won); " + where + host;
        }

        public static string Line(string reason, string describedHost)
        {
            string head = "Co-op: " + (string.IsNullOrEmpty(describedHost) ? "the host's game is over" : "the host is " + describedHost);
            if (reason == "Won") return head + "; your game ends with the host's (Won): the story is finished.";
            return head + "; your game ends with the host's (" + reason + "). Wait for the host to load a save (yours follows).";
        }
    }
}
