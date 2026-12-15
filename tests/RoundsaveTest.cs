using System;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>#365: per-round saves a joined copy leaves to the host (switch "roundsavehost"), game-free. No ports.</summary>
static class RoundsaveTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[roundsave] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rule(); Cover(); Switch(); Here(); Wiring(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "ROUNDSAVE PASSED" : "ROUNDSAVE: " + failed + " FAILED");
        return failed;
    }

    static bool L(bool client, bool host, bool on, Roundsave.Kind k, bool each, bool buffs, bool seen) { return Roundsave.LeaveToHost(client, host, on, k, each, buffs, seen); }

    static void Rule()
    {
        var S = Roundsave.Kind.StatusCondition; var D = Roundsave.Kind.SaveOrDie;
        Check(L(true, true, true, S, true, true, true), "joined copy, host decides, switch on, covered: a status condition's round save is the host's");
        Check(!L(false, true, true, S, true, true, true) && !L(false, true, true, D, false, true, true), "the host (or an offline game) always rolls its own");
        Check(!L(true, false, true, S, true, true, true) && !L(true, false, true, D, false, true, true), "a host that does not decide outcomes: the joined copy rolls");
        Check(!L(true, true, false, S, true, true, true) && !L(true, true, false, D, false, true, true), "switch off: the joined copy rolls as before");
        Check(!L(true, true, true, S, false, true, true), "a condition without SaveEachRound rolls nothing; it is not counted as skipped");
        Check(!L(true, true, true, S, true, false, true), "a unit whose buffs the corrections do not carry keeps its own save (else the condition would never end here)");
        Check(L(true, true, true, D, false, false, true), "save-or-die: the host's death comes with every correction, buffs or not");
        Check(!L(true, true, true, D, false, true, false), "save-or-die for a unit no correction named lately: rolled here");
        var P = Roundsave.Kind.PoisonStat;
        Check(L(true, true, true, P, true, true, true) && !L(true, true, true, P, true, false, true) && !L(false, true, true, P, true, true, true) && !L(true, true, false, P, true, true, true),
            "poison or disease: left to the host only on a joined copy whose buffs are carried, switch on");
        Check(Roundsave.WhyKept(true, true, true, S, true, true, true) == "", "WhyKept: empty when the save is left to the host");
        Check(Roundsave.WhyKept(true, true, true, S, true, false, true).Contains("did not carry this unit's buffs"), "WhyKept names an uncovered unit");
        Check(Roundsave.WhyKept(true, true, false, S, true, true, true).Contains("off") && Roundsave.WhyKept(false, true, true, S, true, true, true).Contains("not a joined"), "WhyKept names the switch and the host");
        Check(Roundsave.WhyKept(true, true, true, D, false, true, false).Contains("did not name"), "WhyKept names a save-or-die unit no correction named");
    }

    static void Cover()
    {
        var r = new Roundsave();
        Check(!r.Seen("u1", 0) && !r.BuffsCovered("u1", 0), "nothing noted: nothing covered");
        r.Note("u1", 10, true);
        Check(r.Seen("u1", 10.5) && r.BuffsCovered("u1", 10.5), "noted with buffs: covered");
        Check(r.Seen("u1", 10 + Roundsave.CoveredSeconds) && !r.Seen("u1", 10 + Roundsave.CoveredSeconds + 0.01), "covered for " + Roundsave.CoveredSeconds + " s, then not");
        Check(!r.Seen("u1", 9), "a clock that went back does not count as fresh");
        r.Note("u1", 11, false);
        Check(r.Seen("u1", 11) && !r.BuffsCovered("u1", 11), "a later correction without its buffs: life state carried, buffs no longer");
        r.Note("", 11, true); r.Note(null, 11, true);
        Check(r.Count == 1, "empty ids are ignored");
        for (int i = 0; i < Roundsave.MaxUnits + 50; i++) r.Note("x" + i, 100 + i * 0.001, true);
        Check(r.Count <= Roundsave.MaxUnits, "the table stays at most " + Roundsave.MaxUnits + " units (" + r.Count + ")");
        Check(r.Seen("x" + (Roundsave.MaxUnits + 49), 100.6), "the newest unit is kept when the table is trimmed");
        r.SkippedStatus = 3; r.Reset();
        Check(r.Count == 0 && r.SkippedStatus == 0 && !r.Seen("x1", 100), "reset clears everything");
    }

    static void Switch()
    {
        var f = FeatureSwitches.Find(FeatureSwitches.RoundsaveHost);
        Check(f != null && f.OptIn && f.Side == "client" && FeatureSwitches.On(FeatureSwitches.RoundsaveHost), "switch 'roundsavehost' exists, opt-in (on by default), set on the joined copy");
        Check(FeatureSwitches.OptIn.Any(x => x.Name == FeatureSwitches.RoundsaveHost) && !FeatureSwitches.All.Any(x => x.Name == FeatureSwitches.RoundsaveHost), "it stands with the other opt-in switches");
        Check(HookOwners.Patches["RoundsaveStatusPrefix"] == FeatureSwitches.RoundsaveHost && HookOwners.Patches["RoundsaveDiePrefix"] == FeatureSwitches.RoundsaveHost, "its two patches belong to it");
    }

    /// <summary>PC rerun 2026-12-15 (q94663c491001): "asked 0 time(s)" could not say why; the line now names the first cause.</summary>
    static void Here()
    {
        string b = Roundsave.BuffLine("HoldPersonBuff", "Kobold Sentinel", 0, 4.25, true, false);
        Check(b == "HoldPersonBuff on Kobold Sentinel (round 0, next round in 4.3 s)" || b == "HoldPersonBuff on Kobold Sentinel (round 0, next round in 4.2 s)", "a buff line names the buff, the unit, its round and the next tick: " + b);
        Check(Roundsave.BuffLine("B", "U", 3, double.NaN, true, false) == "B on U (round 3)", "no next tick known (the getter could not be read): left out");
        Check(Roundsave.BuffLine("B", "U", 2, 1, false, true).Contains("not active, suppressed"), "an inactive or suppressed buff (it skips its round components) says so");
        string none = Roundsave.HereLine(false, "Default", true, new string[0], false, 0);
        Check(none.Contains("buffs that save each round here: none") && none.Contains("never reached this copy"), "no such buff here: the condition never arrived (buff sync), named first");
        var one = new[] { b };
        Check(Roundsave.HereLine(true, "Pause", true, one, false, 0).Contains("game is paused here"), "a buff here and the game paused: no round passes");
        Check(Roundsave.HereLine(false, "Default", true, one, false, 0).Contains("no round has passed here yet"), "running, round 0: no round yet");
        Check(Roundsave.HereLine(false, "Default", true, one, true, 0).Contains("hook was never asked"), "rounds counted but asked 0: the hook");
        Check(Roundsave.HereLine(false, "Default", true, one, true, 3).Contains("save stayed here"), "asked and kept: see kept here");
        var many = new[] { "a", "b", "c", "d", "e" };
        string m = Roundsave.HereLine(false, "Default", false, many, true, 1);
        Check(m.Contains("5 (a; b; c; d; ...)") && m.Contains("out of combat"), "at most four buffs are listed, with the count");
    }

    static void Wiring()
    {
        string repo = Repo();
        if (repo == null) { Check(false, "repository folder not found (run from the repository)"); return; }
        string main = File.ReadAllText(Path.Combine(repo, "src/Main.cs"));
        string bridge = File.ReadAllText(Path.Combine(repo, "src/Game/GameBridge.cs"));
        Check(main.Contains("Safely(\"InstallRoundsaveHooks\", () => InstallRoundsaveHooks(harmony));"), "the hooks are installed inside Safely(...)");
        Check(main.Contains("\"OnNewRound\", new Type[0], \"RoundsaveStatusPrefix\")") && main.Contains("\"OnNewRound\", new Type[0], \"RoundsaveDiePrefix\")"), "both prefixes are on OnNewRound()");
        Check(bridge.Contains("RoundsaveNote(unit.UniqueId, SyncBuffs && s.HasBuffs);"), "ApplySnapshot notes what each correction carries (buffs only when it matched them)");
        Check(bridge.Contains("RoundsaveBotAction(w, session)"), "the bot action roundsave-state is reachable");
    }

    static string Repo()
    {
        string d = Directory.GetCurrentDirectory();
        for (int i = 0; i < 6 && d != null; i++, d = Path.GetDirectoryName(d)) if (File.Exists(Path.Combine(d, "src/Main.cs"))) return d;
        return null;
    }
}
