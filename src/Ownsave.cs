using System;

namespace KingmakerCoop
{
    // Game-free rules for a joined copy's own saves (#381, #373). The session part is in src/Session.cs (ClientHold*),
    // the game part in src/Game/GameBridge.Ownsave.cs.

    /// <summary>
    /// #381, #373: a joined copy that writes a save of its own (the QuickSave key, the save screen, a scripted autosave)
    /// is out of the game for the length of it (the game runs every save as a loading process), and the host's orders
    /// and game messages that reach it meanwhile used to be dropped (the order branch and most game handlers act only
    /// in a game). They are held and handed on, in the order they came, once the copy is back in the game.
    /// </summary>
    public static class ClientHold
    {
        /// <summary>At most this many host messages are held during one save; later ones are dropped as before.</summary>
        public const int Max = 256;

        /// <summary>
        /// Hold this host message now? Only while this copy writes a save of its own (out of the game, a save in
        /// progress), and behind messages that are still held, so nothing overtakes them in the frame the copy is back.
        /// </summary>
        public static bool Holds(bool switchOn, bool replaying, bool inGame, bool saving, int held)
        {
#if COOP_MUT
            if (Mut.On("clienthold_never")) return false;   // twin: messages during this copy's save are dropped as before
#endif
            if (!switchOn || replaying) return false;
            return (!inGame && saving) || held > 0;
        }

        public enum Step { Wait, Replay, Drop }

        /// <summary>
        /// What to do with the held messages this frame. Back in the game and no longer saving: hand them on, unless the
        /// copy went through a loading screen that was not its own save (a load or an area change: the held messages
        /// describe a world that was replaced) or is now in another area than when they were held.
        /// </summary>
        public static Step Next(bool inGame, bool saving, bool otherLoadingSeen, string heldArea, string area)
        {
            if (otherLoadingSeen) return Step.Drop;
            if (!inGame) return Step.Wait;
            if (saving) return Step.Wait;
#if COOP_MUT
            if (Mut.On("clienthold_area_ignored")) return Step.Replay;   // twin: held messages are handed on in another area
#endif
            return (heldArea ?? "") == (area ?? "") ? Step.Replay : Step.Drop;
        }

        /// <summary>A loading screen that is not this copy's own save: out of the game with no save in progress.</summary>
        public static bool OtherLoading(bool inGame, bool saving) { return !inGame && !saving; }
    }

    /// <summary>
    /// #373 (opt-in switch "skipautosave"): on a joined copy the game's own autosaves are skipped. The story's
    /// MakeAutoSave action, the level-up, rest and kingdom-day autosaves (all Game.SaveGame with a save of type Auto),
    /// and the autosave an area change makes before leaving or after entering (Game.LoadArea with AutoSaveMode
    /// BeforeExit or AfterEntry, which runs SaveManager.SaveRoutine itself). They write the host's world into player
    /// 2's own save list and take player 2's copy out of the game at story moments; the host's saves cover them.
    /// Values read from the 2.1.7b IL: SaveInfo.SaveType Auto = 2 (Game.SaveGame returns without saving for it when
    /// the game's own autosave setting is off), AutoSaveMode None = 0, BeforeExit = 1, AfterEntry = 2.
    /// </summary>
    public static class AutosaveSkip
    {
        public const int AutoType = 2;
        public const int ModeNone = 0, ModeBeforeExit = 1, ModeAfterEntry = 2;

        /// <summary>Skip a Game.SaveGame call of this save type? Only autosaves, only on a joined copy, never the mod's own.</summary>
        public static bool SkipsSave(bool switchOn, bool joinedClient, bool modSaving, int saveType)
        {
#if COOP_MUT
            if (Mut.On("autosaveskip_any_type")) return switchOn && joinedClient && !modSaving;   // twin: a quicksave or a manual save is skipped too
#endif
            return switchOn && joinedClient && !modSaving && saveType == AutoType;
        }

        /// <summary>The AutoSaveMode an area change runs with on this copy: None in place of an autosave on a joined copy.</summary>
        public static int AreaMode(bool switchOn, bool joinedClient, int mode)
        {
            if (!switchOn || !joinedClient) return mode;
            return mode == ModeBeforeExit || mode == ModeAfterEntry ? ModeNone : mode;
        }
    }
}
