using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Thread "hostlist" (#388, switch "hostlists"): what the host's skill-check objects and traps did. No network.</summary>
static class HostlistTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[hostlist] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Wire(); Kinds(); InGame(); Ask(); Switch(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.HostLists, true); }
        Console.WriteLine(failed == 0 ? "HOSTLIST PASSED" : "HOSTLIST: " + failed + " FAILED");
        return failed;
    }

    static void Wire()
    {
        string obj, what; List<string> types; bool save;
        var v = Hostlist.Encode("chest-1", "skill check (passed)", new[] { "ItemGive", "Spawn", "Conditional", "Spawn" });
        Check(v["types"] == "Conditional,ItemGive,Spawn" && v["save"] == "1", "types are sent sorted, once each, with the save mark (" + v["types"] + ")");
        Check(Hostlist.Decode(v, out obj, out what, out types, out save) && obj == "chest-1" && what == "skill check (passed)" && types.Count == 3 && save, "the message reads back");
        v["save"] = "0";
        Check(Hostlist.Decode(v, out obj, out what, out types, out save) && save, "the save mark is worked out from the types, not taken from the message");
        Check(!Hostlist.Decode(new Dictionary<string, string> { { "types", "Spawn" } }, out obj, out what, out types, out save) && !Hostlist.Decode(null, out obj, out what, out types, out save), "no object or no message: refused");
        Check(!Hostlist.Decode(new Dictionary<string, string> { { "obj", "x" } }, out obj, out what, out types, out save), "no types: refused");
        Check(Hostlist.Clean(Enumerable.Range(0, 100).Select(i => "T" + i)).Count == Hostlist.MaxTypes, "at most " + Hostlist.MaxTypes + " types");
        Check(Hostlist.Clean(new[] { "", null, "A,B" }).Count == 0 && Hostlist.Clean(null).Count == 0, "empty, missing and comma names are dropped");
    }

    static void Kinds()
    {
        Check(!Hostlist.NeedsSave(new[] { "ItemGive", "GainExp", "SetFlag", "SetObjectiveStatus", "DealDamage", "AttachBuff", "OpenDoor", "HideMapObject", "Conditional" }),
            "items, experience, flags, quests, damage, buffs, doors and hidden map objects follow without a save");
        foreach (string t in new[] { "Spawn", "Summon", "PlayCutscene", "TeleportParty", "HideUnit", "Destroy", "ShowExCompanion" })
            Check(Hostlist.NeedsSave(new[] { "ItemGive", t }), t + " needs the host's save");
        Check(!Hostlist.NeedsSave(null) && !Hostlist.NeedsSave(new string[0]), "nothing: no save");
        // Scene scan row 2 ("listteleport"): a climb or jump that teleports and hurts the party is followed without a save.
        Check(!Hostlist.NeedsSave(new[] { "TeleportParty", "DamageParty", "Conditional" }, true) && Hostlist.NeedsSave(new[] { "TeleportParty", "DamageParty" }, false),
            "a failed climb (teleport + damage) needs no save when teleports are followed, and does when not");
        Check(Hostlist.NeedsSave(new[] { "TeleportParty", "Spawn" }, true) && Hostlist.NeedsSave(new[] { "PlayCutscene" }, true), "a list that also spawns or plays a cutscene still needs it");
        Check(Hostlist.Followed(new[] { "TeleportParty" }, true) && !Hostlist.Followed(new[] { "TeleportParty" }, false) && !Hostlist.Followed(new[] { "DamageParty" }, true) && !Hostlist.Followed(null, true),
            "the log says when a teleport is followed");
        Dictionary<string, string> climb = Hostlist.Encode("jump-1", "skill check (failed)", new[] { "TeleportParty", "DamageParty" });
        string o, wh; List<string> ty; bool sv;
        Check(Hostlist.Decode(climb, true, out o, out wh, out ty, out sv) && !sv && Hostlist.Decode(climb, false, out o, out wh, out ty, out sv) && sv,
            "the joined copy decides from its own switch, whatever the host's message says");
        Check(FeatureSwitches.Find(FeatureSwitches.ListTeleport) != null && FeatureSwitches.On(FeatureSwitches.ListTeleport), "the switch listteleport exists and is on by default");
    }

    static void InGame()
    {
        Check(Hostlist.InGameChange(Hostlist.HiddenState, true) == -1, "hidden on the host, shown here: hide");
        Check(Hostlist.InGameChange("p;0=u", false) == 1 && Hostlist.InGameChange("-", false) == 1, "in the game on the host, hidden here: show");
        Check(Hostlist.InGameChange(Hostlist.HiddenState, false) == 0 && Hostlist.InGameChange("p", true) == 0, "the same on both: nothing");
        Check(Hostlist.InGameChange(null, true) == 0, "no state: nothing");
    }

    static void Ask()
    {
        var a = new QuietAsk();
        Check(!a.Pending && !a.Due(true, 1), "nothing wanted: nothing asked");
        a.Want("trap on chest-1", 10);
        Check(a.Pending && !a.Due(false, 11) && !a.Due(false, 50), "wanted during a fight: waits");
        Check(a.Due(true, 60) && a.Asked == 1 && !a.Pending && !a.Due(true, 61), "the first quiet moment: asked once");
        a.Want("one", 100); a.Want("two", 150);
        Check(!a.Due(false, 100 + Hostlist.AskWithinSeconds - 1), "a second reason does not push the wait back...");
        Check(!a.Due(false, 100 + Hostlist.AskWithinSeconds + 1) && a.Dropped == 1 && !a.Pending, "...and after " + Hostlist.AskWithinSeconds + " s without a quiet moment the ask is dropped");
        a.Want("x", 200); a.Forget();
        Check(!a.Pending && !a.Due(true, 201), "Forget drops it");
    }

    static void Switch()
    {
        var info = FeatureSwitches.Find(FeatureSwitches.HostLists);
        Check(info != null && info.OptIn && info.Side == "both" && FeatureSwitches.On(FeatureSwitches.HostLists), "the switch 'hostlists' exists, opt-in, on by default, both copies");
        Check(FeatureSwitches.OptIn.Any(f => f.Name == FeatureSwitches.HostLists) && !FeatureSwitches.All.Any(f => f.Name == FeatureSwitches.HostLists), "it stands with the other opt-in switches");
        Check(new[] { "HostlistSkillCheckPostfix", "HostlistTrapPostfix", "HostlistDisarmPrefix", "HostlistDisarmPostfix" }.All(p => HookOwners.Patches.ContainsKey(p) && HookOwners.Patches[p] == FeatureSwitches.HostLists), "its four patches belong to it");
    }
}
