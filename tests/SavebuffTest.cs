using System;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>#366: buffs a saving throw decides, left to the host on a joined copy (switch "savebuffhost"), game-free. No ports.</summary>
static class SavebuffTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[savebuff] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rule(); Depth(); Switch(); Wiring(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "SAVEBUFF PASSED" : "SAVEBUFF: " + failed + " FAILED");
        return failed;
    }

    static void Rule()
    {
        Check(Savebuff.LeaveToHost(true, true, true, 1, false, true), "joined copy, host decides, switch on, inside a save branch, buffs carried: the host's");
        Check(!Savebuff.LeaveToHost(false, true, true, 1, false, true), "the host always applies its own");
        Check(!Savebuff.LeaveToHost(true, false, true, 1, false, true), "a host that does not decide outcomes: applied here");
        Check(!Savebuff.LeaveToHost(true, true, false, 1, false, true), "switch off: applied here as before");
        Check(!Savebuff.LeaveToHost(true, true, true, 0, false, true), "outside a save branch (a buff spell, a toggle) nothing changes");
        Check(!Savebuff.LeaveToHost(true, true, true, 1, true, true), "a buff to the caster itself is left alone");
        Check(!Savebuff.LeaveToHost(true, true, true, 1, false, false), "a target whose buffs the corrections do not carry keeps this copy's result (else it would never get it)");
        Check(Savebuff.LeaveToHost(true, true, true, 2, false, true), "nested branches count too");
    }

    static void Depth()
    {
        var s = new Savebuff();
        s.Enter(); s.Enter(); s.Leave();
        Check(s.Depth == 1, "enter/leave count the depth");
        s.Leave(); s.Leave();
        Check(s.Depth == 0, "never below 0");
        s.Enter(); s.Tick();
        Check(s.Depth == 0 && s.DepthResets == 1, "a branch that threw (no leave) is reset at the next tick and counted");
        s.Tick();
        Check(s.DepthResets == 1, "a clean tick counts nothing");
        s.SkippedApply = 2; s.Reset();
        Check(s.SkippedApply == 0 && s.DepthResets == 0, "reset clears the counters");
    }

    static void Switch()
    {
        var f = FeatureSwitches.Find(FeatureSwitches.SaveBuffHost);
        Check(f != null && f.OptIn && f.Side == "client" && !FeatureSwitches.On(FeatureSwitches.SaveBuffHost), "switch 'savebuffhost' exists, opt-in (off), set on the joined copy");
        Check(FeatureSwitches.OptIn.Any(x => x.Name == FeatureSwitches.SaveBuffHost) && !FeatureSwitches.All.Any(x => x.Name == FeatureSwitches.SaveBuffHost), "it stands with the other opt-in switches");
        Check(new[] { "SavebuffBranchPrefix", "SavebuffBranchPostfix", "SavebuffApplyPrefix", "SavebuffRemovePrefix" }.All(p => HookOwners.Patches[p] == FeatureSwitches.SaveBuffHost)
            && HookOwners.FileDefaults["GameBridge.Savebuff.cs"] == FeatureSwitches.SaveBuffHost, "its patches and its lookup belong to it");
    }

    static void Wiring()
    {
        string repo = Repo();
        if (repo == null) { Check(false, "repository folder not found (run from the repository)"); return; }
        string main = File.ReadAllText(Path.Combine(repo, "src/Main.cs"));
        string bridge = File.ReadAllText(Path.Combine(repo, "src/Game/GameBridge.cs"));
        string roundsave = File.ReadAllText(Path.Combine(repo, "src/Game/GameBridge.Roundsave.cs"));
        Check(main.Contains("Safely(\"InstallSavebuffHooks\", () => InstallSavebuffHooks(harmony));"), "the hooks are installed inside Safely(...)");
        Check(main.Contains("\"RunAction\", new Type[0], \"SavebuffBranchPrefix\", false, \"SavebuffBranchPostfix\")"), "the branch counter is on ConditionalSaved.RunAction()");
        Check(roundsave.Contains("!FeatureSwitches.On(FeatureSwitches.SaveBuffHost)"), "the corrections note whose buffs they carry while the switch is on");
        Check(bridge.Contains("SavebuffTick();") && bridge.Contains("SavebuffBotAction(w, session)"), "the tick reset and the bot action savebuff-state are reachable");
        Check(File.ReadAllText(Path.Combine(repo, "tests/scenarios/savebuff.txt")).Contains("# features: savebuffhost"), "a scenario names the switch");
    }

    static string Repo()
    {
        string d = Directory.GetCurrentDirectory();
        for (int i = 0; i < 6 && d != null; i++, d = Path.GetDirectoryName(d)) if (File.Exists(Path.Combine(d, "src/Main.cs"))) return d;
        return null;
    }
}
