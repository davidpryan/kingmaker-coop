using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>The rules of the kingdom risk shortcuts (src/Kingdomrisk.cs) and the shape of the kingdom risk scenarios.</summary>
public static class KingdomriskTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[kingdomrisk] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        int d;
        Check(Kingdomrisk.Days(new[] { "kingdom-days", "60" }, out d) == null && d == 60, "kingdom-days 60 is allowed");
        Check(Kingdomrisk.Days(new[] { "kingdom-days", "120" }, out d) == null && d == 120, "kingdom-days 120 is the most");
        Check(Kingdomrisk.Days(new[] { "kingdom-days", "121" }, out d).StartsWith("fail:") && Kingdomrisk.Days(new[] { "kingdom-days", "0" }, out d).StartsWith("fail:")
            && Kingdomrisk.Days(new[] { "kingdom-days", "x" }, out d).StartsWith("fail:") && Kingdomrisk.Days(new[] { "kingdom-days" }, out d).StartsWith("fail:"), "0, 121, words and no number are refused");

        string stat; int v;
        Check(Kingdomrisk.StatArgs(new[] { "kingdom-stat", "Loyalty", "7" }, out stat, out v) == null && stat == "Loyalty" && v == 7, "kingdom-stat Loyalty 7 is read");
        Check(Kingdomrisk.StatArgs(new[] { "kingdom-stat", "Loyalty", "-1" }, out stat, out v).StartsWith("fail:") && Kingdomrisk.StatArgs(new[] { "kingdom-stat", "Loyalty", "501" }, out stat, out v).StartsWith("fail:")
            && Kingdomrisk.StatArgs(new[] { "kingdom-stat", "Loyalty" }, out stat, out v).StartsWith("fail:"), "a negative, a too large and a missing value are refused");

        var names = new List<string> { "Community", "Loyalty", "Military", "Economy", "Relations", "Divine", "Arcane", "Stability", "Culture", "Espionage" };
        string why;
        Check(Kingdomrisk.StatChoice(names, "loyalty", out why) == 1, "an exact name in any case");
        Check(Kingdomrisk.StatChoice(names, "mil", out why) == 2, "a unique start");
        Check(Kingdomrisk.StatChoice(names, "ecDo", out why) == -1 && why.Contains("no stat"), "no match says so (" + why + ")");
        Check(Kingdomrisk.StatChoice(new List<string> { "Divine", "Divination" }, "div", out why) == -1 && why.Contains("several"), "two starts are refused (" + why + ")");
        Check(Kingdomrisk.StatChoice(new List<string> { "Divine", "Arcane" }, "can", out why) == 1, "a unique contained part");
        Check(Kingdomrisk.StatChoice(names, "", out why) == -1, "an empty word is refused");

        Check(Kingdomrisk.StatsToken(new[] { "Community", "Loyalty" }, new[] { 12, -3 }, new[] { 1, 0 }) == "Community:12:1,Loyalty:-3:0", "stats are one word");
        Check(Kingdomrisk.StatsToken(new string[0], new int[0], new int[0]) == "none", "no stats read as none");
        Check(Kingdomrisk.ListToken(new[] { "Tsanna Dreng", "" }) == "Tsanna_Dreng,none" && Kingdomrisk.ListToken(null) == "none", "lists are one word");
        Check(!Kingdomrisk.Word("a, b: c;d").Any(char.IsWhiteSpace) && Kingdomrisk.Word("a, b: c;d") == "a__b__c_d", "a word has no spaces, commas or colons");

        Check(Kingdomrisk.Ticks(10, 24, 14) == 1 && Kingdomrisk.Ticks(0, 13, 14) == 0 && Kingdomrisk.Ticks(0, 28, 14) == 2 && Kingdomrisk.Ticks(5, 5, 2) == 0 && Kingdomrisk.Ticks(0, 6, 2) == 3 && Kingdomrisk.Ticks(0, 6, 0) == 0, "penalty ticks over a stretch of days");

        ScenarioShape();
        Check(Kingdomrisk.GiftAnswer(false, true, 1, 10, 5, "A") == null && Kingdomrisk.GiftAnswer(true, true, 1, 10, 5, "A") == null, "a ready gift: the caller collects it");
        Check(Kingdomrisk.GiftAnswer(false, false, 2, 3, 17, "A").StartsWith("ok: gift asked") && Kingdomrisk.GiftAnswer(true, false, 2, 3, 17, "A").StartsWith("fail: the gift of A is not ready: day 3, ready on day 17"),
            "PC job 2026-12-16 kingdom-artisan: a gift in production is an ok ask, and a collect before its day fails naming the day");
        Check(Kingdomrisk.GiftAnswer(false, false, 0, 3, 0, "A").StartsWith("skip: the game made no gift") && Kingdomrisk.GiftAnswer(true, false, 0, 3, 0, "A").StartsWith("fail:"),
            "nothing in production: the ask skips, a collect fails");
        return failed;
    }

    /// <summary>The kingdom risk scenarios start from the fixture, take a backup, and always go back to it.</summary>
    static void ScenarioShape()
    {
        string repo = null, dir = Directory.GetCurrentDirectory();
        for (int i = 0; i < 4 && dir != null; i++) { if (Directory.Exists(Path.Combine(dir, "tests/scenarios")) && File.Exists(Path.Combine(dir, "src/Kingdomrisk.cs"))) { repo = dir; break; } dir = Path.GetDirectoryName(dir); }
        if (repo == null) { Check(false, "tests/scenarios was not found from " + Directory.GetCurrentDirectory() + " (run the tests from the repository)"); return; }
        foreach (string name in new[] { "kingdom-chain", "kingdom-roll", "kingdom-advisor-quit", "kingdom-projects", "kingdom-gameover", "kingdom-artisan", "kingdom-coronation", "kingdom-auto", "kingdom-weeks" })
        {
            string f = Path.Combine(repo, "tests/scenarios", name + ".txt");
            if (!File.Exists(f)) { Check(false, name + ": the scenario file exists"); continue; }
            string[] all = File.ReadAllLines(f);
            string[] lines = all.Where(l => l.Trim().Length > 0 && !l.StartsWith("#")).ToArray();
            Check(!all.Any(l => l.StartsWith("# fixture:")), name + ": needs no fixture save");
            Check(all.Any(l => l.StartsWith("# features:")) && all.Any(l => l.StartsWith("# Passing:")) && all.Any(l => l.StartsWith("#") && l.Contains("Never run in the game")), name + ": header has features, passing and the never-run note");
            Check(lines.Length > 0 && lines[0] == "H backup-save " + name.Replace("-", ""), name + ": the backup is the first step");
            Check(lines.Any(l => l == "always H backup-load " + name.Replace("-", "")) && lines.Any(l => l == "H kingdom-found") && lines.Any(l => l == "H kingdom-setup"), name + ": founds and sets up the kingdom itself, always loads the backup at the end");
            Check(lines.Any(l => l.StartsWith("expect-instep")), name + ": waits for the joined copy to be in step");
            Check(lines.Any(l => l.StartsWith("expect-same stats")), name + ": compares the stats of both copies");
        }
    }
}
