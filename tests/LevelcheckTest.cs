using System;
using System.IO;
using System.Collections.Generic;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>#430 step 3: the check before the level-up window opens on a joined copy (src/Levelcheck.cs). Every case
/// the host's OnLevelUpAsked refuses is refused here first; an unknown host figure is never a reason. No game.</summary>
static class LevelcheckTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[levelcheck] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rules(); Wiring(); Scanner(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "LEVELCHECK PASSED" : "LEVELCHECK: " + failed + " FAILED");
        return failed;
    }

    static Levelcheck.Facts Mine() {
        return new Levelcheck.Facts { Name = "Linzi", Owner = 2, LocalId = 2, LevelHere = 3, HostLevel = "3", HostDead = "False", HostUnitInCombat = 0, HostPartyInCombat = 0, HostXp = 6000, XpNeeded = 6000 };
    }

    static void Rules() {
        Check(Levelcheck.Why(Mine()) == null, "own character, same level, enough experience on the host: the window opens");
        { var r = Mine(); r.CombatHere = true; r.HostLevel = "9"; r.LevelHere = 3; Check(Levelcheck.RespecWhy(r) == null, "a respec of its own character ignores fight, level and experience (owner rule only)"); }
        { var r = Mine(); r.Owner = 0; r.OwnerName = "Host"; r.LocalId = 2; Check(Levelcheck.RespecWhy(r) == LocalRefusals.LevelUpOwnerWhy(0, 2, "Host"), "a respec of another player's character is refused with the owner wording"); }
        var f = Mine(); f.Owner = 0; f.OwnerName = "Host";
        string why = Levelcheck.Why(f);
        Check(why != null && why.Contains("belongs to Host") && why == LocalRefusals.LevelUpOwnerWhy(0, 2, "Host"), "another player's character: the host's own owner wording (" + why + ")");
        f = Mine(); f.CombatHere = true; Check(Levelcheck.Why(f) == "not during a fight", "a fight here");
        f = Mine(); f.HostUnitInCombat = 1; Check(Levelcheck.Why(f) == "it is in a fight on the host", "this character in a fight on the host");
        f = Mine(); f.HostPartyInCombat = 1; Check(Levelcheck.Why(f) == "the party is in a fight on the host", "the party in a fight on the host");
        HostCombat();
        f = Mine(); f.DeadHere = true; Check(Levelcheck.Why(f) == "it is dead", "dead here");
        f = Mine(); f.HostDead = "True"; Check(Levelcheck.Why(f) == "it is dead on the host", "dead on the host");
        f = Mine(); f.HostLevel = "4"; Check(Levelcheck.Why(f) != null && Levelcheck.Why(f).Contains("level 4 on the host"), "another level on the host");
        f = Mine(); f.HostXp = 5999; Check(Levelcheck.Why(f) != null && Levelcheck.Why(f).Contains("5999") && Levelcheck.Why(f).Contains("level 4 needs 6000"), "too little experience on the host (" + Levelcheck.Why(f) + ")");
        f = Mine(); f.HostXp = -1; f.HostLevel = null; f.HostDead = null; f.HostUnitInCombat = -1; f.HostPartyInCombat = -1; f.XpNeeded = -1;
        Check(Levelcheck.Why(f) == null, "unknown host figures are never a reason to refuse");
        f = Mine(); f.HostXp = -1;
        Check(Levelcheck.Why(f) == null, "no party.xp heard from the host (an older host): the known XP table alone is no reason to refuse");
        f = Mine(); f.HostLevel = "x"; Check(Levelcheck.Why(f) == null, "an unreadable host level is not a reason either");
        Check(Levelcheck.Why(null) == null, "no facts: open");
        string line = Levelcheck.Line("Linzi", "the host is in a fight");
        Check(line.Contains("Linzi") && line.Contains("the host is in a fight") && line.Contains("not opened"), "the line names the character, the reason and that the window was not opened");
    }

    static UnitSnapshot U(string id, bool combat) { return new UnitSnapshot { UnitId = id, InCombat = combat }; }

    /// <summary>The host's combat state comes from its unit snapshots and counts only this character and the party.</summary>
    static void HostCombat() {
        var party = new HashSet<string> { "me", "pal" };
        int u, p;
        Levelcheck.HostCombat(null, "me", party, out u, out p);
        Check(u == -1 && p == -1, "no host snapshot: both unknown, never a reason");
        Levelcheck.HostCombat(new List<UnitSnapshot> { U("me", false), U("pal", false), U("wolf", true), U("bandit", true) }, "me", party, out u, out p);
        Check(u == 0 && p == 0, "a fight elsewhere in the area on the host (enemies in combat, the party not): no reason (" + u + "/" + p + ")");
        var f = Mine(); f.HostUnitInCombat = u; f.HostPartyInCombat = p;
        Check(Levelcheck.Why(f) == null, "so the window opens during a fight in the area the party is not in");
        Levelcheck.HostCombat(new List<UnitSnapshot> { U("me", false), U("pal", true), U("wolf", true) }, "me", party, out u, out p);
        Check(u == 0 && p == 1, "another party member fighting on the host: the party is in combat");
        Levelcheck.HostCombat(new List<UnitSnapshot> { U("me", true) }, "me", new HashSet<string>(), out u, out p);
        Check(u == 1 && p == 1, "this character fighting on the host counts even when the party list is empty");
        Levelcheck.HostCombat(new List<UnitSnapshot> { U("wolf", true) }, "me", party, out u, out p);
        Check(u == -1 && p == 0, "this character not in the host's snapshot: its own state unknown, the party not fighting");
    }

    /// <summary>The hook scanner reads a parameter type given as `Type x = Type.GetType("Full, Asm")` (JToken here).</summary>
    static void Scanner() {
        string src = "class Main {\n static void I(HarmonyInstance harmony) {\n  Type jtoken = Type.GetType(\"Newtonsoft.Json.Linq.JToken, Newtonsoft.Json\");\n"
            + "  Hook(harmony, \"x\", typeof(Kingmaker.UI.LevelUp.CharacterBuildController), \"HandleLevelUpStart\", new[] { typeof(Kingmaker.UnitLogic.UnitDescriptor), jtoken, typeof(Action) }, \"LevelCheckPrefix\");\n }\n}\n";
        var sites = HookSourceScan.Scan(new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, string>> { new System.Collections.Generic.KeyValuePair<string, string>("Main.cs", src) });
        var site = sites.Find(x => x.Member == "HandleLevelUpStart");
        Check(site != null && site.Args != null && site.Args.Count == 3 && site.Args[1] == "=Newtonsoft.Json.Linq.JToken",
            "the hook scanner resolves a Type.GetType variable in a parameter list (" + (site == null || site.Args == null ? "none" : string.Join(", ", site.Args.ToArray())) + ")");
    }

    static void Wiring() {
        string root = Directory.GetCurrentDirectory();
        while (root != null && !File.Exists(Path.Combine(root, "AGENTS.md"))) root = Path.GetDirectoryName(root);
        if (root == null) { Check(false, "no repository folder (AGENTS.md) above the current folder"); return; }
        var sw = FeatureSwitches.Find(FeatureSwitches.LevelCheck);
        Check(sw != null && !sw.OptIn && sw.Side == "client", "'levelcheck' is a default-on switch for the joined copy");
        string main = File.ReadAllText(Path.Combine(root, "src/Main.cs"));
        string part = File.ReadAllText(Path.Combine(root, "src/Game/GameBridge.Levelcheck.cs"));
        string bridge = File.ReadAllText(Path.Combine(root, "src/Game/GameBridge.cs"));
        Check(main.Contains("\"HandleLevelUpStart\"") && main.Contains("Type jtoken = Type.GetType(") && main.Contains("\"LevelCheckPrefix\"") && main.Contains("return Main.Bridge.BeforeLevelUpWindow(unit, mode)"), "the window's opening is hooked and the prefix can refuse it");
        Check(HookOwners.Patches.ContainsKey("LevelCheckPrefix") && HookOwners.Patches["LevelCheckPrefix"] == "levelcheck", "the hook belongs to 'levelcheck' (HookOwners)");
        Check(part.Contains("Levelcheck.Why(") && part.Contains("LocalRefuseShow(\"levelup-check\"") && part.Contains("FeatureSwitches.On(FeatureSwitches.LevelCheck)"), "the game part asks the rule, shows the line and obeys the switch");
        Check(File.ReadAllText(Path.Combine(root, "src/Game/GameBridge.Partyxp.cs")).Contains("LevelcheckNoteXp(v)"), "the host's party.xp figures are kept for the check (#432)");
        // The host's refusals in OnLevelUpAsked that a joined copy can know before the window opens are all in the rule.
        Check(bridge.Contains("LocalRefusals.LevelUpOwnerWhy(") && bridge.Contains("CharacterLevel + 1 != level") && bridge.Contains("LevelUpController.CanLevelUp(unit.Descriptor)"),
            "the host still checks owner, level and CanLevelUp (combat, death, experience), which the rule mirrors");
        Check(part.Contains("Levelcheck.HostCombat(AuditHostUnits()") && !part.Contains("\"units.inCombat\""), "the host's combat figure is per unit from its snapshots, not the area count units.inCombat");
        Check(bridge.Contains("LevelcheckBotAction(w, session)") && File.ReadAllText(Path.Combine(root, "tests/scenarios/levelup-check.txt")).Contains("# features: levelcheck"), "bot action and scenario");
    }
}
