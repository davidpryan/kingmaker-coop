using System.Collections.Generic;
using System;
using System.Linq;
using KingmakerCoop;

/// <summary>Issue #372: quest deadlines and the story's GameOver action on a joined copy (src/Questclock.cs). No ports.</summary>
static class QuestclockTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[questclock] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rules(); StartPick(); Switches(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "QUESTCLOCK PASSED" : "QUESTCLOCK: " + failed + " FAILED");
        return failed;
    }

    static void Rules() {
        // Deadline tick: skipped only on a welcomed joined copy with the switch on.
        Check(Questclock.SkipTimedTick(true, true), "a welcomed joined copy with 'questclock' on skips its deadline tick");
        Check(!Questclock.SkipTimedTick(true, false), "with the switch off the joined copy runs its own deadlines as before");
        Check(!Questclock.SkipTimedTick(false, true), "the host (or a copy not yet welcomed) runs its deadlines");

        // GameOver action.
        Check(Questclock.GameOverActionRefusal(false, true, "") == null, "the host's game-over action runs");
        Check(Questclock.GameOverActionRefusal(true, false, "") == null, "switch 'hostgameover' off: a joined copy's game-over action runs as before");
        string why = Questclock.GameOverActionRefusal(true, true, "");
        Check(why != null && why.Contains("host"), "a joined copy's game-over action is refused while the host plays on (" + why + ")");
        Check(Questclock.GameOverActionRefusal(true, true, Activity.Esc) != null && Questclock.GameOverActionRefusal(true, true, Activity.Kingdom) != null && Questclock.GameOverActionRefusal(true, true, null) != null,
            "the host in a menu, the kingdom or unknown is not a game over");
        foreach (string code in new[] { Activity.GameOver, Activity.GameOverQuest, Activity.GameOverMain, Activity.GameOverKingdom, Activity.GameOverOther, Activity.GameOverWon })
            Check(Questclock.GameOverActionRefusal(true, true, code) == null, "the host on its game-over screen ('" + code + "'): the joined copy's game-over action runs");

        // Lines.
        string h = Questclock.DeadlineLine(true, true, "Obj", "Quest");
        string c = Questclock.DeadlineLine(false, true, "Obj", "");
        Check(h.Contains("deadline passed here") && h.Contains("Quest / Obj") && h.Contains("urgent"), "host line names quest and objective (" + h + ")");
        Check(c.Contains("deadline passed here") && c.Contains("(Obj;") == false && c.Contains("questclock"), "joined line names the switch (" + c + ")");
        Check(Questclock.DeadlineLine(false, false, null, null).Contains("(?)"), "a nameless objective is '?'");

        // Bot: start time for a deadline n seconds away: start + days - now = n.
        long now = 1000 * TimeSpan.TicksPerDay;
        long start = Questclock.StartTicksFor(now, 3, 20);
        Check(start + 3 * TimeSpan.TicksPerDay - now == 20 * TimeSpan.TicksPerSecond, "start time gives a TimeToFail of 20 s");
        double s;
        Check(Questclock.ParseSeconds(new[] { "objective-deadline", "20" }, out s) == null && s == 20, "objective-deadline 20 parses");
        Check(Questclock.ParseSeconds(new[] { "objective-deadline" }, out s).StartsWith("fail:") && Questclock.ParseSeconds(new[] { "objective-deadline", "0" }, out s) != null
            && Questclock.ParseSeconds(new[] { "objective-deadline", "x" }, out s) != null && Questclock.ParseSeconds(new[] { "objective-deadline", "3601" }, out s) != null, "missing, 0, words and over an hour are refused");
    }

    static void StartPick() {
        var names = new List<string> { "Zeta_Obj", "Alpha_Obj", "Beta_Timed", "Gamma_Timed", null };
        var days = new List<int> { 30, 0, 14, 90, 5 };
        var inBook = new List<bool> { false, false, true, false, false };
        Check(Questclock.PickToStart(names, days, inBook, "any") == 3, "run B: objective-start takes the first by name with a deadline that the quest book does not hold (Gamma_Timed)");
        Check(Questclock.PickToStart(names, days, inBook, "zeta") == 0 && Questclock.PickToStart(names, days, inBook, "Beta") == -1 && Questclock.PickToStart(names, days, inBook, "alpha") == -1,
            "a name part narrows it; one already in the book or without a deadline is never taken");
        Check(Questclock.PickToStart(new List<string>(), new List<int>(), new List<bool>(), "") == -1, "nothing to start: -1");
        Check(Questclock.PickToStart(names, days, inBook, "alpha_obj") == 1 && Questclock.PickToStart(names, days, inBook, "Beta_Timed") == -1,
            "PC job 2026-12-16 quest-fails-event: the whole name is taken without a deadline (Amiri_Q1_TimeFail, 0 days), never one the book holds");
        // run C: "any" took 05_DoomCounter_long, whose fail ended the host's game
        var dn = new List<string> { "05_DoomCounter_long", "Zz_Timed", "06_DoomCounter_short" };
        var dd = new List<int> { 20, 3, 5 }; var db = new List<bool> { false, false, false };
        Check(Questclock.PickToStart(dn, dd, db, "any") == 1, "run C: with 'any' a doom counter comes after any other objective (Zz_Timed)");
        Check(Questclock.PickToStart(dn, dd, new List<bool> { false, true, false }, "any") == 0, "run C: only doom counters left: the first by name is taken");
        Check(Questclock.PickToStart(dn, dd, db, "doom") == 0 && Questclock.IsDoom("05_DoomCounter_long") && !Questclock.IsDoom("Zz_Timed") && !Questclock.IsDoom(null), "run C: named on purpose, a doom counter is taken like any other");
    }

    static void Switches() {
        FeatureInfo q = FeatureSwitches.Find(FeatureSwitches.QuestClock), g = FeatureSwitches.Find(FeatureSwitches.HostGameOver);
        // Not q.On: the suites run in one process and earlier ones (HookcheckTest's safe mode) leave opt-ins off, which
        // many later suites rely on; whether it is on depends on the order, not on this switch's declaration.
        Check(q != null && q.OptIn && FeatureSwitches.OptIn.Contains(q), "'questclock' is an opt-in switch (on by default since 2026-12-06)");
        Check(g != null && !g.OptIn && g.On && FeatureSwitches.All.Contains(g), "'hostgameover' is on by default");
        Check(HookOwners.Patches["QuestTickPrefix"] == FeatureSwitches.QuestClock && HookOwners.Patches["QuestFailPostfix"] == FeatureSwitches.QuestClock
            && HookOwners.Patches["GameOverActionPrefix"] == FeatureSwitches.HostGameOver, "the hooks belong to their switches");
    }
}
