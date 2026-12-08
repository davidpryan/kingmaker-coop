using System;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>#366: buffs a saving throw decides, left to the host on a joined copy (switch "savebuffhost"), game-free. No ports.</summary>
static class SavebuffTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[savebuff] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rule(); RandomRule(); DemoralizeRule(); Depth(); Switch(); Wiring(); }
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

    static void RandomRule()
    {
        // #370/#387: random picks in spells (ContextActionRandomize, random targets).
        Check(Savebuff.LeaveToHost(true, true, true, 0, 1, false, true), "inside a random pick, outside any save branch: the host's");
        Check(Savebuff.LeaveToHost(true, true, true, 0, 1, true, true), "inside a random pick the caster's own buff is the host's too (the pick decided it)");
        Check(!Savebuff.LeaveToHost(true, true, true, 0, 1, false, false), "a target whose buffs are not carried keeps this copy's result, also in a random pick");
        Check(!Savebuff.LeaveToHost(false, true, true, 0, 1, false, true), "the host applies its own pick");
        Check(!Savebuff.LeaveToHost(true, true, false, 0, 1, false, true), "switch off: applied here as before");
        Check(!Savebuff.LeaveToHost(true, false, true, 0, 1, false, true), "a host that does not decide outcomes: applied here");
        Check(!Savebuff.LeaveToHost(true, true, true, 0, 0, false, true), "neither a save branch nor a random pick: applied here");
        Check(Savebuff.LeaveToHost(true, true, true, 1, 0, false, true) && !Savebuff.LeaveToHost(true, true, true, 1, 0, true, true), "without a random pick the save rule stands as it was (caster left alone)");
        Check(Savebuff.LeaveToHost(true, true, true, 1, 1, true, true), "a save branch inside a random pick: the caster's buff is the host's");
    }

    static void DemoralizeRule()
    {
        // Game data scan row 8: Demoralize adds Shaken by its own skill check, outside any buff action.
        Check(Savebuff.DemoralizeLeftToHost(true, true, true, true), "joined copy, host decides, switch on, buffs carried: Demoralize is the host's");
        Check(!Savebuff.DemoralizeLeftToHost(false, true, true, true), "the host rolls its own Demoralize");
        Check(!Savebuff.DemoralizeLeftToHost(true, false, true, true), "a host that does not decide outcomes: rolled here");
        Check(!Savebuff.DemoralizeLeftToHost(true, true, false, true), "switch off: rolled here as before");
        Check(!Savebuff.DemoralizeLeftToHost(true, true, true, false), "a target whose buffs are not carried keeps this copy's roll");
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
        s.EnterRandom(); s.EnterRandom(); s.LeaveRandom();
        Check(s.RandomDepth == 1 && s.Depth == 0, "random picks count their own depth");
        s.LeaveRandom(); s.LeaveRandom();
        Check(s.RandomDepth == 0, "random depth never below 0");
        s.EnterRandom(); s.Tick();
        Check(s.RandomDepth == 0 && s.DepthResets == 2, "a random pick that threw is reset at the next tick and counted");
        s.SkippedApply = 2; s.SkippedInRandom = 1; s.EnterRandom(); s.Reset();
        Check(s.SkippedApply == 0 && s.DepthResets == 0 && s.SkippedInRandom == 0 && s.RandomDepth == 0, "reset clears the counters");
    }

    static void Switch()
    {
        var f = FeatureSwitches.Find(FeatureSwitches.SaveBuffHost);
        Check(f != null && f.OptIn && f.Side == "client", "switch 'savebuffhost' exists, opt-in, set on the joined copy");
        Check(FeatureSwitches.OptIn.Any(x => x.Name == FeatureSwitches.SaveBuffHost) && !FeatureSwitches.All.Any(x => x.Name == FeatureSwitches.SaveBuffHost), "it stands with the other opt-in switches");
        Check(new[] { "SavebuffBranchPrefix", "SavebuffBranchPostfix", "SavebuffApplyPrefix", "SavebuffRemovePrefix", "SavebuffRandomPrefix", "SavebuffRandomPostfix" }.All(p => HookOwners.Patches[p] == FeatureSwitches.SaveBuffHost)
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
        Check(new[] { "ContextActionRandomize", "ContextActionOnRandomTargetsAround", "ContextActionOnRandomAreaTarget" }.All(n => main.Contains(".Actions." + n + "\""))
            && main.Contains("\"RunAction\", new Type[0], \"SavebuffRandomPrefix\", false, \"SavebuffRandomPostfix\")"), "the random-pick counter is on the three random actions' RunAction() (#370/#387)");
        string part = File.ReadAllText(Path.Combine(repo, "src/Game/GameBridge.Savebuff.cs"));
        Check(part.Contains("SavebuffRule.RandomDepth, toCaster, covered)"), "the buff prefixes ask the rule with the random depth");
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
