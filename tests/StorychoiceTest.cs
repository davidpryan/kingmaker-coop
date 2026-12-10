using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>Thread "storychoice": the rule of the bot's choice-print report (src/Storychoice.cs) and the shape of its scenario files. No network.</summary>
static class StorychoiceTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[storychoice] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Filtering(); Tokens(); Lines(); Diffs(); Files(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "STORYCHOICE PASSED" : "STORYCHOICE: " + failed + " FAILED");
        return failed;
    }

    static KeyValuePair<string, string> P(string k, string v) { return new KeyValuePair<string, string>(k, v); }

    static void Filtering()
    {
        string[] parts = Storychoice.Parts(new[] { "choice-print", "Curse", "|", "hour", "of", "rage" }, 1);
        Check(parts.Length == 2 && parts[0] == "Curse" && parts[1] == "hour of rage", "parts are split at '|' and keep inner spaces");
        Check(Storychoice.Parts(new[] { "choice-print" }, 1).Length == 0 && Storychoice.Parts(null, 1).Length == 0, "no words: no filter");
        Check(Storychoice.Matches("AncientCurse_Part2", parts) && Storychoice.Matches("HOUR OF RAGE done", parts) && !Storychoice.Matches("Troll", parts), "a name matches by containment, case ignored");
        Check(Storychoice.Matches("anything", new string[0]) && !Storychoice.Matches(null, parts), "no filter keeps every name; a null name matches only without a filter");
        var all = new[] { P("b flag", "1"), P("a:flag", "2"), P("b flag", "1"), P("skip", "9") };
        var kept = Storychoice.Select(all, new[] { "flag" });
        Check(kept.Count == 2 && kept[0] == "a_flag=2" && kept[1] == "b_flag=1", "entries are filtered, sorted ordinally, deduplicated, with no space or ':' left in a name");
        Check(Storychoice.Select(null, null).Count == 0, "no list: no entry");
    }

    static void Tokens()
    {
        var a = new List<string> { "x=1", "y=2" }; var b = new List<string> { "x=1", "y=3" }; var c = new List<string> { "x=1", "y=2" };
        Check(Storychoice.Hash(a) == Storychoice.Hash(c) && Storychoice.Hash(a) != Storychoice.Hash(b), "same entries, same hash; one value changed, another hash");
        Check(Storychoice.Hash(new List<string> { "ab=1" }) != Storychoice.Hash(new List<string> { "a=1", "b=1" }), "entry boundaries count");
        Check(Storychoice.Hash(new List<string> { "x=1" }).Length == 8, "eight hex digits");
        Check(Storychoice.Token(new List<string>()) == "0:-" && Storychoice.Token(null) == "0:-", "an empty section is 0:-");
        Check(Storychoice.Token(a).StartsWith("2:") && !Storychoice.Token(a).Contains(" "), "a token is count:hash, one word");
    }

    static void Lines()
    {
        var d = new Dictionary<string, List<string>> { { "flags", new List<string> { "f=1" } }, { "quests", new List<string>() } };
        string line = Storychoice.Line(d);
        Check(line.StartsWith("choice flags 1:") && line.Contains(" quests 0:- ") && line.EndsWith("align n/a"), "sections in order; one not read is n/a: " + line);
        Check(Storychoice.WordsAfterOk(line, "flags") && Storychoice.WordsAfterOk(line, "align"), "each section is one word the bot's expect-same can read");
        Check(Storychoice.Line(null).Split(' ').Length == 1 + 2 * Storychoice.Sections.Length, "no sections: every one n/a");
    }

    static void Diffs()
    {
        var a = new List<string> { "a=1", "b=2" }; var b = new List<string> { "b=2", "c=3" };
        Check(Storychoice.Diff(a, a) == "same" && Storychoice.Diff(null, null) == "same", "equal lists: same");
        Check(Storychoice.Diff(a, b) == "only-here a=1 only-there c=3", "the entries in one list only");
        Check(Storychoice.Diff(a, null) == "only-here a=1;b=2 only-there -", "a missing list is empty");
        var many = Enumerable.Range(0, Storychoice.LogEntries + 5).Select(i => "e" + i.ToString("000") + "=1").ToList();
        string text = Storychoice.LogText("flags", many);
        Check(text.StartsWith("flags " + many.Count + ": e000=1;") && text.EndsWith("(5 more)"), "the log text is capped and says how many were left out");
        Check(Storychoice.LogText("quests", new List<string>()) == "quests 0: -", "an empty section in the log");
    }

    static void Files()
    {
        string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory ?? ".", "tests", "scenarios");
        if (!Directory.Exists(dir)) dir = "tests/scenarios";
        if (!Directory.Exists(dir)) { Check(false, "scenario directory not found from here: files not checked (run the suite from the repository)"); return; }
        foreach (string f in Directory.GetFiles(dir, "choice-*.txt"))
        {
            string[] lines = File.ReadAllLines(f);
            string name = Path.GetFileName(f);
            Check(lines.Any(l => l.StartsWith("# Scenario: " + Path.GetFileNameWithoutExtension(f))), name + ": its first comment names it");
            Check(lines.Any(l => l.StartsWith("# Passing:")) && lines.Any(l => l.StartsWith("# Needs:")), name + ": says what it needs and what passing means");
            Check(lines.Any(l => l.StartsWith("H backup-save")) && lines.Any(l => l.StartsWith("always H backup-load")), name + ": takes a backup and loads it again at the end");
            Check(lines.Where(l => l.StartsWith("H choice-print")).Count() == lines.Where(l => System.Text.RegularExpressions.Regex.IsMatch(l, @"^C([1-3]|\*)? choice-print")).Count(), name + ": every host report has a client report");   // C, C1-C3 or C* (a table of 4, 2026-12-10)
            Check(lines.Where(l => l.StartsWith("expect-same")).All(l => l.Split(' ').Length >= 2), name + ": expect-same names a word");
        }
    }
}
