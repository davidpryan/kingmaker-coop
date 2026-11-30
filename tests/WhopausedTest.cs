using System;
using System.Linq;
using KingmakerCoop;

/// <summary>Thread "whopaused" (issue #35, the naming part): who paused, said on the copies that did not. LifeRig, no ports.</summary>
static class WhopausedTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[whopaused] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Flow(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.WhoPaused, true); }
        Console.WriteLine(failed == 0 ? "WHOPAUSED PASSED" : "WHOPAUSED: " + failed + " FAILED");
        return failed;
    }

    static void Flow()
    {
        FeatureSwitches.Set(FeatureSwitches.WhoPaused, true);
        var r = new LifeRig();
        r.H.ReadySaveMinutes = 0;
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 20);
        Check(joined, "the client joined (" + r.C.Phase + ")");
        r.Step(3);
        Check(r.C.PauseByNotice == "" && r.H.PauseByNotice == "", "nothing said before any pause");

        r.HG.Paused = true;
        r.Until(() => r.CG.Paused, 2);
        Check(r.CG.Paused && r.C.PauseByNotice == "Paused by H" && r.C.PauseBySerial == 1, "the host pauses: the client is told who (" + r.C.PauseByNotice + ")");
        Check(r.H.PauseByNotice == "", "the host is not told about its own pause");
        r.Step(1);
        r.CG.Paused = false;
        r.Until(() => !r.HG.Paused, 2);
        Check(!r.HG.Paused && r.H.PauseByNotice == "Unpaused by C" && r.C.PauseBySerial == 1, "the client unpauses: the host is told who (" + r.H.PauseByNotice + "), the client says nothing about its own");
        Check(r.CG.Logs.Count(l => l == "Co-op: Paused by H") == 1 && r.HG.Logs.Count(l => l == "Co-op: Unpaused by C") == 1, "each is logged once");
        r.Step(2);

        // The host's loading pause: its own note explains it, so no "Paused by" line.
        int before = r.C.PauseBySerial;
        r.CG.LoadFor(6);
        r.Step(4);
        bool hostPausedForLoad = r.HG.Paused;
        r.Step(8);
        Check(hostPausedForLoad, "the host paused while the client loaded (the loading pause)");
        r.Until(() => !r.HG.Paused && !r.CG.Paused, 10);
        Check(r.C.PauseBySerial == before, "the loading pause and its end are not announced as someone's (" + r.C.PauseByNotice + ", " + (r.C.PauseBySerial - before) + " new)");
        r.Step(2);

        // Switched off: nothing said.
        FeatureSwitches.Set(FeatureSwitches.WhoPaused, false);
        int serial = r.C.PauseBySerial;
        r.HG.Paused = true; r.Until(() => r.CG.Paused, 2);
        Check(r.CG.Paused && r.C.PauseBySerial == serial, "switched off: the pause still arrives, nothing is said");
        FeatureSwitches.Set(FeatureSwitches.WhoPaused, true);
        r.HG.Paused = false; r.Until(() => !r.CG.Paused, 2);
        Check(r.C.PauseByNotice == "Unpaused by H", "switched on again: said again");
        r.Stop();
    }
}
