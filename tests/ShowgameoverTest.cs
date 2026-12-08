using System;
using KingmakerCoop;

/// <summary>Issue #532: game over decided by the host, shown on a joined copy (src/Showgameover.cs). No ports.</summary>
static class ShowgameoverTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[showgameover] " + what); if (!ok) failed++; }

    public static int Run() {
        try {
            Check(Showgameover.ReasonToShow(true, true, Activity.GameOver, false, false) == "PartyIsDefeated", "a party wipe on the host: the joined copy ends with PartyIsDefeated");
            // run C: the copy asked for the host's save right after showing the host's game over, and loaded out of it
            Check(!Showgameover.AskHostSave(true, true, Activity.GameOver, 999) && !Showgameover.AskHostSave(true, true, Activity.GameOverMain, 999) && !Showgameover.AskHostSave(true, true, Activity.GameOverOther, 999),
                "run C: on a game-over screen while the host's game is over too, no save is asked for (the host loads one, this copy follows)");
            Check(Showgameover.AskHostSave(true, true, "", 61) && Showgameover.AskHostSave(true, true, Activity.Away, 61) && Showgameover.AskHostSave(true, true, null, 61),
                "a game-over screen here while the host plays on: the host's save is asked for, as before");
            Check(!Showgameover.AskHostSave(true, true, "", 60) && !Showgameover.AskHostSave(false, true, "", 999) && !Showgameover.AskHostSave(true, false, "", 999),
                "at most once a minute, only a welcomed joined copy, only on a game-over screen");
            Check(Showgameover.ReasonToShow(true, true, Activity.GameOverMain, false, false) == "EssentialUnitIsDead", "main character dead");
            Check(Showgameover.ReasonToShow(true, true, Activity.GameOverKingdom, false, false) == "KingdomIsDestroyed", "kingdom fallen");
            Check(Showgameover.ReasonToShow(true, true, Activity.GameOverQuest, false, false) == "QuestFailed", "quest failed");
            Check(Showgameover.ReasonToShow(true, true, Activity.GameOverOther, false, false) == null, "the other end screen is not copied");
            // chapter 7 thread: the Epilogues conversation ends with GameOver(Won) on the host; a joined copy whose own
            // conversation ended first had that action refused (hostgameover), so it must copy the host's end screen
            Check(Showgameover.ReasonToShow(true, true, Activity.FromGameOverReason("Won"), false, false) == "Won", "the epilogue's end (Won) on the host: every joined copy ends with Won");
            Check(Showgameover.ReasonToShow(true, true, Activity.GameOverWon, true, false) == null && Showgameover.ReasonToShow(true, true, Activity.GameOverWon, false, true) == null,
                "Won: not again when this copy already shows an end screen or did for this one");
            Check(!Showgameover.AskHostSave(true, true, Activity.GameOverWon, 999), "Won: a copy on its end screen asks for no save while the host is on its end screen");
            Check(Questclock.GameOverActionRefusal(true, true, Activity.GameOverWon) == null, "Won: a joined copy's own GameOver(Won) runs once the host is on its end screen");
            Check(Showgameover.Line("Won", "on the game's end screen").Contains("finished") && !Showgameover.Line("Won", "").Contains("load a save"), "Won: the line says the story is finished, not to wait for a save");
            Check(Showgameover.ReasonToShow(true, false, Activity.GameOver, false, false) == null, "switch off: plays on as before");
            Check(Showgameover.ReasonToShow(false, true, Activity.GameOver, false, false) == null, "host or unwelcomed copy: never");
            foreach (string c in new[] { "", Activity.Esc, Activity.Kingdom, Activity.Away, Activity.Window })
                Check(Showgameover.ReasonToShow(true, true, c, false, false) == null, "host activity '" + c + "': nothing");
            Check(Showgameover.ReasonToShow(true, true, null, false, false) == null, "null activity: nothing");
            Check(Showgameover.ReasonToShow(true, true, Activity.GameOver, true, false) == null, "already on the game-over screen here: not again");
            Check(Showgameover.ReasonToShow(true, true, Activity.GameOver, false, true) == null, "already shown for this game over: not again");
            Check(!Showgameover.Rearm(Activity.GameOver) && !Showgameover.Rearm(Activity.GameOverQuest) && Showgameover.Rearm("") && Showgameover.Rearm(Activity.Esc), "re-armed only once the host left the game-over screen");
            string line = Showgameover.Line("PartyIsDefeated", "on the game-over screen");
            Check(line.Contains("PartyIsDefeated") && line.Contains("host"), "the line names the reason and the host");
            Check(FeatureSwitches.On(FeatureSwitches.ShowGameOver), "switch 'showgameover' is on by default");
        }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "SHOWGAMEOVER PASSED" : "SHOWGAMEOVER: " + failed + " FAILED");
        return failed;
    }
}
