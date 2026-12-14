using System;
using KingmakerCoop;

/// <summary>"savebuff-state" counters and checks (src/Savebuffseen.cs, src/Savebuff.cs; PC rerun round 4 2026-12-14 savebuff).</summary>
static class SavebuffseenTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[savebuffseen] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        var s = new Savebuff();
        s.NoteBuffAction(false);
        Check(s.BranchApplies == 0, "a buff applied outside a save branch is not counted");
        s.Enter(); s.NoteBuffAction(true); s.Leave();
        Check(s.BranchesRun == 1 && s.BranchApplies == 0, "a passed save (branch run, no application; a removal does not count)");
        s.Enter(); s.NoteBuffAction(false); s.Leave();
        Check(s.BranchesRun == 2 && s.BranchApplies == 1, "a failed save: the branch's buff application counts, whatever happens to the buff later (Sleep ends at the first hit)");
        int mr = 0, ma = 0;
        string a = Savebuffseen.Answer(new[] { "savebuff-state", "mark" }, "x", s.BranchesRun, s.BranchApplies, ref mr, ref ma);
        Check(a.StartsWith("ok: marked") && mr == 2 && ma == 1, "mark keeps the counts");
        Check(Savebuffseen.Answer(new[] { "savebuff-state", "applied", "1" }, "x", 2, 1, ref mr, ref ma).StartsWith("fail: wanted 1"), "applied 1: nothing new since the mark fails (retry waits)");
        Check(Savebuffseen.Answer(new[] { "savebuff-state", "rolled", "1" }, "x", 3, 1, ref mr, ref ma).StartsWith("ok: "), "rolled 1: a save branch since the mark");
        Check(Savebuffseen.Answer(new[] { "savebuff-state", "applied", "1" }, "x", 3, 2, ref mr, ref ma).StartsWith("ok: "), "applied 1: the host's save failed and the buff was applied, even if a hit ended it since");
        Check(Savebuffseen.Answer(new[] { "savebuff-state", "none" }, "x", 3, 1, ref mr, ref ma).StartsWith("ok: no buff"), "none: no application since the mark");
        Check(Savebuffseen.Answer(new[] { "savebuff-state", "none" }, "x", 3, 2, ref mr, ref ma).StartsWith("skip: "), "none: an application since the mark (a natural 1 at DC 1) skips the rest, never fails");
        Check(Savebuffseen.Answer(new[] { "savebuff-state" }, "left 0", 3, 2, ref mr, ref ma).StartsWith("ok: left 0; save branches run here 3"), "plain: the old line plus the counts");
        Check(Savebuffseen.Answer(new[] { "savebuff-state", "applied" }, "x", 3, 2, ref mr, ref ma).StartsWith("fail: savebuff-state ["), "a word without its number: the usage");
        Console.WriteLine(failed == 0 ? "SAVEBUFFSEEN PASSED" : "SAVEBUFFSEEN " + failed + " FAILED");
        return failed;
    }
}
