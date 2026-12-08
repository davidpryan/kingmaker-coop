using System;
using KingmakerCoop;

/// <summary>Thread "stallwatch": the stall line, its part and step, the line when frames come back. Game-free, no ports.</summary>
static class StallwatchTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[stallwatch] " + what); if (!ok) failed++; }

    public static int Run() {
        try {
            double now = 100;
            var w = new Stallwatch { Seconds = () => now };
            Check(w.Check() == null, "before the first beat nothing is watched");
            now += 60; Check(w.Check() == null, "a long start before any frame says nothing");
            w.Beat(); w.Part("bridge"); w.Step("H negl-apply 0 1");
            now += 5; Check(w.Check() == null, "5 s without a frame: no line");
            now += 6;
            string line = w.Check();
            Check(line != null && line.Contains("11 s") && line.Contains("\"bridge\"") && line.Contains("H negl-apply 0 1"), "11 s: the stall line names the time, the part and the step: " + line);
            now += 30; Check(w.Check() == null, "one line per stall");
            w.Beat();
            string back = w.Check();
            Check(back != null && back.Contains("frames again") && back.Contains("41 s"), "frames again: one line with the length: " + back);
            Check(w.Check() == null && w.Stalls == 1, "nothing more, one stall counted");
            w.Part(null); now += 12;
            string outside = w.Check();
            Check(outside != null && outside.Contains("outside the mod's frame part"), "a stall outside the mod's frame says so: " + outside);
            Check(w.Stalls == 2, "second stall counted");
            // telemetry: breadcrumbs, newest first, in the stall line
            var m = new Stallwatch { Seconds = () => now };
            Check(m.Marks() == "", "no marks: empty");
            m.Beat();
            m.Mark("zone actions begin enter Z1"); now += 1; m.Mark("zone actions end");
            now += 0.5; m.Mark("zone actions begin exit Z2");
            now += 11;
            string ms = m.Check();
            Check(ms != null && ms.Contains("recent marks (newest first): 11.0 s ago: zone actions begin exit Z2 | 11.5 s ago: zone actions end | 12.5 s ago: zone actions begin enter Z1"), "the stall line lists the marks newest first with their age: " + ms);
            for (int i = 0; i < Stallwatch.MarkCount + 3; i++) m.Mark("m" + i);
            string all = m.Marks();
            Check(all.Split('|').Length == Stallwatch.MarkCount && all.Contains("m" + (Stallwatch.MarkCount + 2)) && !all.Contains("m2 "), "only the last " + Stallwatch.MarkCount + " marks are kept: " + all);
        }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "STALLWATCH PASSED" : "STALLWATCH: " + failed + " FAILED");
        return failed;
    }
}
