namespace KingmakerCoop
{
    /// <summary>
    /// Iron-man games (thread "saveload", 2026-12-08, never run in the game). The game refuses to save by hand in an iron-man game
    /// (it has a "saving impossible, iron man" message and its own save prefix), and the mod's handoff, backups and rescue saves
    /// are all game saves made by the mod. The safe choice is to say so to the host and the players, not to switch the game's mode.
    /// </summary>
    public static class Ironman
    {
        public const string Text = "This game is in Iron Man mode. The game keeps one save of its own and refuses other saves, and co-op needs saves "
            + "(to bring a joined player in, to repair a difference, to back up and restore). Joining, handoffs and backups may fail: "
            + "start a normal-mode game for co-op.";

        /// <summary>The warning to show, or null when the mode is not iron man.</summary>
        public static string Warning(bool ironMan) { return ironMan ? Text : null; }
    }
}
