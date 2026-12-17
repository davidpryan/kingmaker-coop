using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Thread "charlistguard" (switch "charlistguard"): the game's party-list rebuild skips only what would throw.</summary>
static class CharlistguardTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[charlistguard] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rebuild(); Units(); GameModel(); Guard(); Report(); Switch(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "CHARLISTGUARD PASSED" : "CHARLISTGUARD: " + failed + " FAILED");
        return failed;
    }

    static void Rebuild()
    {
        Check(!Charlistguard.SkipRebuild(true, false, false), "lists already valid: never skipped (the game returns at once itself)");
        Check(!Charlistguard.SkipRebuild(false, true, true), "a whole player: the game's own rebuild runs");
        Check(Charlistguard.SkipRebuild(false, false, true), "no party list: skipped (the game throws at its first loop)");
        Check(Charlistguard.SkipRebuild(false, true, false), "no cross-scene state: skipped (the game throws at its second loop; the soak's stack 'UpdateCharacterLists <- get_Party')");
    }

    static void Units()
    {
        Check(!Charlistguard.SkipUnit(true, true), "a whole unit is added as before");
        Check(Charlistguard.SkipUnit(true, false), "a unit without a descriptor is left out (the soak's 'AddCharacterToLists <- UpdateCharacterLists')");
        Check(!Charlistguard.SkipUnit(false, false), "a null unit is left to the game (it logs 'Unit is null!' and returns by itself)");
        Check(Charlistguard.SkipUnit(true, true, true, false, true), "a pet whose master is gone is left out (IL_0052: master.IsDetached; the throw that went on in the load-probe soak)");
        Check(!Charlistguard.SkipUnit(true, true, true, true, true) && !Charlistguard.SkipUnit(true, true, false, false, true), "a pet with its master, and a unit that is no pet, are added as before");
        Check(Charlistguard.SkipUnit(true, true, false, false, false), "a player without its party, ex-companion or detached lists: the unit is left out (the game would throw reading them)");
        Check(Charlistguard.SkipUnit(true, false, false, false, true) && !Charlistguard.SkipUnit(false, false, false, false, false), "no descriptor: left out; no unit: left to the game");
        Check(Charlistguard.SkipLootUpdate(true) && !Charlistguard.SkipLootUpdate(false), "an open loot window skips its frame update only while a load runs (GetPartyCarryingCapacity <- LootWindowController.Update in the same soak)");
        Check(Charlistguard.KeepInvalid(1) && !Charlistguard.KeepInvalid(0), "the lists stay invalid only when a unit was left out (the game's throw leaves them invalid too)");
    }

    // The game's rebuild (2.1.7b IL) on a player and its units: "builds" (lists valid, every unit in), "throws", or
    // "returns" (already valid). The guard must never change a rebuild that builds, and must leave every rebuild that
    // throws invalid, as the throw does.
    static void GameModel()
    {
        int cases = 0, wrong = 0;
        foreach (bool valid in new[] { true, false })
        foreach (bool party in new[] { true, false })
        foreach (bool cross in new[] { true, false })
        foreach (bool torn in new[] { true, false })
        {
            cases++;
            string game = valid ? "returns" : !party || !cross || torn ? "throws" : "builds";
            bool skip = Charlistguard.SkipRebuild(valid, party, cross);
            int leftOut = !skip && !valid && torn && Charlistguard.SkipUnit(true, false) ? 1 : 0;
            bool endsValid = valid || (!skip && !Charlistguard.KeepInvalid(leftOut));
            if (game == "builds" && (skip || !endsValid)) { wrong++; Check(false, "the guard changes a rebuild that works: party " + party + ", cross " + cross); }
            if (game == "throws" && endsValid) { wrong++; Check(false, "a rebuild the game throws in ends valid with the guard: party " + party + ", cross " + cross + ", torn unit " + torn); }
            if (game == "returns" && skip) { wrong++; Check(false, "the guard skips a rebuild of valid lists"); }
        }
        Check(wrong == 0 && cases == 16, "over all " + cases + " cases a working rebuild is untouched and a throwing one ends invalid, as after the game's throw");
    }

    static void Guard()
    {
        var g = new Charlistguard.Guard();
        int asked = 0;
        Func<string> caller = () => { asked++; return "SomeController.Tick <- Game.Tick"; };
        string line = g.NoteUnit(caller);
        Check(line != null && line.Contains("units left out 1") && line.Contains("read by SomeController.Tick") && asked == 1 && g.UnitsThisRebuild == 1, "the first skip is said with the code that read the lists: " + line);
        Check(!line.Contains("Exception"), "the line does not say 'Exception' (the soak would count it as an exception of the mod)");
        line = g.NoteRebuild(true, false, caller);
        Check(line == null && asked == 1 && g.Rebuilds == 1, "the next skips are counted, not said, and the stack is not read again");
        for (int i = 0; i < Charlistguard.Guard.SayEvery - 3; i++) g.NoteUnit(caller);
        line = g.NoteUnit(caller);
        Check(line != null && line.Contains("rebuilds skipped 1") && !line.Contains("read by") && asked == 1, "then one line per " + Charlistguard.Guard.SayEvery + ", without the stack: " + line);
        line = new Charlistguard.Guard().NoteRebuild(false, true, () => { throw new InvalidOperationException("no stack"); });
        Check(line != null && line.Contains("party list") && !line.Contains("read by"), "a stack that cannot be read leaves the line without it");
        var m = new Dictionary<string, double>();
        g.Metrics(m);
        Check(m["guard.charlists"] == g.Rebuilds + g.Units && m["guard.charlists.units"] == g.Units, "the counters for the soak and the bot: " + m["guard.charlists"]);
        g.Metrics(null);
        Check(!Obstacleguard.Line(1, 1, 0, "first").Contains("Exception"), "the obstacle guard's line no longer says 'Exception' either (soak 2026-12-17 counted it as one of the mod's)");
    }

    static string Min(string side, int m, string rest) { return "SOAK-MIN side=" + side + " m=" + m + " t=" + (m * 60) + " " + rest; }

    static void Report()
    {
        var l = new List<string> { "SOAK-START id=soak-c pid=5 started=x plan=minutes=10" };
        for (int m = 0; m <= 10; m++)
        {
            l.Add(Min("host", m, "statecheck.done=" + m + " guard.charlists=0"));
            l.Add(Min("C2", m, "statecheck.done=" + m + " guard.charlists=" + (m >= 5 ? 4 : 0)));
        }
        l.Add("SOAK-END reason=time_is_up_(10_minutes)");
        List<string> r = SoakReport.Build(l);
        Check(r.Any(x => x.StartsWith("SOAK C2 game errors skipped:") && x.Contains("party-lists=4")), "the soak report says how many party-list errors each copy skipped: "
            + string.Join(" | ", r.Where(x => x.Contains("game errors skipped")).ToArray()));
        Check(!r.Any(x => x.StartsWith("FLAG") && x.Contains("party-list")), "a skip is not flagged (the game's error averted, not a mod fault)");
        SoakLog.Start();
        SoakLog.Note(Charlistguard.Line(1, 0, "a player without its party list", null));
        SoakLog.Note(Obstacleguard.Line(1, 1, 0, "first"));
        Check(SoakLog.Exceptions == 0, "neither guard's line counts as an exception in the soak");
        SoakLog.TakeFresh();
        SoakLog.Note("State check: in step with the host (230 values)");
        SoakLog.Note("State check: 1 of 230 values differ in party - party.gold: host=1200 here=1190");
        SoakLog.Note("State check: 1 of 231 values differ in party - party.gold: host=1300 here=1290");
        var kept = SoakLog.TakeFresh();
        Check(kept.Count == 1 && kept[0].Contains("party.gold: host=1200 here=1190") && SoakLog.Exceptions == 0 && SoakLog.Failures == 0,
            "a differing state check is kept for the report (once per shape), not counted as a problem (soak 2026-12-17 had 2 and could not say which): " + string.Join(" | ", kept.ToArray()));
        SoakLog.Stop();
    }

    static void Switch()
    {
        FeatureInfo f = FeatureSwitches.Find(FeatureSwitches.CharListGuard);
        Check(f != null && f.On && f.Default && !f.OptIn, "switch \"charlistguard\" exists, plain, on by default");
        Check(f != null && !FeatureSwitches.BothCopies.Contains(f.Name), "it need not match on every copy (each copy's own teardown)");
        foreach (string p in new[] { "CharlistRebuildPrefix", "CharlistRebuildPostfix", "CharlistAddPrefix", "CharlistLootUpdatePrefix" })
            Check(HookOwners.Patches.ContainsKey(p) && HookOwners.Patches[p] == FeatureSwitches.CharListGuard, p + " belongs to it (OwnerPart in src/Charlistguard.cs)");
    }
}
