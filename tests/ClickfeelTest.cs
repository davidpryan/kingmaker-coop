using System;
using KingmakerCoop;

/// <summary>Issue #472 ("click feel"): the click-to-start tracker of this player's own orders. No network, no game.</summary>
static class ClickfeelTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[clickfeel] " + what); if (!ok) failed++; }

    public static int Run() {
        Clickfeel before = Clickfeel.Current;
        try { Delays(); Outcomes(); StartLook(); Window(); Lines(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Clickfeel.Current = before;
        Console.WriteLine(failed == 0 ? "CLICKFEEL PASSED" : "CLICKFEEL: " + failed + " FAILED");
        return failed;
    }

    /// <summary>A tracker on a fake clock; tags are int[] { state }.</summary>
    static Clickfeel New(double[] clock) { var c = new Clickfeel(); c.Clock = () => clock[0]; return c; }
    static int State(object tag) { return ((int[])tag)[0]; }

    static void Delays()
    {
        var t = new double[] { 10 };
        Clickfeel c = New(t);
        Check(c.BotAnswer(20).Contains("no orders started yet") && c.Line() == "", "nothing measured before the first order; no report line");
        // three moves: started after 16, 33 and 300 ms; one attack after 50 ms
        double[] delays = { 0.016, 0.033, 0.300 };
        for (int i = 0; i < delays.Length; i++)
        {
            var tag = new[] { 0 };
            c.Begin("u" + i, "Move", tag, false);
            Check(c.Waiting == 1, "an order waits for its start (" + i + ")");
            c.Poll(State);   // same frame: not started
            t[0] += delays[i]; tag[0] = 1; c.Poll(State);
            Check(c.Waiting == 0, "a started order no longer waits (" + i + ")");
        }
        var atk = new[] { 0 };
        c.Begin("u9", "Attack", atk, false); t[0] += 0.05; atk[0] = 1; c.Poll(State);
        double median, worst; int used;
        Check(c.Delays(20, "Move", out median, out worst, out used) && used == 3 && Math.Abs(median - 0.033) < 1e-6 && Math.Abs(worst - 0.3) < 1e-6, "move delays: median 33 ms, worst 300 ms of 3");
        Check(c.Delays(20, null, out median, out worst, out used) && used == 4 && Math.Abs(median - (0.033 + 0.05) / 2) < 1e-6, "all kinds: median of an even count is the middle pair's mean");
        Check(c.Delays(2, null, out median, out worst, out used) && used == 2 && Math.Abs(worst - 0.3) < 1e-6, "the newest n only (n = 2: the 300 ms move and the attack)");
        Check(c.StartedAtOnce == 3 && c.StartedLate == 1, "within 250 ms counts as started at once, 300 ms as late");
        // an order given while paused is tracked but not sampled
        var p = new[] { 0 };
        c.Begin("u5", "Move", p, true); t[0] += 4; p[0] = 1; c.Poll(State);
        Check(c.PausedOrders == 1 && c.Delays(64, null, out median, out worst, out used) && used == 4, "an order given while paused gives no delay sample (its start waits for the unpause)");
        // the ring keeps the newest Keep
        Clickfeel r = New(t);
        for (int i = 0; i < Clickfeel.Keep + 10; i++) { var g = new[] { 1 }; r.Begin("x", "Move", g, false); t[0] += 0.001 * (i + 1); r.Poll(State); }
        Check(r.Delays(1000, null, out median, out worst, out used) && used == Clickfeel.Keep && Math.Abs(worst - 0.001 * (Clickfeel.Keep + 10)) < 1e-9, "at most Keep delays are kept, the newest");
    }

    static void Outcomes()
    {
        var t = new double[] { 0 };
        Clickfeel c = New(t);
        double window = 2;
        var a = new[] { 1 }; c.Begin("a", "Move", a, false); c.Poll(State);
        var b = new[] { 1 }; c.Begin("b", "Move", b, false); c.Poll(State);
        var d = new[] { 1 }; c.Begin("d", "Move", d, false); c.Poll(State);
        var g = new[] { 0 }; c.Begin("g", "Move", g, false); c.Poll(State);
        c.Refused("b");
        c.PositionCorrected("d", true);
        c.PositionCorrected("d", false);   // one correction per order
        c.PositionCorrected("nobody", false);
        Check(c.Watching("a") && !c.Watching("b") && !c.Watching("d"), "a corrected order is no longer watched");
        t[0] = 1; c.Tick(window);
        Check(c.Open == 4 && c.Confirmed == 0, "nothing closes inside the window");
        t[0] = 2.5; c.Tick(window);
        Check(c.Open == 0, "every order closes after its window");
        Check(c.Confirmed == 1 && c.Corrected == 2 && c.CorrectedRefused == 1 && c.CorrectedPath == 1 && c.CorrectedGlided == 1 && c.NeverStarted == 1,
            "a: confirmed; b: refused; d: one position correction (glided); g: never started. " + c.Counters());
        c.PositionCorrected("a", false);
        Check(c.Corrected == 2, "a correction after the window does not count against a closed order");
        // a new order for the same unit closes the old one
        var e1 = new[] { 1 }; c.Begin("e", "Move", e1, false); c.Poll(State);
        var e2 = new[] { 0 }; c.Begin("e", "Move", e2, false);
        Check(c.Replaced == 1 && c.Confirmed == 2 && c.Open == 1 && c.TagOf("e") == (object)e2, "a newer order replaces the older (the older, started and not corrected, counts as confirmed)");
        // a gone order (2) and one that never answers
        var gone = new[] { 2 }; c.Begin("f", "Attack", gone, false); c.Poll(State);
        Check(c.Waiting == 1, "a gone order no longer waits (only e's newer one does)");
        c.Poll(tag => { throw new InvalidOperationException(); });
        Check(c.Waiting == 0, "a state check that throws counts the order as gone");
    }

    static void StartLook()
    {
        Check(Clickfeel.StateOf(true, false, true, false) == 1 && Clickfeel.StateOf(false, true, false, false) == 2 && Clickfeel.StateOf(false, false, false, false) == 0,
            "an order is started when the game says so, gone when it finished first, else waiting");
        Check(Clickfeel.StateOf(false, false, false, true) == 1 && Clickfeel.StateOf(false, false, true, true) == 0,
            "run A: a unit that stood and walks now has started its order (moves too); one that was already walking has not yet");
    }

    static void Window()
    {
        Check(Math.Abs(Clickfeel.WindowFor(0) - 1.5) < 1e-9 && Math.Abs(Clickfeel.WindowFor(0.5) - 2.0) < 1e-9 && Math.Abs(Clickfeel.WindowFor(10) - 5) < 1e-9
            && Math.Abs(Clickfeel.WindowFor(double.NaN) - 1.5) < 1e-9 && Math.Abs(Clickfeel.WindowFor(-1) - 1.5) < 1e-9,
            "the window is 1 s + two round trips, 1.5 to 5 s");
    }

    static void Lines()
    {
        var t = new double[] { 0 };
        Clickfeel c = New(t);
        var m = new[] { 0 }; c.Begin("u", "Move", m, false); t[0] = 0.02; m[0] = 1; c.Poll(State);
        c.NoteHost("u", 3f, 4f);
        float x, z;
        Check(c.HostPosition("u", out x, out z) && x == 3f && z == 4f && !c.HostPosition("v", out x, out z), "the host's newest position of an own unit is kept for the bot");
        string line = c.Line();
        Check(line.StartsWith("click-to-start") && line.Contains("median 20 ms") && line.Contains("orders 1, at once 1"), "report line: " + line);
        string bot = c.BotAnswer(0);
        Check(bot.StartsWith("ok: last 20:") && bot.Contains("move median 20 ms") && bot.Contains("open 1"), "bot answer: " + bot);
        // the frame-cost report and the network line carry it
        Clickfeel.Current = c;
        Check(Framecost.Report().Contains("click-to-start"), "the frame-cost report has the click-to-start line");
        Clickfeel.Current = new Clickfeel();
        Check(!Framecost.Report().Contains("click-to-start"), "no line before this copy's first own order");
        Check(FeatureSwitches.Find(FeatureSwitches.ClickFeel) != null && !FeatureSwitches.On(FeatureSwitches.ClickFeel) && FeatureSwitches.Find(FeatureSwitches.ClickFeel).OptIn,
            "switch clickfeel exists and is opt-in (off by default)");
    }
}
