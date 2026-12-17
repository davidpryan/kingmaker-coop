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
            string soak = new Telemetry.Exceptions().Line("NullReferenceException: Object reference not set to an instance of an object",
                "Kingmaker.Player.UpdateCharacterLists () (at <07fa1e4d861841b39b8dfaa17d3b26f7>:0)\nKingmaker.Player.get_Party () (at <07fa1e4d861841b39b8dfaa17d3b26f7>:0)\n"
                + "Kingmaker.Controllers.SomeController.Tick (Kingmaker.EntitySystem.Entities.UnitEntityData unit, System.Int32 n) (at <07fa1e4d861841b39b8dfaa17d3b26f7>:0)\n", null);
            Check(soak.IndexOf("SomeController.Tick (UnitEntityData unit, Int32 n)", StringComparison.Ordinal) > 0 && soak.IndexOf("SomeController", StringComparison.Ordinal) < 300 && !soak.Contains("(at <"),
                "Mono's '(at <hash>:0)' and argument namespaces go, so the third frame (the reader) is inside the 300 characters a bring-back keeps (soak 2026-12-17): " + soak);
            Check(Telemetry.Exceptions.Frame("A.B () (at C:/x/y.cs:12)") == "A.B ()" && Telemetry.Exceptions.Frame("A.B (System.Collections.Generic.List`1<Kingmaker.X> l)") == "A.B (List`1<Kingmaker.X> l)" && Telemetry.Exceptions.Frame("plain") == "plain",
                "a frame: file and line go, a generic argument keeps its own parameter: " + Telemetry.Exceptions.Frame("A.B (System.Collections.Generic.List`1<Kingmaker.X> l)"));
            // PC fixtures-r16 (build-prologue-start): the bring-back keeps 300 characters of a line, and the context (marks of the stall
            // watch) came first, so the exception and its stack were cut off. The exception and its first frame come first now.
            string marks = "while loading; area OlegsTradingPost; last bot step: fixture-preset JamandisMansionThroneroom_Enter_Preset; marks: " + string.Join(" | ", new[] { "3.9 s ago: load begin", "21.9 s ago: load end, area OlegsTradingPost", "23.8 s ago: load begin", "54.9 s ago: load end, area X", "60 s ago: co-op save called back" });
            string cut = new Telemetry.Exceptions().Line("NullReferenceException: Object reference not set to an instance of an object", "Kingmaker.Area.SomePart.Load ()\nKingmaker.Game.LoadArea ()\n", marks);
            string first300 = cut.Substring(0, Math.Min(300, cut.Length));
            Check(first300.Contains("NullReferenceException") && first300.Contains("Kingmaker.Area.SomePart.Load ()"), "a long context: the first 300 characters still hold the exception and its first frame: " + first300);
            Check(cut.Contains("last bot step: fixture-preset") && cut.Contains("54.9 s ago"), "a long context: still in the line, after the stack");
            string longStack = string.Join("\n", new[] { "a", "b", "c", "d", "e", "f", "g", "h", "i", "j", "k", "l" });
            string l = new Telemetry.Exceptions().Line("X", longStack, "");
            Check(l.Contains("j <- ... | (first of its kind)") && !l.Contains("<- k"), "the stack is cut to " + Telemetry.Exceptions.StackLines + " lines: " + l);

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
