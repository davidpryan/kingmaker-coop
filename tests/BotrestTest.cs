using System;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>Part "botrest": the words of the "rest-state" answer and the shape of the camp/rest/time scenarios.</summary>
public static class BotrestTest
{
    static int _ok, _fail;
    static void Check(bool ok, string what) { if (ok) _ok++; else { _fail++; Console.WriteLine("FAIL [botrest] " + what); } }

    public static int Run()
    {
        Check(Botrest.IsMealBuff("CampMealBuff") && Botrest.IsMealBuff("WellFed") && Botrest.IsMealBuff("hunting_bonus") && Botrest.IsMealBuff("HeartyMeal") && Botrest.IsMealBuff("MastodonSteakBuff") && Botrest.IsMealBuff("HuntersRoastBuffCompanion") && Botrest.IsMealBuff("OnionSoupBuff") && !Botrest.IsMealBuff("Bless") && !Botrest.IsMealBuff(null) && !Botrest.IsMealBuff(""), "meal buff names");
        string a = Botrest.Meals(new[] { "Linzi", "Amiri" }, new[] { "CampMeal", "Bless" }, new[] { 23.6, 3.0 });
        Check(a == "Linzi:CampMeal:24", "only meal buffs, remaining hours rounded (" + a + ")");
        string b = Botrest.Meals(new[] { "B", "A" }, new[] { "Meal", "Meal" }, new[] { 1.0, -1.0 });
        string c = Botrest.Meals(new[] { "A", "B" }, new[] { "Meal", "Meal" }, new[] { -1.0, 1.0 });
        Check(b == c && b == "A:Meal:permanent,B:Meal:1", "party order does not change the token (" + b + ")");
        Check(Botrest.Meals(null, null, null) == "none" && Botrest.Meals(new[] { "A" }, new[] { "Bless" }, new[] { 1.0 }) == "none", "no meal buff: none");
        Check(Botrest.Meals(new[] { "Lin zi" }, new[] { "Meal,x" }, new double[0]) == "Linzi:Mealx:?", "names lose spaces and separators; a missing time is ?");
        string l = Botrest.Line(5, 12, 9, "Rain", "none", "A:0:0", 311.9);
        Check(l == "rations 5 day 12 hour 9 weather Rain meals none weary A:0:0 load 311", "the line (" + l + ")");
        Check(Botrest.Line(0, 0, 0, null, null, null, -1) == "rations 0 day 0 hour 0 weather ? meals none weary none load ?", "empty line");
        string sameH = Botrest.Line(3, 4, 5, "Clear", "none", "x", 10), sameC = Botrest.Line(3, 4, 5, "Clear", "none", "x", 10);
        Check(TestBot.WordsAfter(sameH, "rations", 1) == "3" && TestBot.WordsAfter(sameH, "load", 1) == "10" && sameH == sameC, "expect-same can read each word");
        Check(Botrest.Role("Cook") == "cook" && Botrest.Role("hunt") == "hunter" && Botrest.Role("watch") == "guard" && Botrest.Role("builder") == "builder" && Botrest.Role("x") == null, "roles");
        Scenarios();
        Console.WriteLine((_fail == 0 ? "ok   " : "FAIL ") + "[botrest] " + _ok + " ok, " + _fail + " failed");
        return _fail;
    }

    /// <summary>The scenarios of this part exist, name the switches they cover, and end the way the lint of BotTest wants.</summary>
    static void Scenarios()
    {
        string dir = Directory.GetCurrentDirectory(), repo = null;
        for (int i = 0; i < 4 && dir != null; i++) { if (Directory.Exists(Path.Combine(dir, "tests/scenarios")) && File.Exists(Path.Combine(dir, "src/Botrest.cs"))) { repo = dir; break; } dir = Path.GetDirectoryName(dir); }
        if (repo == null) { Check(false, "tests/scenarios was not found (run the tests from the repository)"); return; }
        foreach (string name in new[] { "camp-meal", "camp-watch", "camp-rations", "rest-fatigue", "time-weather-leg", "deadline-rest", "encumbrance" })
        {
            string f = Path.Combine(repo, "tests/scenarios", name + ".txt");
            if (!File.Exists(f)) { Check(false, name + ".txt is in tests/scenarios"); continue; }
            string[] lines = File.ReadAllLines(f);
            string[] steps = lines.Where(x => x.Trim().Length > 0 && !x.StartsWith("#")).ToArray();
            Check(lines.Any(x => x.StartsWith("# features:")) && lines.Any(x => x.StartsWith("# Needs:") || x.StartsWith("# needs:")), name + ": has '# features:' and '# Needs:'");
            Check(steps.Any(x => x.Contains("expect-same")) && steps.Any(x => x.Contains("rest-state")), name + ": compares rest-state on both copies");
            Check(steps.Any(x => x.StartsWith("always ")), name + ": puts back what it changed with an 'always' line");
        }
    }
}
