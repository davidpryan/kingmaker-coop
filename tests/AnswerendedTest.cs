using System;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>src/Answerended.cs: "answer n if-open" after this copy's earlier answer ended the conversation is met, not a
/// skipped step (PC run 2026-12-16 hollow68: six scenarios hollow on "no conversation is open here").</summary>
static class AnswerendedTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[answerended] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rules(); Scenarios(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "ANSWERENDED PASSED" : "ANSWERENDED: " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        var a = new Answerended();
        Check(a.WhenNoneOpen(10) == null, "no answer given yet: nothing open still skips (a conversation that never opened)");
        a.Answered("JubilostTOS_dialog", 100);
        string got = a.WhenNoneOpen(104);
        Check(got != null && got.StartsWith("ok: nothing left to answer: 'JubilostTOS_dialog'", StringComparison.Ordinal), "4 s after this copy's answer, a closed conversation is the condition met (" + got + ")");
        Check(a.WhenNoneOpen(104 + Answerended.Window) == null && a.WhenNoneOpen(99) == null, "past the window (or a clock before the answer) it skips again");
        a.Saw("party-print"); a.Saw("dialog-state"); a.Saw("end-dialog");
        Check(a.WhenNoneOpen(110) != null, "looks at the state between answers do not forget the answer");
        a.Saw("dialog-open");
        Check(a.WhenNoneOpen(110) == null, "a conversation started since (dialog-open) forgets it: its own answers must find it open");
        a.Answered("x", 200); a.Saw("fresh-counters");
        Check(a.WhenNoneOpen(201) == null, "a new scenario (fresh-counters) forgets it");
        foreach (string v in new[] { "talk", "start-dialog", "scene-talk", "spawn-talk" }) { a.Answered("x", 300); a.Saw(v); Check(a.WhenNoneOpen(301) == null, v + " starts a conversation and forgets the last answer"); }
    }

    /// <summary>The scenarios this was written for still answer with "if-open" after a first answer in the same conversation.</summary>
    static void Scenarios()
    {
        string dir = Path.Combine("tests", "scenarios");
        if (!Directory.Exists(dir)) { Check(true, "scenario folder not here; file check left out"); return; }
        string[] lines = File.ReadAllLines(Path.Combine(dir, "ch6-house-companions.txt"));
        int firstIfOpen = Array.FindIndex(lines, l => l.Trim() == "H answer 0 if-open");
        Check(firstIfOpen > 0 && lines.Take(firstIfOpen).Any(l => l.StartsWith("H dialog-open ", StringComparison.Ordinal)),
            "ch6-house-companions opens its conversation with dialog-open before its if-open answers");
    }
}
