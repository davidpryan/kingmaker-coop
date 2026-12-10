using System;
using KingmakerCoop;

/// <summary>Switch "scenetalk": a joined copy looks whether the host's conversation really began here. Fake guids and times.</summary>
static class DlgbeginTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[dlgbegin] " + what); if (!ok) failed++; }

    public static int Run() {
        failed = 0;
        try { GuardRun(); BeganFirstTime(); GiveUp(); HostEnded(); OtherOpen(); SameAgain(); PerCopy(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "DLGBEGIN PASSED" : "DLGBEGIN: " + failed + " FAILED");
        return failed;
    }

    const string G = "dlg-guards", W = "dlg-welcome";
    static readonly double T = DialogBeginCheck.ConfirmSeconds;

    // q930005 guard-detect: the start was played, the game refused it silently, nothing open here afterwards.
    static void GuardRun() {
        var c = new DialogBeginCheck();
        c.Played(G, "Dialogue_IrovettiGuards", 100);
        Check(c.Tick("", 100.2) == DialogBeginCheck.Verdict.None, "too soon to look: no verdict");
        Check(c.Tick("", 100 + T + 0.01) == DialogBeginCheck.Verdict.Again, "not open here after the wait, host still in it: play the start again (" + c.LastSaid + ")");
        c.Played(G, "Dialogue_IrovettiGuards", 101.6);
        Check(c.Tries == 2, "the replay counts as the second try");
        Check(c.Tick(G, 101.7) == DialogBeginCheck.Verdict.Began && c.LastSaid.Contains("try 2"), "opens on the replay: done, saying on which try (" + c.LastSaid + ")");
        Check(c.Watching == "" && c.Replayed == 1 && c.Began == 1, "nothing watched afterwards");
        Check(c.Tick("", 200) == DialogBeginCheck.Verdict.None, "no verdict once done");
    }

    static void BeganFirstTime() {
        var c = new DialogBeginCheck();
        c.Played(G, "g", 10);
        Check(c.Tick(G, 10.02) == DialogBeginCheck.Verdict.Began && c.LastSaid == "", "began at once: done, nothing to log");
        Check(c.Replayed == 0, "no replay");
    }

    static void GiveUp() {
        var c = new DialogBeginCheck();
        double now = 0;
        int agains = 0;
        c.Played(G, "g", now);
        for (int i = 0; i < 20; i++) {
            now += T + 0.1;
            var v = c.Tick("", now);
            if (v == DialogBeginCheck.Verdict.Again) { agains++; c.Played(G, "g", now); }
            if (v == DialogBeginCheck.Verdict.GiveUp) break;
        }
        Check(agains == DialogBeginCheck.MaxTries - 1, "replayed " + agains + " time(s), " + DialogBeginCheck.MaxTries + " tries in all");
        Check(c.GaveUp == 1 && c.Watching == "" && c.LastSaid.Contains("did not begin"), "then given up once, saying why (" + c.LastSaid + ")");
    }

    static void HostEnded() {
        var c = new DialogBeginCheck();
        c.Played(G, "g", 0);
        c.HostMovedOn(null);
        Check(c.Tick("", 5) == DialogBeginCheck.Verdict.None && c.Replayed == 0, "the host's end arrived: no replay of a conversation that is over");
        c.Played(G, "g", 10);
        c.HostMovedOn(W);
        Check(c.Tick("", 15) == DialogBeginCheck.Verdict.None && c.Watching == "", "the host started another conversation: the old start is not replayed");
    }

    static void OtherOpen() {
        var c = new DialogBeginCheck();
        c.Played(G, "g", 0);
        Check(c.Tick(W, 5) == DialogBeginCheck.Verdict.None && c.Watching == G, "another conversation still open here: wait (DialogTick ends it first)");
        Check(c.Tick("", 5.1) == DialogBeginCheck.Verdict.Again, "then replay once it has closed");
    }

    static void SameAgain() {
        var c = new DialogBeginCheck();
        c.Played(G, "g", 0);
        c.HostMovedOn(G);
        Check(c.Watching == G, "the host's start of the same conversation (a repeat) keeps the watch");
        c.Played(W, "w", 1);
        Check(c.Watching == W && c.Tries == 1, "a start of another conversation played here starts a new watch at try 1");
    }

    // Up to four players: every joined copy keeps its own watch; one copy's refusal does not touch another's.
    static void PerCopy() {
        var copies = new[] { new DialogBeginCheck(), new DialogBeginCheck(), new DialogBeginCheck() };
        foreach (var c in copies) c.Played(G, "g", 0);
        Check(copies[0].Tick(G, 0.1) == DialogBeginCheck.Verdict.Began, "joined copy 1 began");
        Check(copies[1].Tick("", T + 0.1) == DialogBeginCheck.Verdict.Again, "joined copy 2 did not: replays");
        Check(copies[2].Tick(G, T + 0.1) == DialogBeginCheck.Verdict.Began, "joined copy 3 began");
        Check(copies[0].Replayed == 0 && copies[2].Replayed == 0 && copies[1].Replayed == 1, "only the copy that missed it replays");
    }
}
