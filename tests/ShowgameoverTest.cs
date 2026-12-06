using System;
using KingmakerCoop;

/// <summary>Issue #532: game over decided by the host, shown on a joined copy (src/Showgameover.cs). No ports.</summary>
static class ShowgameoverTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[showgameover] " + what); if (!ok) failed++; }

    public static int Run() {
        try {
            Check(Showgameover.ReasonToShow(true, true, Activity.GameOver, false, false) == "PartyIsDefeated", "a party wipe on the host: the joined copy ends with PartyIsDefeated");
            Check(Showgameover.ReasonToShow(true, true, Activity.GameOverMain, false, false) == "EssentialUnitIsDead", "main character dead");
            Check(Showgameover.ReasonToShow(true, true, Activity.GameOverKingdom, false, false) == "KingdomIsDestroyed", "kingdom fallen");
            Check(Showgameover.ReasonToShow(true, true, Activity.GameOverQuest, false, false) == "QuestFailed", "quest failed");
            Check(Showgameover.ReasonToShow(true, true, Activity.GameOverOther, false, false) == null, "the other end screen is not copied");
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
