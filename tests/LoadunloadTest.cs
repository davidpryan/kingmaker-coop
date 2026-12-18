using System;
using KingmakerCoop;

/// <summary>#1115: when a joined copy frees unused game assets after a load (src/Loadunload.cs).</summary>
public static class LoadunloadTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[loadunload] " + what); if (!ok) failed++; }

    public static int Run() {
        failed = 0;
        var r = new LoadUnloadRule();
        r.LoadStarts("Throne", true);
        Check(!r.Tick(true, false, "Throne"), "nothing before the load has begun (still in the game the frame the save is handed over)");
        Check(!r.Tick(false, true, null) && !r.Tick(true, true, "Throne"), "nothing while loading");
        Check(r.Tick(true, false, "Throne") && r.Unloads == 1, "once back in the same area: unload");
        Check(!r.Tick(true, false, "Throne") && r.Unloads == 1, "and only once per load");
        r.LoadStarts("Throne", true); r.Tick(false, true, null);
        Check(!r.Tick(true, false, "Oleg") && r.SkippedOtherArea == 1 && r.Unloads == 1, "a load into another area: nothing (the game cleans up itself)");
        r.LoadStarts("Throne", false); r.Tick(false, true, null);
        Check(!r.Tick(true, false, "Throne"), "the host (not joined): nothing");
        r.LoadStarts(null, true); r.Tick(false, true, null);
        Check(!r.Tick(true, false, "Throne"), "a load from the main menu: nothing");
        r.LoadStarts("Throne", true); r.Tick(false, true, null); r.Cancel();
        Check(!r.Tick(true, false, "Throne"), "cancelled (switch off): nothing");
        return failed;
    }
}
