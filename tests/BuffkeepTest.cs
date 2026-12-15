using System;
using System.IO;
using KingmakerCoop;

/// <summary>The bot's "ability-buffs ... [keep]" words and the time-left text (src/Buffkeep.cs), and the roundsave scenario's
/// use of "keep" (PC rerun 2026-12-15: the cast Hold Person ended after one round on the host, before a round passed on the
/// joined copy). No network.</summary>
static class BuffkeepTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[buffkeep] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rules(); Scenario(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "BUFFKEEP PASSED" : "BUFFKEEP: " + failed + " FAILED");
        return failed;
    }

    static string[] W(string s) { return s.Split(' '); }

    static void Rules()
    {
        var a = Buffkeep.Parse(W("ability-buffs spawned HoldPerson"));
        Check(a != null && a.Who == "spawned" && a.Ability == "HoldPerson" && a.Want == -1 && !a.Keep, "member and ability only: nothing expected, nothing kept");
        a = Buffkeep.Parse(W("ability-buffs 1 HoldPerson expect on"));
        Check(a != null && a.Want == 1 && !a.Keep, "expect on: at least one");
        a = Buffkeep.Parse(W("ability-buffs 1 HoldPerson expect off"));
        Check(a != null && a.Want == 0, "expect off: none");
        a = Buffkeep.Parse(W("ability-buffs spawned HoldPerson expect on keep"));
        Check(a != null && a.Want == 1 && a.Keep, "expect on keep: kept the moment it is seen");
        a = Buffkeep.Parse(W("ability-buffs spawned HoldPerson keep"));
        Check(a != null && a.Want == -1 && a.Keep, "keep alone");
        Check(Buffkeep.Parse(W("ability-buffs spawned HoldPerson expect off keep")) == null, "keep with expect off is refused (a scenario mistake)");
        Check(Buffkeep.Parse(W("ability-buffs spawned HoldPerson keep expect on")) == null && Buffkeep.Parse(W("ability-buffs spawned HoldPerson expect")) == null
            && Buffkeep.Parse(W("ability-buffs spawned HoldPerson expect maybe")) == null && Buffkeep.Parse(W("ability-buffs spawned")) == null
            && Buffkeep.Parse(W("ability-buffs spawned HoldPerson keep keep")) == null && Buffkeep.Parse(null) == null, "wrong words: null (the usage)");
        Check(Buffkeep.KeepRefused(true).StartsWith("fail: ") && Buffkeep.KeepRefused(false) == null, "keep: the host's only");
        Check(Buffkeep.Left(false, 5.04, false) == "5.0 s left" && Buffkeep.Left(true, 0, false) == "permanent" && Buffkeep.Left(false, 3, true) == "kept (permanent)"
            && Buffkeep.Left(false, -2, false) == "0.0 s left" && Buffkeep.Left(false, double.NaN, false) == "0.0 s left", "time left: seconds with one decimal, permanent, kept");
    }

    /// <summary>roundsave waits for rounds of the host's cast condition: the host's check keeps it (else it lasts one round at CL 1).</summary>
    static void Scenario()
    {
        string path = Path.Combine("tests", "scenarios", "roundsave.txt");
        if (!File.Exists(path)) { Check(false, "tests/scenarios/roundsave.txt is missing"); return; }
        bool kept = false;
        foreach (string raw in File.ReadAllLines(path))
        {
            string line = raw.Trim();
            if (line.StartsWith("#")) continue;
            if (line.Contains("H ability-buffs spawned HoldPerson expect on keep")) kept = true;
        }
        Check(kept, "roundsave keeps the host's Hold Person on its check (H ability-buffs spawned HoldPerson expect on keep)");
    }
}
