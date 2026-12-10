using System;
using KingmakerCoop;

/// <summary>
/// The test bot's watch for the game held in EscMode with nothing open (src/Escwatch.cs). Run 906b (2026-12-09): after
/// the first turn-based fight's tutorial window was closed, the joined copy stayed in EscMode with no tutorial and no
/// Esc menu for the rest of the chunk (tb-surprise-round q906b010: the host's kill never applied there, "units.dead
/// host=1 here=0"; roundsave q906b009; the next scenarios could not start: "the client's copy: mode EscMode"). No ports.
/// </summary>
static class EscwatchTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[escwatch] " + what); if (!ok) failed++; }

    public static int Run() {
        var w = new Escwatch();
        // q906b010 on the joined copy: EscMode on, no tutorial window, the bot opened nothing
        Check(w.Tick(0.5f, true, false, false) == null, "EscMode with nothing open: not at once (a window may be opening this frame)");
        Check(w.Tick(0.5f, true, false, false) == null, "still under " + Escwatch.HoldSeconds + " s: left alone");
        string act = null;
        for (int i = 0; i < 4 && act == null; i++) act = w.Tick(0.5f, true, false, false);
        Check(act != null && act.Contains("EscMode"), "held " + Escwatch.HoldSeconds + " s with no tutorial and no window the bot opened: stopped (" + act + ")");
        Check(w.Stopped == 1, "counted once");
        Check(w.Tick(0.5f, true, false, false) == null, "the next half second after a stop: the time starts again");

        var t = new Escwatch();
        for (int i = 0; i < 20; i++) t.Tick(0.5f, true, true, false);
        Check(t.Stopped == 0, "a tutorial window open for 10 s: never stopped here (the tutorial closer closes it the game's way)");

        var b = new Escwatch();
        for (int i = 0; i < 20; i++) b.Tick(0.5f, true, false, true);
        Check(b.Stopped == 0, "the bot opened the Esc menu itself ('fullscreen EscapeMenu', n-standin, menu-pause): never stopped");

        var g = new Escwatch();
        g.Tick(1.5f, true, false, false);
        g.Tick(0.5f, false, false, false);
        Check(g.Tick(1.5f, true, false, false) == null, "EscMode that went away in between: the time starts again");
        return failed;
    }
}
