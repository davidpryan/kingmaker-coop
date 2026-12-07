using System;
using System.Linq;
using KingmakerCoop;

/// <summary>Issue #547 (switch "journalrefresh"): when the journal is redrawn after a quest repair.</summary>
static class JournalrefreshTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[journalrefresh] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rules(); Wiring(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "JOURNALREFRESH PASSED" : "JOURNALREFRESH: " + failed + " FAILED");
        return failed;
    }

    static void Rules() {
        var j = new Journalrefresh();
        Check(!j.Poll(10, true, false) && !j.Waiting, "nothing noted: nothing to redraw");
        j.Note(0, 10);
        Check(!j.Waiting && j.Noted == 0, "a repair that changed nothing is not noted");
        j.Note(3, 10);
        Check(j.Waiting && !j.Poll(10.5, true, false), "not at the moment of the repair");
        Check(!j.Poll(11, true, true), "not while the copy is busy (loading)");
        Check(j.Poll(11.2, true, false) && j.Refreshed == 1 && !j.Waiting, "journal open, not busy, after the delay: redrawn once");
        Check(!j.Poll(12, true, false), "and only once");
        j.Note(1, 20); j.Note(2, 20.5);
        Check(j.Waiting && !j.Poll(20.9, true, false) && j.Poll(21.0, true, false) && j.Refreshed == 2 && !j.Poll(30, true, false), "two repairs in a row join into one redraw");
        j.Note(1, 100);
        Check(!j.Poll(105, false, false) && j.Waiting, "journal closed: it waits");
        Check(j.Poll(110, true, false), "opened later: redrawn");
        j.Note(1, 200);
        Check(!j.Poll(231, false, false) && !j.Waiting && j.Dropped == 1 && !j.Poll(232, true, false), "journal closed for 30 s: dropped, nothing later");
        Check(j.Stats.Contains("journal redraws 3") && j.Stats.Contains("dropped (journal closed) 1"), "the stats line counts them");
        Check(Journalrefresh.Say(4).Contains("#547") && Journalrefresh.Say(4).Contains("4"), "the log line names the issue");
    }

    static void Wiring() {
        var info = FeatureSwitches.Find(FeatureSwitches.JournalRefresh);
        Check(info != null && info.Name == "journalrefresh" && info.Side == "client" && info.OptIn, "the switch 'journalrefresh' exists, client side, opt-in");
    }
}
