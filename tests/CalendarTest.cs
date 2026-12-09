using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>Risk items G and H (src/Calendar.cs, src/Strand.cs): the story's game-over ladders, the jump the bot makes, the
/// verdict on two copies' days, the quest report and the stranded-quest comparison. No network.</summary>
static class CalendarTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[calendar] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Table(); Jump(); RiverWar(); Verdicts(); Answer(); Quests(); Chapter(); Files(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "CALENDAR PASSED" : "CALENDAR: " + failed + " FAILED");
        return failed;
    }

    static void Table() {
        foreach (var l in Calendar.Ladders) {
            Check(l.Rungs.Select(r => r.Day).SequenceEqual(l.Rungs.Select(r => r.Day).OrderBy(d => d)) && l.Rungs.Select(r => r.Day).Distinct().Count() == l.Rungs.Length, l.Key + ": rung days rise and none repeats");
            Check(l.Over != null && l.Over.Day == l.Rungs.Max(r => r.Day) || l.Key == "bloom", l.Key + ": the game over is the last rung" + (l.Key == "bloom" ? " (bloom has two: 486, 487)" : ""));
        }
        var t = Calendar.Find("troll");
        Check(t != null && t.Over.Day == 278 && t.Rungs.Length == 6 && Calendar.Passed(t, 217) == 0 && Calendar.Passed(t, 218) == 1 && Calendar.Passed(t, 278) == 6, "Troll Trouble: five warnings from day 218, the attack on day 278");
        Check(Calendar.IsOver(t, 278) && !Calendar.IsOver(t, 277) && Calendar.Next(t, 271).Day == 278 && Calendar.Next(t, 278) == null, "the game over is reached on its own day; nothing follows it");
        Check(Calendar.Find("Season") == Calendar.Find("bloom") && Calendar.Find("var") != null && Calendar.Find("nope") == null && Calendar.Find("") == null, "a ladder is found by key or by a part of its title");
        var rv = Calendar.Find("rivers");
        Check(rv != null && rv.Over.Day == 1249 && rv.Rungs.Length == 3 && Calendar.Passed(rv, 1084) == 0 && Calendar.Passed(rv, 1085) == 1 && Calendar.Passed(rv, 1189) == 2 && Calendar.IsOver(rv, 1249) && !Calendar.IsOver(rv, 1248), "War of the River Kings: war begins 1085, warning 1189, game over 1249 (the wiki's default-timeline days; the real limit moves with the Rushlight result)");
        Check(Calendar.Find("war of") == rv && Calendar.Find("river") == rv, "the war ladder is found by a part of its title");
        Check(Calendar.Word(1249).EndsWith(",rivers") && !Calendar.Word(1248).EndsWith("rivers") && Calendar.Compare(1248, 1249) == Calendar.Verdict.JoinedAhead && Calendar.Compare(1249, 1248) == Calendar.Verdict.JoinedBehind, "the war's game over shows in the word and in the verdict on the day it is reached");
        var vh = Calendar.Find("varnhold");
        Check(vh != null && vh.Rungs.Length == 6 && vh.Over.Day == 690 && vh.Rungs.Select(r => r.Day).SequenceEqual(new[] { 630, 660, 669, 676, 683, 690 }), "Varnhold: the five Magical Energy warnings and Call of Abaddon from the game's Kingdom Event Timeline (630, 660, 669, 676, 683, 690)");
        Check(Calendar.Compare(661, 669) == Calendar.Verdict.JoinedAhead && Calendar.Compare(669, 661) == Calendar.Verdict.JoinedBehind && Calendar.Compare(661, 668) == Calendar.Verdict.Same,
            "a joined copy past the three-weeks warning (669) while the host is on 661 is ahead (with only the first and last warning it compared Same)");
        var wl = Calendar.Find("warlord");
        Check(wl != null && wl.Over.Day == 940 && wl.Rungs.Select(r => r.Day).SequenceEqual(new[] { 880, 910, 919, 926, 933, 940 }), "Twice-Born Warlord: the five Barbarians warnings and the game over from the Kingdom Event Timeline (880, 910, 919, 926, 933, 940)");
        Check(Calendar.Compare(905, 910) == Calendar.Verdict.JoinedAhead && Calendar.Compare(912, 918) == Calendar.Verdict.Same,
            "a joined copy past the one-month warning (910) while the host is on 905 is ahead (with only 880 and 933 it compared Same)");
        Calendar.Ladder lj; int dj;
        Check(Calendar.ParseJump(new[] { "calendar-jump", "rivers", "over", "before", "2" }, out lj, out dj) == null && dj == 1247, "calendar-jump rivers over before 2: day 1247");
    }

    static void Jump() {
        Calendar.Ladder l; int day;
        Check(Calendar.ParseJump(new[] { "calendar-jump", "troll" }, out l, out day) == null && day == 217, "default: one day before the first rung (217)");
        Check(Calendar.ParseJump(new[] { "calendar-jump", "troll", "over", "before", "3" }, out l, out day) == null && day == 275, "'over before 3': three days before the game-over rung (275)");
        Check(Calendar.ParseJump(new[] { "calendar-jump", "bloom", "1", "before", "0" }, out l, out day) == null && day == 480, "rung 1 of bloom, 0 days before: its own day (480)");
        string bad = Calendar.ParseJump(new[] { "calendar-jump", "troll", "9" }, out l, out day);
        Check(bad != null && bad.StartsWith("fail:"), "a rung that is not on the ladder is refused (" + bad + ")");
        Check(Calendar.ParseJump(new[] { "calendar-jump" }, out l, out day).StartsWith("fail:") && Calendar.ParseJump(new[] { "calendar-jump", "x" }, out l, out day).StartsWith("fail:")
            && Calendar.ParseJump(new[] { "calendar-jump", "troll", "before" }, out l, out day).StartsWith("fail:") && Calendar.ParseJump(new[] { "calendar-jump", "troll", "before", "999" }, out l, out day).StartsWith("fail:"), "no ladder, an unknown one, a missing or too big 'before' are refused");
        Check(Calendar.JumpDay(Calendar.Find("troll"), 0, 500) == 1, "never below day 1");
    }

    // Chapter 5: the war's end moves with the Rushlight result (ktc51-Linzi_WarStart cues 0032/0033/0036, blueprint dump).
    static void RiverWar() {
        Check(Calendar.RiverWarDays(3) == 240 && Calendar.RiverWarDays(2) == 210 && Calendar.RiverWarDays(1) == 150 && Calendar.RiverWarDays(4) == 150 && Calendar.RiverWarDays(0) == 150,
            "Rushlight result 3: 240 days, 2: 210, any other (the cue with no condition): 150");
        Check(Calendar.RiverWarCore(3) == 2 && Calendar.RiverWarCore(2) == 4 && Calendar.RiverWarCore(4) == 8, "PitaxWarCoreValue 2, 4 or 8 by the same result");
        var w = Calendar.RiverWar(1000, 3);
        Check(w.Key == "rivers" && w.Rungs.Length == 6 && w.Over.Day == 1240 && w.Rungs[0].Day == 1180 && w.Rungs[1].Day == 1210 && w.Rungs[4].Day == 1233,
            "a war begun on day 1000 after result 3: warnings 1180 (2 months), 1210 (1 month) ... 1233 (1 week), the end on 1240");
        Check(w.Rungs.Select(r => r.Day).SequenceEqual(w.Rungs.Select(r => r.Day).OrderBy(d => d)) && w.Rungs.Count(r => r.GameOver) == 1 && w.Over == w.Rungs[5],
            "the rungs rise and only the last is the game over");
        Check(Calendar.RiverWar(1000, 1).Over.Day == 1150 && Calendar.RiverWar(1000, 1).Rungs[0].Day == 1090 && Calendar.RiverWar(1000, 2).Over.Day == 1210,
            "result 1 ends on 1150 (first warning 1090); result 2 on 1210");
        Calendar.Ladder l; int day;
        Check(Calendar.ParseJump(new[] { "calendar-jump", "rivers", "from", "1000", "result", "2", "over", "before", "2" }, out l, out day) == null && day == 1208 && l.Over.Day == 1210,
            "calendar-jump rivers from 1000 result 2 over before 2: day 1208");
        Check(Calendar.ParseJump(new[] { "calendar-jump", "rivers", "0", "from", "1000", "result", "4" }, out l, out day) == null && day == 1089,
            "rung 0 (the 2-months warning) of a result-4 war from day 1000: one day before day 1090");
        Check(Calendar.ParseJump(new[] { "calendar-jump", "rivers", "5", "from", "1000", "result", "3" }, out l, out day) == null && day == 1239,
            "rung 5 exists on the relative ladder (6 rungs), not on the wiki's (3 rungs)");
        Check(Calendar.ParseJump(new[] { "calendar-jump", "rivers", "5" }, out l, out day).StartsWith("fail:"), "rung 5 is not on the wiki's 3-rung ladder");
        Check(Calendar.ParseJump(new[] { "calendar-jump", "rivers", "from", "1000" }, out l, out day).StartsWith("fail:") && Calendar.ParseJump(new[] { "calendar-jump", "rivers", "result", "2" }, out l, out day).StartsWith("fail:"),
            "'from' without 'result' (or the other way round) is refused");
        Check(Calendar.ParseJump(new[] { "calendar-jump", "troll", "from", "1000", "result", "2" }, out l, out day).StartsWith("fail:") && Calendar.ParseJump(new[] { "calendar-jump", "rivers", "from", "x", "result", "2" }, out l, out day).StartsWith("fail:"),
            "'from'/'result' on another ladder, or not a number, are refused");
        Check(Calendar.ParseJump(new[] { "calendar-jump", "rivers", "over" }, out l, out day) == null && day == 1248, "without 'from' the wiki's ladder still answers (1249 - 1)");
    }

    static void Verdicts() {
        Check(Calendar.Compare(217, 217) == Calendar.Verdict.Same && Calendar.Compare(250, 250) == Calendar.Verdict.Same, "same day: same");
        Check(Calendar.Compare(217, 218) == Calendar.Verdict.JoinedAhead, "a joined copy a day ahead has fired the first warning alone: AHEAD (the bug)");
        Check(Calendar.Compare(218, 217) == Calendar.Verdict.JoinedBehind, "a joined copy behind the host is only waiting for the state check: BEHIND");
        Check(Calendar.Compare(100, 105) == Calendar.Verdict.Same, "a few days apart between rungs is not a difference for the ladders");
        Check(Calendar.Compare(277, 278) == Calendar.Verdict.JoinedAhead && Calendar.Word(278).EndsWith("over=troll") && Calendar.Word(277).EndsWith("over=-"), "the game-over day shows in the word on the day it is reached");
        Check(Calendar.Word(217) == Calendar.Word(217) && Calendar.Word(217) != Calendar.Word(218) && !Calendar.Word(300).Contains(" "), "the word has no spaces and differs across a rung");
        Check(Calendar.Line(217).Contains("Troll Trouble") && Calendar.Line(217).Contains("1 day(s) away") && Calendar.Line(275).Contains("GAME OVER") && Calendar.Line(5000).Contains("behind"), "the log line names the next rung");
    }

    // Full suite 2026-12-09: calendar-print answered Word alone, so "expect-same calendar" found no word "calendar".
    static void Answer() {
        Check(Calendar.Answer(278) == "calendar " + Calendar.Word(278) && TestBot.WordsAfter("ok: " + Calendar.Answer(278), "calendar", 1) == Calendar.Word(278), "the answer carries the word 'calendar' and then the calendar word");
    }

    static void Quests() {
        var host = new[] { new KeyValuePair<string, int>("Second Breath", 3), new KeyValuePair<string, int>("A", 1) };
        string word = Strand.Word(host);
        Check(word == "quests A=1,Second_Breath=3", "the quest word is sorted and has no spaces (" + word + ")");
        var back = Strand.Read(word);
        Check(back.Count == 2 && back["Second_Breath"] == 3 && Strand.Read("quests -").Count == 0 && Strand.Read(null).Count == 0, "the word reads back");
        Check(Strand.Differences(back, Strand.Read(word)).Count == 0, "equal reports: no difference");
        var joined = new Dictionary<string, int> { { "Second_Breath", 1 }, { "A", 1 } };
        var diff = Strand.Differences(back, joined);
        Check(diff.Count == 1 && diff[0].Contains("REVIVED") && diff[0].Contains("host failed"), "a quest the host failed but the joined copy has started is REVIVED (" + string.Join("|", diff.ToArray()) + ")");
        var behind = Strand.Differences(new Dictionary<string, int> { { "A", 1 } }, new Dictionary<string, int>());
        Check(behind.Count == 1 && !behind[0].Contains("REVIVED") && behind[0].Contains("joined none"), "a quest the joined copy lacks is a difference, not a revival");
        Check(Strand.IsStranded(Strand.Started, 2, 3) && !Strand.IsStranded(Strand.Started, 3, 3) && !Strand.IsStranded(Strand.Failed, 2, 3), "stranded: still started after the chapter moved on");
    }

    static void Chapter() {
        int c;
        Check(Strand.CheckChapterSet(new[] { "chapter-set", "3" }, 21, out c) == null && c == 31, "a chapter number sets the game's chapter x 10 + part (3 -> 31)");
        Check(Strand.CheckChapterSet(new[] { "chapter-set", "32" }, 31, out c) == null && c == 32, "the game's own value is written as given");
        Check(Strand.CheckChapterSet(new[] { "chapter-set", "21" }, 21, out c) == null, "the same chapter is fine");
        Check(Strand.CheckChapterSet(new[] { "chapter-set", "1" }, 21, out c).StartsWith("skip:") && Strand.CheckChapterSet(new[] { "chapter-set", "3" }, 41, out c).StartsWith("skip:"), "backwards is skipped, the game never goes back");
        Check(Strand.CheckChapterSet(new[] { "chapter-set", "0" }, 21, out c).StartsWith("fail:") && Strand.CheckChapterSet(new[] { "chapter-set" }, 21, out c).StartsWith("fail:") && Strand.CheckChapterSet(new[] { "chapter-set", "100" }, 21, out c).StartsWith("fail:"), "0, 100 and a missing number are refused");
    }

    static void Files() {
        string root = Directory.GetCurrentDirectory();
        while (root != null && !Directory.Exists(Path.Combine(root, "tests", "scenarios"))) root = Path.GetDirectoryName(root);
        if (root == null) { Check(false, "scenario files: not found from here (run the suite from the repository)"); return; }
        foreach (string name in new[] { "deadline-ladder", "chapter-strand", "dlc-event-guest" }) {
            string f = Path.Combine(root, "tests", "scenarios", name + ".txt");
            Check(File.Exists(f), name + ".txt exists");
            if (!File.Exists(f)) continue;
            string[] lines = File.ReadAllLines(f);
            Check(lines.Any(x => x.StartsWith("# features:")) && lines.Any(x => x.StartsWith("# Passing:")) && lines.Any(x => x.StartsWith("# Needs:")), name + ": header names features, needs and passing");
            Check(lines.Any(x => x.StartsWith("H backup-save ")) && lines.Any(x => x.StartsWith("always H backup-load ") || x.StartsWith("always H fixture-load ")), name + ": takes a backup and goes back to it");
            foreach (string x in lines.Where(y => y.StartsWith("H calendar-jump ") || y.StartsWith("C calendar-jump ")).Take(3)) {
                Calendar.Ladder l; int d;
                Check(Calendar.ParseJump(x.Substring(2).Split(' '), out l, out d) == null, name + ": '" + x + "' parses");
            }
        }
    }
}
