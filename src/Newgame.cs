using System;

namespace KingmakerCoop
{
    /// <summary>
    /// "New game from the main menu" for the test bot: a test PC with no co-op save sits at the main menu, and nobody
    /// is there to click through character creation. The bot action <c>H new-game</c> (and the host's boot, when
    /// <c>LoadLatestCoopSave</c> finds no co-op save at the main menu) starts the game's own fast new game with its
    /// first pregenerated character, waits for the first area, and writes a "Coop sync" save the host and the joined
    /// copy can load. Game-free rules only (the answers and the order of the steps); the game side is
    /// src/Game/GameBridge.Newgame.cs. Test bot only: nothing here runs for players, sends a message or installs a hook.
    /// </summary>
    public static class Newgame
    {
        /// <summary>How long a new game may take from the start to the first area before the bot gives up (real seconds; the load is 10-60 s).</summary>
        public const float StartLimitSeconds = 300f;

        /// <summary>What the bridge has to do after a poll.</summary>
        public enum Todo { Nothing, RequestSave }

        /// <summary>The answer of <c>H new-game</c>: "ok" when the game's fast new game was called, "skip" when this copy is not at the main menu.</summary>
        public static string StartAnswer(bool atMenu, bool inGame, bool loading, bool alreadyStarted, string character, string error)
        {
            if (error != null) return "fail: the game's fast new game threw: " + error;
            if (alreadyStarted) return "ok: a new game was already started; `retry 300 H new-game-state` waits for it";
            if (inGame) return "skip: this copy is already in a game (new-game starts from the main menu only)";
            if (loading) return "fail: the game is loading; try again when the main menu shows";
            if (!atMenu) return "fail: not at the main menu";
            return "ok: started a new game as " + (string.IsNullOrEmpty(character) ? "the first pregenerated character" : character) + "; `retry 300 H new-game-state` waits for the first area and the co-op save";
        }

        /// <summary>
        /// One look at a started new game (called each tick and by <c>H new-game-state</c>). The first area is the game being
        /// in play; the save is asked for at the first quiet moment there, then waited for until its file is written.
        /// "ok" is the last word; anything else says what is awaited, which a "retry" step shows if it runs out.
        /// </summary>
        public static string Poll(bool started, bool inGame, bool stuck, bool quiet, bool saveAsked, bool saveBusy, bool saveWritten, double seconds, out Todo todo)
        {
            todo = Todo.Nothing;
            if (!started) return "fail: no new game was started (run `H new-game` first)";
            if (saveAsked && saveWritten && !saveBusy) return "ok: the new game is in its first area and a Coop sync save is written";
            if (seconds > StartLimitSeconds) return "fail: no co-op save after " + seconds.ToString("0") + " s (" + (inGame ? "in the first area" : "the first area did not load") + ")";
            if (!inGame) return "wait: loading the first area (" + seconds.ToString("0") + " s)";
            if (stuck) return "fail: the new game is on the game-over screen";
            if (!saveAsked)
            {
                if (!quiet) return "wait: in the first area, no quiet moment to save yet";
                todo = Todo.RequestSave;
                return "wait: asking for the Coop sync save";
            }
            return "wait: the Coop sync save is being written";
        }

        /// <summary>The save is the file of this new game when it was written at or after the start (a few seconds of slack for file times).</summary>
        public static bool SaveIsFresh(DateTime written, DateTime startedUtc)
        {
            return written >= startedUtc.AddSeconds(-2);
        }
    }
}
