using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Risk #26 (switch "romancecheck"): the report-only romance counter key.</summary>
static class RomancecheckTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[romancecheck] " + what); if (!ok) failed++; }
    static KeyValuePair<string, string> P(string a, string b) { return new KeyValuePair<string, string>(a, b); }

    public static int Run() {
        try { Format(); Compare(); Repair(); Wiring(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "ROMANCECHECK PASSED" : "ROMANCECHECK: " + failed + " FAILED");
        return failed;
    }

    static void Format() {
        Check(Romancecheck.Text(null) == "" && Romancecheck.Text(new KeyValuePair<string, string>[0]) == "", "no counters: empty value");
        Check(Romancecheck.Text(new[] { P("TristianRomanceCounter", "59"), P("NyrissaRomanceCounter", "30") }) == "NyrissaRomanceCounter=30;TristianRomanceCounter=59", "sorted");
        Check(Romancecheck.Text(new[] { P("A;B=C", "-1") }) == "A,B:C=-1", "separators replaced, a negative value (romance ended) kept");
        Check(Romancecheck.Text(Enumerable.Range(0, 200).Select(i => P("r" + i.ToString("d3") + "Romance", "1"))).Split(';').Length == Romancecheck.MaxEntries, "capped");
        Check(Romancecheck.LooksLikeRomance("TristianRomanceCounter") && Romancecheck.LooksLikeRomance("romance_valerie") && !Romancecheck.LooksLikeRomance("Influence") && !Romancecheck.LooksLikeRomance(null), "name filter");
    }

    static void Compare() {
        string host = "NyrissaRomanceCounter=30;TristianRomanceCounter=59";
        Check(Romancecheck.Report(host, host) == null, "equal: no report");
        var d = Romancecheck.Differences(host, "NyrissaRomanceCounter=30;TristianRomanceCounter=60");
        Check(d.Count == 1 && d[0] == "TristianRomanceCounter: 59 / 60", "a one-point difference is named with both values");
        d = Romancecheck.Differences(host, "NyrissaRomanceCounter=30");
        Check(d.Count == 1 && d[0].EndsWith("59 / -"), "a counter only the host has");
        d = Romancecheck.Differences(host, "NyrissaRomanceCounter=-1;TristianRomanceCounter=59");
        Check(d.Count == 1 && d[0] == "NyrissaRomanceCounter: 30 / -1", "ended on one copy only (-1)");
        string line = Romancecheck.Report(host, "NyrissaRomanceCounter=31;TristianRomanceCounter=59");
        Check(line != null && line.Contains("30 / 31") && line.Contains("one point"), "the report line says what differs and why it matters");
        Check(Romancecheck.Report("", host) == null && Romancecheck.Report(host, null) == null, "no counters on one side: nothing to compare");
    }

    static void Repair() {
        var host = new Dictionary<string, string> { { "TristianRomanceCounter", "59" }, { "Other", "1" }, { "NyrissaRomanceCounter", "30" } };
        var mine = new Dictionary<string, string> { { "TristianRomanceCounter", "60" }, { "Other", "2" }, { "NyrissaRomanceCounter", "30" } };
        var fix = Romancecheck.CountersToRepair(host, mine);
        Check(fix.Count == 1 && fix[0] == "TristianRomanceCounter", "only the romance counter that differs is listed, not other flags");
        Check(Romancecheck.CountersToRepair(host, new Dictionary<string, string>()).Count == 2, "a counter missing locally is listed");
        Check(Romancecheck.CountersToRepair(null, mine).Count == 0, "no host flags: nothing");
    }

    static void Wiring() {
        var info = FeatureSwitches.Find(FeatureSwitches.RomanceCheck);
        Check(info != null && info.Name == "romancecheck" && info.Side == "both", "the switch 'romancecheck' exists, both sides");
        Check(Romancecheck.Key.StartsWith(Session.ReportOnlyPrefix), "the key is an info. key: shown, never a difference");
    }
}
