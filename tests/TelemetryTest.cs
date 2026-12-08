using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>Thread "telemetry": exception lines once per kind, the save watch, the load watch, roster lines. Game-free, no ports.</summary>
static class TelemetryTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[telemetry] " + what); if (!ok) failed++; }

    public static int Run() {
        try {
            var ex = new Telemetry.Exceptions();
            string stack = "Pathfinding.AstarPath.GetNearest (x)\nKingmaker.View.ObstacleAnalyzer.GetNearestNode (y)\nKingmaker.Something.Load ()\n";
            string a = ex.Line("NullReferenceException: Object reference not set", stack, "loading; area Varnhold; last bot step: H goto-area X");
            Check(a != null && a.Contains("first of its kind; loading; area Varnhold; last bot step: H goto-area X") && a.Contains("NullReferenceException") && a.Contains("Pathfinding.AstarPath.GetNearest (x) <- Kingmaker.View.ObstacleAnalyzer.GetNearestNode (y) <- Kingmaker.Something.Load ()"), "first exception: message, context and stack: " + a);
            Check(ex.Line("NullReferenceException: Object reference not set", stack, "other") == null && ex.Repeats == 1, "the same kind again: counted, not written");
            Check(ex.Line("NullReferenceException: Object reference not set", "Other.Place ()\n", null) != null, "same message, other place: written");
            for (int i = 0; i < Telemetry.Exceptions.MaxKinds + 5; i++) ex.Line("E" + i, "", null);
            Check(ex.OverCap > 0 && ex.Line("brand new", "", null) == null, "over the cap: counted, not written");
            string longStack = string.Join("\n", new[] { "a", "b", "c", "d", "e", "f", "g", "h", "i", "j", "k", "l" });
            string l = new Telemetry.Exceptions().Line("X", longStack, "");
            Check(l.EndsWith("j <- ...") && !l.Contains("<- k"), "the stack is cut to " + Telemetry.Exceptions.StackLines + " lines: " + l);

            var sw = new Telemetry.SaveWatch();
            double now = 0;
            Check(sw.Update(false, now, () => "x") == null, "no save: nothing");
            Check(sw.Update(true, now, () => "x") == null, "a save starts: nothing");
            now = 29; Check(sw.Update(true, now, () => "x") == null, "29 s: nothing");
            now = 31; string s30 = sw.Update(true, now, () => "bot save 'ch3' for 31 s");
            Check(s30 != null && s30.Contains("31 s") && s30.Contains("bot save 'ch3'"), "30 s: a line with the reason: " + s30);
            now = 60; Check(sw.Update(true, now, () => "x") == null, "60 s: nothing more");
            now = 121; Check(sw.Update(true, now, () => { throw new InvalidOperationException("boom"); }).Contains("could not be read: boom"), "120 s: a second line; a reason that throws is named");
            now = 130; string clear = sw.Update(false, now, null);
            Check(clear != null && clear.Contains("cleared after 130 s"), "cleared after a line: said once: " + clear);
            Check(sw.Update(false, now, null) == null, "nothing more after");
            sw.Update(true, 200, null); Check(sw.Update(false, 210, null) == null, "a short save that never got a line: nothing when it clears");

            var lw = new Telemetry.LoadWatch();
            string st = lw.Update(true, "CapitalThroneRoom", 10, () => "tag Area; last bot step: H goto-area VarnholdVarnhold_Enter");
            Check(st == "Co-op: telemetry: loading started (from area CapitalThroneRoom; tag Area; last bot step: H goto-area VarnholdVarnhold_Enter)", "load start: from where and why: " + st);
            Check(lw.Update(true, null, 50, null) == null, "40 s in: nothing");
            string s60 = lw.Update(true, null, 71, () => "tag Area");
            Check(s60 != null && s60.Contains("still loading after 61 s") && s60.Contains("no area yet; tag Area"), "60 s: still loading: " + s60);
            string end = lw.Update(false, "VarnholdVanished", 81.5, null);
            Check(end == "Co-op: telemetry: loading ended after 71.5 s; area VarnholdVanished", "load end: how long and where: " + end);
            Check(lw.Update(false, "VarnholdVanished", 90, null) == null && !lw.Loading, "no load: nothing");

            string e1 = Telemetry.RosterEntry("Amiri", "1234567890abc", 30, 42, 12, false);
            Check(e1 == "Amiri[12345678] 30/42 dmg 12", "roster entry: " + e1);
            Check(Telemetry.RosterEntry("Bandit", "ab", 0, 10, 15, true) == "Bandit[ab] dead dmg 15", "roster entry, dead");
            var list = new List<string> { "a", "b", "c" };
            string r = Telemetry.Roster("combat started", list, 2);
            Check(r == "Co-op: telemetry: combat started (3 unit(s), hp left/max per copy): a; b; ... 1 more", "roster line with a cap: " + r);
        }
        catch (Exception e) { Check(false, "unexpected exception " + e); }
        Console.WriteLine(failed == 0 ? "TELEMETRY PASSED" : "TELEMETRY: " + failed + " FAILED");
        return failed;
    }
}
