using System;
using System.IO;
using KingmakerCoop;

/// <summary>#367: save-or-die kills a joined copy leaves to the host (switch "killhost"), game-free. No ports.</summary>
static class KillhostTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[killhost] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rule(); Switch(); Wiring(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "KILLHOST PASSED" : "KILLHOST: " + failed + " FAILED");
        return failed;
    }

    static void Rule()
    {
        Check(Killhost.LeaveToHost(true, true, true, true), "joined copy, host decides, switch on, unit in the corrections: the kill is the host's");
        Check(!Killhost.LeaveToHost(false, true, true, true), "the host (or an offline game) always kills by its own save");
        Check(!Killhost.LeaveToHost(true, false, true, true), "a host that does not decide outcomes: the joined copy kills as before");
        Check(!Killhost.LeaveToHost(true, true, false, true), "switch off: killed here as before");
        Check(!Killhost.LeaveToHost(true, true, true, false), "a unit no correction named lately is killed here (the host's death could not reach it)");
        var seen = new Roundsave();
        seen.Note("u1", 10, false);
        Check(Killhost.LeaveToHost(true, true, true, seen.Seen("u1", 11)), "a correction without buffs is enough: the life state is carried");
        Check(!Killhost.LeaveToHost(true, true, true, seen.Seen("u1", 10 + Roundsave.CoveredSeconds + 1)), "after " + Roundsave.CoveredSeconds + " s without a correction the unit counts as not carried");
    }

    static void Switch()
    {
        var f = FeatureSwitches.Find(FeatureSwitches.KillHost);
        Check(f != null && !f.OptIn && f.Side == "client" && FeatureSwitches.On(FeatureSwitches.KillHost), "switch 'killhost' exists, on by default (fix of a clear bug), set on the joined copy");
        Check(HookOwners.Patches["KillhostPrefix"] == FeatureSwitches.KillHost && HookOwners.FileDefaults["GameBridge.Killhost.cs"] == FeatureSwitches.KillHost, "its patch and its lookup belong to it");
    }

    static void Wiring()
    {
        string repo = Repo();
        if (repo == null) { Check(false, "repository folder not found (run from the repository)"); return; }
        string main = File.ReadAllText(Path.Combine(repo, "src/Main.cs"));
        string bridge = File.ReadAllText(Path.Combine(repo, "src/Game/GameBridge.cs"));
        string roundsave = File.ReadAllText(Path.Combine(repo, "src/Game/GameBridge.Roundsave.cs"));
        Check(main.Contains("Safely(\"InstallKillhostHooks\", () => InstallKillhostHooks(harmony));"), "the hook is installed inside Safely(...)");
        Check(main.Contains("typeof(Kingmaker.UnitLogic.Mechanics.Actions.ContextActionKillTarget), \"RunAction\", new Type[0], \"KillhostPrefix\")"), "the prefix is on ContextActionKillTarget.RunAction()");
        Check(roundsave.Contains("!FeatureSwitches.On(FeatureSwitches.RoundsaveHost) && !FeatureSwitches.On(FeatureSwitches.KillHost)"), "the corrections note which units they carry while either switch is on");
        Check(bridge.Contains("RoundsaveNote(unit.UniqueId, SyncBuffs && s.HasBuffs);"), "ApplySnapshot notes them");
        Check(bridge.Contains("KillhostBotAction(w, session)"), "the bot action killhost-state is reachable");
        Check(File.ReadAllText(Path.Combine(repo, "tests/scenarios/savedie.txt")).Contains("# features: killhost"), "a scenario names the switch");
    }

    static string Repo()
    {
        string d = Directory.GetCurrentDirectory();
        for (int i = 0; i < 6 && d != null; i++, d = Path.GetDirectoryName(d)) if (File.Exists(Path.Combine(d, "src/Main.cs"))) return d;
        return null;
    }
}
