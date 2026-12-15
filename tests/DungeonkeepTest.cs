using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>COVERAGE row R9 (switch "dungeonkeep"): a joined copy does not make a dungeon stage of its own by following
/// the host; the bot's stage fingerprint. No network.</summary>
static class DungeonkeepTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[dungeonkeep] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Decide(); Stage(); Lines(); Print(); Switch(); HubEntry(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "DUNGEONKEEP PASSED" : "DUNGEONKEEP: " + failed + " FAILED");
        return failed;
    }

    static void Decide()
    {
        var D = Dungeonkeep.Decision.Follow;
        Check(Dungeonkeep.Follow(false, false, true) == D && Dungeonkeep.Follow(false, false, false) == D, "an area that is no dungeon stage is followed as before, switch on or off");
        Check(Dungeonkeep.Follow(true, false, true) == Dungeonkeep.Decision.Refuse, "switch on: a stage this copy has not made is not followed into (it would roll its own traps, chests and loot)");
        Check(Dungeonkeep.Follow(true, true, true) == D, "a stage already in this copy's state (StageArea is that area, from the host's save) is followed: loading it makes nothing new");
        Check(Dungeonkeep.Follow(true, false, false) == Dungeonkeep.Decision.FollowOwnStage, "switch off: followed, and said to be this copy's own stage");
    }

    static void Stage()
    {
        Check(Dungeonkeep.MadeHere(true, 4, 4), "the stage area and the stage number are the host's: made here");
        Check(!Dungeonkeep.MadeHere(true, 3, 4), "review 2026-12-08: the same area as an earlier stage of this copy's, but the host is a stage deeper: not made here (the DLC reuses areas across stages)");
        Check(!Dungeonkeep.MadeHere(true, 4, -1), "the host's stage not known (an older host): never taken as made here");
        Check(!Dungeonkeep.MadeHere(false, 4, 4), "another area: not made here");
        Check(Dungeonkeep.ParseStage("12") == 12 && Dungeonkeep.ParseStage("0") == 0, "the travel note's stage is read");
        Check(Dungeonkeep.ParseStage(null) == -1 && Dungeonkeep.ParseStage("") == -1 && Dungeonkeep.ParseStage("-2") == -1 && Dungeonkeep.ParseStage("x") == -1 && Dungeonkeep.ParseStage("1234567") == -1, "a missing, negative, odd or overlong stage is -1");
    }

    static void Lines()
    {
        string r = Dungeonkeep.Line(Dungeonkeep.Decision.Refuse, "Area_Cyclop_3");
        Check(r != null && r.Contains("Area_Cyclop_3") && r.Contains("waiting for the host's save"), "a refusal names the stage and says what this copy waits for: " + r);
        string o = Dungeonkeep.Line(Dungeonkeep.Decision.FollowOwnStage, null);
        Check(o != null && o.Contains("the next stage") && o.Contains("dungeonkeep off"), "a follow with the switch off says it is this copy's own stage and names the switch");
        Check(Dungeonkeep.Line(Dungeonkeep.Decision.Follow, "x") == null, "a plain follow has no line");
    }

    static void Print()
    {
        var units = new List<string> { Dungeonkeep.UnitLine("u1", "Gnoll"), Dungeonkeep.UnitLine("u2", "Ogre") };
        var objects = new List<string> { Dungeonkeep.ObjectLine("door1", true), Dungeonkeep.ObjectLine("trapA", false) };
        var traps = new List<string> { Dungeonkeep.TrapLine("t1", "SpikeTrap", 22, 18), Dungeonkeep.TrapLine("t2", "FireTrap", 24, null) };
        var loot = new List<string> { Dungeonkeep.LootLine("chest1", new[] { new KeyValuePair<string, int>("Gold", 10), new KeyValuePair<string, int>("Potion", 1), new KeyValuePair<string, int>("Gold", 5) }) };
        Check(loot[0] == "l chest1 Goldx15,Potionx1", "a container's items are summed by blueprint and listed in a fixed order: " + loot[0]);
        Check(traps[1] == "t t2 FireTrap 24 -", "a trap without a perception DC prints '-': " + traps[1]);
        string a = Dungeonkeep.Fingerprint(3, "Area_Cyclop_3", 12345, units, objects, traps, loot);
        string b = Dungeonkeep.Fingerprint(3, "Area_Cyclop_3", 12345, Enumerable.Reverse(units).ToList(), Enumerable.Reverse(objects).ToList(), Enumerable.Reverse(traps).ToList(), loot);
        Check(a == b, "the fingerprint does not depend on the order the game lists things in: " + a);
        Check(TestBot.WordsAfter("ok: " + a, "fp", 1) == Dungeonkeep.Hash(new[] { "s 3 Area_Cyclop_3 12345" }.Concat(units).Concat(objects).Concat(traps).Concat(loot)), "'expect-same fp' reads the hash of everything");
        Check(TestBot.WordsAfter("ok: " + a, "stage", 1) == "3" && TestBot.WordsAfter("ok: " + a, "seed", 1) == "12345" && TestBot.WordsAfter("ok: " + a, "traps", 1) == "2", "stage, seed and counts can be compared word by word");
        var otherDc = new List<string> { Dungeonkeep.TrapLine("t1", "SpikeTrap", 23, 18), traps[1] };
        Check(Dungeonkeep.Fingerprint(3, "Area_Cyclop_3", 12345, units, objects, otherDc, loot) != a, "one disable DC rolled differently changes the fingerprint");
        var otherHidden = new List<string> { Dungeonkeep.ObjectLine("door1", false), objects[1] };
        Check(Dungeonkeep.Fingerprint(3, "Area_Cyclop_3", 12345, units, otherHidden, traps, loot) != a, "another secret door picked (an object in or out of the game) changes it");
        Check(Dungeonkeep.Fingerprint(3, "Area_Cyclop_3", 12346, units, objects, traps, loot) != a && Dungeonkeep.Fingerprint(4, "Area_Cyclop_3", 12345, units, objects, traps, loot) != a, "another seed or stage changes it");
        string none = Dungeonkeep.Fingerprint(0, null, null, null, null, null, null);
        Check(none.Contains("seed none") && none.Contains("area -") && TestBot.WordsAfter(none, "fp", 1).Length == 8, "no stage made here yet: seed 'none', still a fingerprint: " + none);
        Check(Dungeonkeep.Hash(new string[0]) == "811c9dc5", "the hash of nothing is FNV-1a's offset basis (32 bit)");
    }

    static void Switch()
    {
        FeatureInfo f = FeatureSwitches.Find(FeatureSwitches.DungeonKeep);
        Check(f != null && f.Side == "client" && f.OptIn && f.On && !f.MustMatchOnAll, "switch dungeonkeep: a joined copy's own, on by default as the other opt-ins, need not match the host's");
    }

    /// <summary>PC fixture job 2026-12-15 (build-dungeon-stage): the game's go-deeper does nothing in the hub (IL), so the
    /// bot enters as the hub's exit does, on the host only, and a go-deeper that changed nothing is never "ok".</summary>
    static void HubEntry()
    {
        Check(Dungeonkeep.HubEnterStage(0) == 1 && Dungeonkeep.HubEnterStage(-1) == 1, "the hub's entry raises stage 0 to FirstStage 1 (ActionEnterToDungeon, EnterTheGungeon FirstStage 1)");
        Check(Dungeonkeep.HubEnterStage(4) == 4, "a deeper stage already reached is kept (the action only raises it)");
        Check(Dungeonkeep.HubEnterRefusal(false, true, "DungeonStartHub_Roguelike") == null, "the host with an enter point enters");
        string j = Dungeonkeep.HubEnterRefusal(true, true, "DungeonStartHub_Roguelike");
        Check(j != null && j.StartsWith("fail:") && j.Contains("only the host"), "a joined copy never loads a stage itself from the hub (it would make its own stage)");
        Check((Dungeonkeep.HubEnterRefusal(false, false, "H") ?? "").StartsWith("fail:"), "no enter point: fail, not ok");
        string same = Dungeonkeep.DeeperAnswer("DungeonStartHub_Roguelike", false, 0, 0);
        Check(same.StartsWith("fail:"), "PC 2026-12-15: a go-deeper that left the stage as it was is a FAIL, not 'ok' (" + same + ")");
        Check(Dungeonkeep.DeeperAnswer("Area_X", false, 1, 2).StartsWith("ok:") && Dungeonkeep.DeeperAnswer("Area_X", true, 1, 1).StartsWith("ok:"), "a stage deeper, or left to the host, is ok");
        string hub = Dungeonkeep.NotInStage(false, true, "DungeonStartHub_Roguelike");
        Check(hub.StartsWith("fail:"), "in the hub a stage-only word fails, so 'retry 300 H dungeon-fingerprint' waits for the stage's load and a build stuck in the hub fails");
        Check(Dungeonkeep.NotInStage(false, false, "OlegsTradingPost").StartsWith("skip:") && Dungeonkeep.NotInStage(true, false, "A") == null, "outside the dungeon it is a skip as before; in a stage nothing");
    }

}
