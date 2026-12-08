using System;
using KingmakerCoop;

/// <summary>Beneath the Stolen Lands (switch "packdeath"): a dungeon pack's death runs on the host only, and the host asks
/// for a save when it made something the others must have. No network.</summary>
static class PackdeathTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[packdeath] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Decide(); Save(); Lines(); Switch(); Key(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "PACKDEATH PASSED" : "PACKDEATH: " + failed + " FAILED");
        return failed;
    }

    static void Key()
    {
        Check(Packdeath.DungeonValue(0, 0, null, 0, 0) == null, "key: no delve, no key (saves without the DLC add nothing)");
        string a = Packdeath.DungeonValue(3, 1, "BoonA", 0, 0), b = Packdeath.DungeonValue(3, 1, "BoonA", 1, 0), c = Packdeath.DungeonValue(3, 1, "BoonA", 0, 1);
        Check(a != null && a != b && a != c && b != c, "key: a vendor slot the host's pack death made shows as a difference (" + a + " / " + b + " / " + c + ")");
        Check(Packdeath.DungeonValue(4, 1, "BoonA", 0, 0) != a && Packdeath.DungeonValue(3, 2, "BoonA", 0, 0) != a && Packdeath.DungeonValue(3, 1, "BoonB", 0, 0) != a, "key: stage, delve and boon count");
        Check(Packdeath.DungeonKey.StartsWith("story."), "key: a story key (a lasting difference brings the host's save)");
    }

    static void Decide()
    {
        var R = Packdeath.Decision.Run; var S = Packdeath.Decision.Skip;
        Check(Packdeath.Decide(true, true, true) == S, "a joined copy (any of up to 3) skips its own unit's death: its loot, rest icon, portal and vendor slot would be its own");
        Check(Packdeath.Decide(false, true, true) == R, "the host runs the death: its game makes the pack's loot");
        Check(Packdeath.Decide(true, true, false) == R, "switch off: the joined copy runs its own as before");
        Check(Packdeath.Decide(true, false, true) == R, "another unit's death (the game calls every part's handler) is left alone: the method does nothing for it");
        Check(Packdeath.Decide(false, false, false) == R, "no session or host, another unit: runs");
    }

    static void Save()
    {
        string r = Packdeath.SaveReason(true, true, 40, 41, false, "Gnoll");
        Check(r != null && r.Contains("Gnoll") && r.Contains("1 object"), "one object spawned (a chest or the rest icon): a save for everyone, naming the unit: " + r);
        r = Packdeath.SaveReason(true, true, 40, 43, true, "Ogre");
        Check(r != null && r.Contains("3 objects") && r.Contains("vendor slot"), "objects and a vendor slot are both named: " + r);
        r = Packdeath.SaveReason(true, true, 40, 40, true, null);
        Check(r != null && r.Contains("vendor slot") && r.Contains("?"), "a vendor slot alone asks for a save (the joined copies skipped AddItemsToVendors); an unknown name is '?'");
        Check(Packdeath.SaveReason(true, true, 40, 40, false, "x") == null, "nothing spawned (the random chances missed) and no vendor slot: no save");
        Check(Packdeath.SaveReason(true, true, 40, 39, false, "x") == null, "fewer objects afterwards (something else went away): no save");
        Check(Packdeath.SaveReason(false, true, 1, 5, true, "x") == null, "switch off: the others made their own, no save");
        Check(Packdeath.SaveReason(true, false, 1, 5, true, "x") == null, "nobody joined: no save");
    }

    static void Lines()
    {
        string l = Packdeath.SkipLine("Ogre", true, true);
        Check(l.Contains("Ogre") && l.Contains("vendor slot, portal") && l.Contains("host's save"), "the joined copy's line names the unit, what it left, and that the host's save brings it: " + l);
        Check(Packdeath.SkipLine(null, false, true).Contains("(portal)"), "a portal alone is named");
        Check(!Packdeath.SkipLine("x", false, false).Contains("("), "nothing special: no brackets");
        Check(Packdeath.Stats(2, 3, 1) == "skipped 2 ran 3 saves-asked 1", "the bot's counts line");
    }

    static void Switch()
    {
        Check(FeatureSwitches.On(FeatureSwitches.PackDeath), "the switch is on by default (as the other former opt-ins)");
        Check(Array.IndexOf(FeatureSwitches.BothCopies, FeatureSwitches.PackDeath) >= 0, "it must match on every copy: a joined copy that skips needs a host that sends the save");
    }
}
