// Blueprint scan S5 (switch "dialoghist"): the dialog history in the state check (src/Dialoghist.cs), report only.
// No sockets.
using System;
using System.Collections.Generic;
using KingmakerCoop;

static class DialoghistTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[dialoghist] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        var cues = new List<string> { "guid-a", "guid-b", "guid-c" };
        string f = Dialoghist.Fold(cues);
        Check(f.StartsWith("3#") && f.Length == "3#".Length + 8, "count and an 8-digit hash: " + f);
        var shuffled = new List<string> { "guid-c", "guid-a", "guid-b" };
        Check(Dialoghist.Fold(shuffled) == f, "the order does not matter (the game's sets have none)");
        Check(Dialoghist.Fold(new List<string> { "guid-a", "guid-b", "guid-d" }) != f, "another entry, same count: another hash");
        Check(Dialoghist.Fold(new List<string> { "guid-a", "guid-b" }) != f, "one cue fewer: another value");
        Check(Dialoghist.Fold(new List<string> { "guid-a", "guid-a" }) != Dialoghist.Fold(new List<string>()), "an entry twice is not the same as none (a sum, not an xor)");
        Check(Dialoghist.Fold(null) == "0" && Dialoghist.Fold(new string[0]) == "0", "none: \"0\"");
        // Near-equal guids (one character apart) must not cancel out in the sum.
        Check(Dialoghist.Fold(new[] { "ab", "ba" }) != Dialoghist.Fold(new[] { "aa", "bb" }), "near-equal entries do not add up alike");

        Check(Dialoghist.KeyOf("cues") == Dialoghist.CuesKey && Dialoghist.KeyOf("checks") == Dialoghist.ChecksKey && Dialoghist.KeyOf("x") == null, "keys by part");
        foreach (string p in Dialoghist.Parts)
            Check(Session.IsReportOnly(Dialoghist.KeyOf(p)) && Dialoghist.Kind(Dialoghist.KeyOf(p)) == "dlg" + p, "info.dialog." + p + " is report only, kind dlg" + p);
        Check(Dialoghist.Kind("info.dialog.x") == null && Dialoghist.Kind("story.flags") == null, "no kind for other keys");

        var v = new Dictionary<string, string> { { Dialoghist.CuesKey, "3#00000001" }, { Dialoghist.AnswersKey, "1#00000002" } };
        string line = Dialoghist.Line(v);
        Check(line == "cues 3#00000001 answers 1#00000002 dialogs 0 checks 0", "the bot line, missing parts as 0: " + line);
        Check(TestBot.WordsAfter("ok: " + line, "cues", 1) == "3#00000001" && TestBot.WordsAfter("ok: " + line, "answers", 1) == "1#00000002", "expect-same cues / answers read one word each");

        string names = Dialoghist.Names(new[] { "Cue_0003", "Cue_0001", "Answer_7", "cue_0002" }, "cue");
        Check(names == "3 of 4: Cue_0001, Cue_0003, cue_0002", "names: filter ignores case, sorted: " + names);
        var lots = new List<string>(); for (int i = 0; i < 50; i++) lots.Add("C" + i.ToString("00"));
        Check(Dialoghist.Names(lots, "").EndsWith(" +" + (50 - Dialoghist.MaxNames)), "at most " + Dialoghist.MaxNames + " names, then +n");
        Check(Dialoghist.Names(null, "") == "0 of 0: -", "no names");

        Check(Dialoghist.Noted("info.npcs.out: host=0 here=1; info.dialog.answers: host=4#aa here=3#bb"), "notes naming a dialog key are seen");
        Check(!Dialoghist.Noted("info.npcs.out: host=0 here=1") && !Dialoghist.Noted(null), "and only those");

        // The cache: rebuilt when a count changes or the history object is another one (a save loaded), not otherwise.
        var c = new Dialoghist.Cache();
        object a = new object(), b = new object();
        Check(c.Stale(a, 0, 3), "first look: stale");
        c.Set(0, 3, "3#x");
        Check(!c.Stale(a, 0, 3) && c.Value(0) == "3#x", "same owner, same count: the kept value");
        Check(c.Stale(a, 0, 4), "count changed: stale");
        c.Set(0, 4, "4#y");
        Check(c.Stale(b, 0, 4) && c.Value(0) == null, "another owner (a save loaded): stale, the old value dropped");
        Check(c.Rebuilds == 2, "two rebuilds counted");

        Check(FeatureSwitches.Find(FeatureSwitches.DialogHist) != null && FeatureSwitches.Find(FeatureSwitches.DialogHist).Default, "the switch dialoghist exists and is on by default");
        return failed;
    }
}
