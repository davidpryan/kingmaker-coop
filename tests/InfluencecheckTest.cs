using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Issue #548 (switch "influencecheck"): the report-only companion influence key.</summary>
static class InfluencecheckTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[influencecheck] " + what); if (!ok) failed++; }
    static KeyValuePair<string, string> P(string a, string b) { return new KeyValuePair<string, string>(a, b); }

    public static int Run() {
        try { Format(); Compare(); Wiring(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "INFLUENCECHECK PASSED" : "INFLUENCECHECK: " + failed + " FAILED");
        return failed;
    }

    static void Format() {
        Check(Influencecheck.Text(null) == "" && Influencecheck.Text(new KeyValuePair<string, string>[0]) == "", "no figures: empty value");
        Check(Influencecheck.Text(new[] { P("Valerie", "3"), P("Amiri", "5") }) == "Amiri=5;Valerie=3", "sorted, so the order of the party does not matter");
        Check(Influencecheck.Entry("A;B=C|D", "1;2") == "A,B:C/D=1,2", "separators in a name or figure are replaced");
        Check(Influencecheck.Entry(null, "") == "?=?", "missing parts are marked");
        Check(Influencecheck.Text(Enumerable.Range(0, 100).Select(i => P("c" + i.ToString("d3"), "1"))).Split(';').Length == Influencecheck.MaxEntries, "capped");
        Check(Influencecheck.Text(new[] { P("A", "1"), P("A", "1") }) == "A=1", "the same entry twice is one");
    }

    static void Compare() {
        string host = "Amiri=5;Valerie=3", same = "Amiri=5;Valerie=3";
        Check(Influencecheck.Differences(host, same).Count == 0 && Influencecheck.Report(host, same) == null, "equal: no report");
        var d = Influencecheck.Differences(host, "Amiri=4;Valerie=3");
        Check(d.Count == 1 && d[0] == "Amiri: 5 / 4", "one companion differs: named with both figures");
        d = Influencecheck.Differences(host, "Amiri=5");
        Check(d.Count == 1 && d[0] == "Valerie: 3 / -", "a companion only the host has");
        string line = Influencecheck.Report(host, "Amiri=4;Valerie=3;Linzi=1");
        Check(line != null && line.Contains("#548") && line.Contains("Amiri: 5 / 4") && line.Contains("Linzi: - / 1"), "the report line names the issue and the companions");
        Check(Influencecheck.Report("", "Amiri=1") == null && Influencecheck.Report("Amiri=1", null) == null, "no figures on one side: nothing to compare");
        Check(Influencecheck.LooksLikeInfluence("Amiri_Influence") && Influencecheck.LooksLikeInfluence("RelationshipRank") && !Influencecheck.LooksLikeInfluence("Rank") && !Influencecheck.LooksLikeInfluence(null), "name filter");
    }

    static void Wiring() {
        var info = FeatureSwitches.Find(FeatureSwitches.InfluenceCheck);
        Check(info != null && info.Name == "influencecheck" && info.Side == "both" && info.OptIn, "the switch 'influencecheck' exists, both sides, opt-in");
        Check(Influencecheck.Key.StartsWith(Session_ReportOnlyPrefix()), "the key is an info. key: shown, never a difference");
    }
    static string Session_ReportOnlyPrefix() { return Session.ReportOnlyPrefix; }
}
