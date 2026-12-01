using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Thread "abil" (issue #219): the line for ability damage and drain, and the host's "changed since the last send" table. No ports.</summary>
static class AbilTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[abil] " + what); if (!ok) failed++; }

    public static int Run() {
        failed = 0;
        try { Lines(); Table(); Switch(); Gone(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "ABIL PASSED" : "ABIL: " + failed + " FAILED");
        return failed;
    }

    static string Round(string line) {
        var a = new int[6]; var b = new int[6];
        return Abil.Parse(line, a, b) ? Abil.Line(a, b) : "refused";
    }

    static void Lines() {
        Check(Abil.Line(new int[6], new int[6]) == "", "nothing damaged or drained: the empty line");
        Check(Abil.Line(new[] { 2, 0, 1, 0, 0, 0 }, new[] { 0, 0, 3, 0, 0, 4 }) == "Str:2/0,Con:1/3,Cha:0/4", "damage/drain per ability that has any (" + Abil.Line(new[] { 2, 0, 1, 0, 0, 0 }, new[] { 0, 0, 3, 0, 0, 4 }) + ")");
        Check(Abil.Line(new[] { -1, 0, 0, 0, 0, 0 }, new int[6]) == "" && Abil.Line(null, new int[6]) == "" && Abil.Line(new int[3], new int[6]) == "", "negative values and short arrays give the empty line");
        var a = new int[6]; var b = new int[6];
        Check(Abil.Parse("Str:2/0,Con:1/3", a, b) && a[0] == 2 && a[2] == 1 && b[2] == 3 && a.Sum() == 3 && b.Sum() == 3, "read back into six and six");
        Check(Abil.Parse("", a, b) && a.Sum() == 0 && b.Sum() == 0, "the empty line clears all six");
        a[1] = 7;
        Check(Abil.Parse(Abil.None, a, b) && a[1] == 0, "the state check's 'none' reads as the empty line");
        a[1] = 7;
        foreach (string bad in new[] { "Str", "Str:2", "Str:2/", "Str:/1", "Xyz:1/0", "Str:1/0,Str:2/0", "Str:-1/0", "Str:1/0;Con:1/0", "Str:1000/0", "Str:1/0,", "Str: 1/0" })
            Check(!Abil.Parse(bad, a, b) && a[1] == 7, "'" + bad + "' is refused and changes nothing");
        Check(Round("Dex:4/0,Wis:0/2") == "Dex:4/0,Wis:0/2" && Round("Wis:0/2,Dex:4/0") == "Dex:4/0,Wis:0/2" && Round("Int:0/0") == "", "lines survive a round trip, in the game's order, zeros dropped");
        Check(Abil.Index("Str") == 0 && Abil.Index("strength") == 0 && Abil.Index("Constitution") == 2 && Abil.Index("cha") == 5 && Abil.Index("6") == 5 && Abil.Index("1") == 0, "abilities by short name, full name or number");
        Check(Abil.Index("") == -1 && Abil.Index("St") == -1 && Abil.Index("Strong") == -1 && Abil.Index("0") == -1 && Abil.Index("7") == -1 && Abil.Index("Luck") == -1, "anything else names no ability");
        Check(Abil.Words("Str:2/0,Con:1/3,Cha:0/4") == "Str 2, Con 1 and 3 drained, Cha 4 drained" && Abil.Words("") == "none" && Abil.Words("junk") == "unreadable", "words for the log (" + Abil.Words("Str:2/0,Con:1/3,Cha:0/4") + ")");
        Check(Abil.KeyValue("") == "none" && Abil.KeyValue(null) == "none" && Abil.KeyValue("Str:1/0") == "Str:1/0", "the state check's value");
    }

    static void Table() {
        var t = new AbilTable();
        Check(!t.Due("wolf", "", false, 0) && t.Count == 0, "an unharmed enemy is never sent");
        Check(t.Due("val", "", true, 0), "an unharmed party member is sent once");
        Check(!t.Due("val", "", true, 1) && !t.Due("val", "", true, Abil.ResendSeconds - 1), "not again while unchanged");
        Check(t.Due("val", "", true, Abil.ResendSeconds), "again after " + Abil.ResendSeconds + " s (a player who joined since hears it)");
        Check(t.Due("val", "Str:2/0", true, Abil.ResendSeconds + 1) && !t.Due("val", "Str:2/0", true, Abil.ResendSeconds + 2), "a change is sent at once, and once");
        Check(t.Due("wolf", "Con:0/1", false, 20) && !t.Due("wolf", "Con:0/1", false, 500), "an enemy's line is sent when it changes, never repeated");
        Check(t.Due("wolf", "", false, 501) && !t.Due("wolf", "", false, 502), "cleared again: sent once");
        Check(!t.Due("", "Str:1/0", true, 0) && !t.Due(null, "Str:1/0", true, 0), "no id, nothing sent");
        t.Trim(new HashSet<string> { "val" });
        Check(t.Count == 1 && !t.Due("wolf", "", false, 600) && t.Due("wolf", "Con:0/1", false, 601), "a unit that left the area is dropped from the table");
        t.Forget();
        Check(t.Count == 0 && t.Due("val", "Str:2/0", true, 700), "after Forget everything is sent afresh");
    }

    static void Switch() {
        var f = FeatureSwitches.Find(FeatureSwitches.StatDamage);
        Check(f != null && f.Side == "client" && !f.OptIn && FeatureSwitches.On(FeatureSwitches.StatDamage), "the switch 'statdamage' exists, is the joined player's and is on by default");
        Check(!Session.IsReportOnly("party.Valerie.abil"), "party.<who>.abil is a real state-check key while the switch is on");
        FeatureSwitches.Set(FeatureSwitches.StatDamage, false);
        try { Check(Session.IsReportOnly("party.Valerie.abil") && !Session.IsReportOnly("party.Valerie.damage"), "switched off: the key is report-only (and only that key)"); }
        finally { FeatureSwitches.Set(FeatureSwitches.StatDamage, true); }
    }

    /// <summary>#325: a wanted line whose unit is not on this copy goes after Abil.GoneSeconds instead of being looked up for ever.</summary>
    static void Gone() {
        var missing = new Dictionary<string, double>();
        Check(!Abil.GoneTooLong(missing, "wolf", false, 100) && missing.Count == 1, "first miss: noted, kept");
        Check(!Abil.GoneTooLong(missing, "wolf", false, 100 + Abil.GoneSeconds - 1), "still missing under " + Abil.GoneSeconds + " s: kept");
        Check(Abil.GoneTooLong(missing, "wolf", false, 100 + Abil.GoneSeconds), "missing for " + Abil.GoneSeconds + " s: dropped");
        Check(!Abil.GoneTooLong(missing, "wolf", true, 200) && missing.Count == 0, "found again: no longer counted as missing");
        Check(!Abil.GoneTooLong(missing, "wolf", false, 300) && !Abil.GoneTooLong(missing, "wolf", false, 300 + Abil.GoneSeconds - 1), "a unit that came back and left again starts afresh");
        Check(!Abil.GoneTooLong(null, "x", false, 0) && !Abil.GoneTooLong(missing, null, false, 0), "no table or no id: never dropped, no throw");
    }
}
