namespace KingmakerCoop
{
    /// <summary>
    /// Follow-up to #24 (switch "solobackup"), free of game types. After the host drops, this copy plays on alone; when it
    /// rejoins, the host's save replaces whatever it did alone. The session makes a co-op save of the solo progress just
    /// before it loads the host's save, and the mod window says where that backup is. The session part is in
    /// src/Session.cs (SoloBackup*); no host migration.
    /// </summary>
    public static class Solobackup
    {
        /// <summary>Less than this many seconds in a game alone is not worth a backup.</summary>
        public const double MinSoloSeconds = 20;
        /// <summary>The backup waits at most this long for a moment the game can save in; then the host's save is loaded without one.</summary>
        public const double WaitSeconds = 20;
        /// <summary>Back with the host this long and no save came: the solo play was not replaced, nothing is kept in mind.</summary>
        public const double GraceSeconds = 120;

        /// <summary>Is a backup due before the host's save is loaded? Only once per loss, only when this copy can save (IRecoverGame) and played alone long enough.</summary>
        public static bool Due(bool switchOn, bool canSave, bool tracking, bool alreadyBackedUp, double soloSeconds, double minSeconds)
        {
#if COOP_MUT
            if (Mut.On("solobackup_never")) return false;   // twin: the host's save replaces the solo progress with no backup
#endif
            return switchOn && canSave && tracking && !alreadyBackedUp && soloSeconds >= minSeconds;
        }

        /// <summary>The line for the mod window and the log.</summary>
        public static string Notice(string file, bool made)
        {
            if (!made) return "You played on alone after the host dropped, and the host's save replaced that progress; no backup could be made in time.";
            return "You played on alone after the host dropped. Before the host's save replaced that progress your copy saved it"
                + (string.IsNullOrEmpty(file) ? "" : " as " + file) + " (in the game's save list, Load Game); load it to continue from there.";
        }
    }
}
