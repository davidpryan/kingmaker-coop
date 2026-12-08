// Weak-spot list 2026-12-08 item 8 (switch "objcheck"): broken or hidden map objects, object states and loot containers
// in the state check (src/Objcheck.cs), and that the state check treats the keys as report only. No sockets.
using System;
using System.Collections.Generic;
using KingmakerCoop;

static class ObjcheckTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[objcheck] " + what); if (!ok) failed++; }

    static Objcheck.MapObject O(string id, string name, bool inGame, string state = "-")
    {
        return new Objcheck.MapObject { Id = id, Name = name, InGame = inGame, State = state };
    }

    static Objcheck.Container C(string id, string name, params object[] items)
    {
        var d = new Dictionary<string, int>();
        for (int i = 0; i + 1 < items.Length; i += 2) d[(string)items[i]] = (int)items[i + 1];
        return new Objcheck.Container { Id = id, Name = name, Items = d };
    }

    public static int Run()
    {
        failed = 0;
        var objects = new List<Objcheck.MapObject>
        {
            O("aaaaaaaa-1111", "BreakableWall", false, null),          // broken: hidden by its damage trigger
            O("bbbbbbbb-2222", "Door_01", true, "-;0=uo"),             // unlocked and open
            O("cccccccc-3333", "Barrel", true, "-"),                   // nothing to say
            O("dddddddd-4444", "Trap", true, "pt"),                    // spotted, disarmed
            O("", "NoId", false),                                      // no id: left out
        };
        Check(Objcheck.Out(objects) == "1 BreakableWall~aaaaaaaa", "out: only the object out of the game (" + Objcheck.Out(objects) + ")");
        string st = Objcheck.State(objects);
        Check(st == "2 Door_01~bbbbbbbb=-|0=uo,Trap~dddddddd=pt", "state: in-game objects with a state, separators swapped (" + st + ")");
        Check(Objcheck.Out(null) == "0" && Objcheck.State(new List<Objcheck.MapObject>()) == "0" && Objcheck.Loot(null) == "0", "nothing: \"0\"");

        // Order does not matter (each copy lists State.MapObjects in its own order).
        var reversed = new List<Objcheck.MapObject>(objects); reversed.Reverse();
        Check(Objcheck.Out(reversed) == Objcheck.Out(objects) && Objcheck.State(reversed) == Objcheck.State(objects), "the order of the objects does not matter");

        // A wall broken on one copy only, a door open on one copy only: the texts differ.
        var other = new List<Objcheck.MapObject>(objects); other[0] = O("aaaaaaaa-1111", "BreakableWall", true, "-");
        Check(Objcheck.Out(other) != Objcheck.Out(objects), "a wall standing here and broken on the host shows as a difference");
        other = new List<Objcheck.MapObject>(objects); other[1] = O("bbbbbbbb-2222", "Door_01", true, "-;0=uc");
        Check(Objcheck.State(other) != Objcheck.State(objects), "a door closed here and open on the host shows as a difference");

        // Containers: empty ones left out; contents hashed, order-free.
        var chests = new List<Objcheck.Container>
        {
            C("eeeeeeee-5555#0", "Chest", "gold", 120, "potion", 2),
            C("ffffffff-6666#1", "Barrel", "potion", 0),   // empty
            C("", "NoId", "gold", 1),
        };
        string loot = Objcheck.Loot(chests);
        Check(loot.StartsWith("1 Chest~eeeeeeee=2/122/") && !loot.Contains("Barrel"), "loot: only the container that holds something, stacks/items/hash (" + loot + ")");
        var swapped = new List<Objcheck.Container> { C("eeeeeeee-5555#0", "Chest", "potion", 2, "gold", 120) };
        Check(Objcheck.Loot(swapped) == loot, "the order of the items does not matter");
        var taken = new List<Objcheck.Container> { C("eeeeeeee-5555#0", "Chest", "gold", 120, "potion", 1) };
        Check(Objcheck.Loot(taken) != loot, "a potion taken on one copy only shows, without the chest being opened (" + Objcheck.Loot(taken) + ")");
        var other2 = new List<Objcheck.Container> { C("eeeeeeee-5555#0", "Chest", "gold", 120, "scroll", 2) };
        Check(Objcheck.Loot(other2) != loot, "other items with the same counts still differ (hash)");
        Check(Objcheck.Contents(new Dictionary<string, int>()) == null && Objcheck.Contents(null) == null, "an empty container has no contents text");

        // Many objects: count and hash, and a difference in one not shown still shows.
        var many = new List<Objcheck.MapObject>();
        for (int i = 0; i < 20; i++) many.Add(O("id" + i.ToString("00") + "xxxxxx", "Wall", false));
        var many2 = new List<Objcheck.MapObject>(many); many2[19] = O("id19yyyyyy", "Wall", false);
        string t1 = Objcheck.Out(many), t2 = Objcheck.Out(many2);
        Check(t1.StartsWith("20 #") && t1 != t2, "over " + Combatprint.MaxShown + " entries: count and hash, a difference beyond the shown ones still shows (" + t1 + " / " + t2 + ")");

        // A long state is not cut (a name is): two states that differ only at the end still differ.
        string longA = "p;0=u;1=d1;2=h10;3=s11;4=o;5=c;6=d2;7=x", longB = longA.Substring(0, longA.Length - 1) + "u";
        Check(Objcheck.State(new[] { O("x", "Lever", true, longA) }) != Objcheck.State(new[] { O("x", "Lever", true, longB) }), "a long state is compared whole");

        Check(Objcheck.OutKey.StartsWith("info.") && Objcheck.StateKey.StartsWith("info.") && Objcheck.LootKey.StartsWith("info."), "all keys are info. keys: listed, never counted, never a reload");
        Check(Session.IsReportOnly(Objcheck.OutKey) && Session.IsReportOnly(Objcheck.StateKey) && Session.IsReportOnly(Objcheck.LootKey), "the state check treats them as report only");
        Check(Objcheck.Kind(Objcheck.OutKey) == "objout" && Objcheck.Kind(Objcheck.StateKey) == "objstate" && Objcheck.Kind(Objcheck.LootKey) == "loot" && Objcheck.Kind("info.npcs.out") == null, "the kinds");
        Check(Objcheck.Line(objects, chests).Contains("5 object(s), 3 container(s) looked at"), "the bot line");
        Check(FeatureSwitches.Find(FeatureSwitches.ObjCheck) != null && FeatureSwitches.On(FeatureSwitches.ObjCheck), "the switch objcheck exists and is on by default");
        return failed;
    }
}
