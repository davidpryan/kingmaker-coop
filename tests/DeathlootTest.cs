using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>
/// Thread "deathloot" (src/Deathloot.cs). PC round h (q940x002 "reports", 2026-12-10): a host-spawned kobold's body held
/// 7 gold coins on the host and a pearl and one item more on the joined copy; a dismembered kobold's body stayed whole on
/// the joined copy beside the host's bag of its items. No ports.
/// </summary>
static class DeathlootTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[deathloot] " + what); if (!ok) failed++; }

    public static int Run() {
        Host(); Message(); Client(); Body(); Wiring();
        Console.WriteLine(failed == 0 ? "DEATHLOOT PASSED" : "DEATHLOOT: " + failed + " FAILED");
        return failed;
    }


    static void Wiring() {
        string d = Directory.GetCurrentDirectory(), root = null;
        for (int i = 0; i < 6 && d != null; i++) { if (File.Exists(Path.Combine(d, "src", "Deathloot.cs"))) { root = d; break; } d = Path.GetDirectoryName(d); }
        if (root == null) { Console.WriteLine("info [deathloot] source not found; wiring not checked"); return; }
        string g = File.ReadAllText(Path.Combine(root, "src", "Game", "GameBridge.Deathloot.cs"));
        string w = File.ReadAllText(Path.Combine(root, "src", "Game", "GameBridge.Lootwin.cs"));
        string l = File.ReadAllText(Path.Combine(root, "src", "Game", "GameBridge.Loot.cs"));
        Check(g.Contains("_deathloot.Look(") && g.Contains("SendGame(\"loot.body\"") && g.Contains("StashCounts(unit.Descriptor.Inventory)"), "wiring: the host sends each due body with the counts the loot window's ask uses");
        Check(g.Contains("StashOnContents(LootAsStashContents(stashId"), "wiring: a joined copy applies a body as any container's host contents (an open loot window included)");
        Check(g.Contains("Deathloot.BodyStep(") && g.Contains("unit.Destroy()"), "wiring: a body the host's death effect took apart is emptied and destroyed here");
        Check(w.Contains("v[p + \"ud\"] = \"1\"") && w.Contains("DeathlootOnBagGone(") && w.Contains("DeathlootTick(dt)"), "wiring: the bag message says when its unit is gone on the host, and the tick runs");
        Check(l.Contains("case \"loot.body\"") && l.Contains("FeatureSwitches.On(FeatureSwitches.LootLists)) DeathlootOnBody(v)"), "wiring: a joined copy takes loot.body under switch lootlists");
    }

    static void Host() {
        var d = new Deathloot();
        d.Baseline(new[] { "old-body" });
        Check(d.Look(0, new[] { "old-body" }).Count == 0, "the dead already in the area when it loaded are not sent (the area's list on arrival has them)");
        // q940x002: ray-wait's cleanup kills 121e5de4 at t=10
        Check(d.Look(10, new[] { "old-body", "121e5de4" }).Count == 0, "a body is not sent the moment the unit dies (a death effect may still move its items)");
        Check(d.Look(10.5, new[] { "old-body", "121e5de4" }).Count == 0, "nor half a second later");
        var due = d.Look(11.1, new[] { "old-body", "121e5de4" });
        Check(due.Count == 1 && due[0] == "121e5de4", "after " + Deathloot.DelaySeconds + " s it is sent, once");
        Check(d.Look(15, new[] { "old-body", "121e5de4" }).Count == 0 && d.Sent == 1, "and not again while it stays dead");
        // raised and killed again: sent again
        Check(d.Look(16, new[] { "old-body" }).Count == 0, "raised: forgotten");
        d.Look(20, new[] { "old-body", "121e5de4" });
        Check(d.Look(21.5, new[] { "old-body", "121e5de4" }).SequenceEqual(new[] { "121e5de4" }), "killed again: its body is sent again");
        // a unit that dies and is raised within the delay is never sent
        d.Look(30, new[] { "flicker" });
        Check(d.Look(30.4, new string[0]).Count == 0 && d.Look(32, new string[0]).Count == 0, "a unit raised before the delay ran out is not sent");
        // four players: one message to all; the rule does not depend on how many copies there are
        var many = new Deathloot();
        many.Baseline(null);
        many.Look(0, new[] { "b", "a", "c" });
        Check(many.Look(2, new[] { "b", "a", "c" }).SequenceEqual(new[] { "a", "b", "c" }), "several deaths at once: each body once, in a fixed order");
        Check(many.Look(3, new string[] { null, "" }).Count == 0, "empty ids are ignored");
    }

    static void Message() {
        var counts = new Dictionary<string, int> { { "f2bc0997c24e573448c6c91d2be88afa", 7 }, { "zero", 0 } };
        var v = Deathloot.Encode("OlegsTradingPost", "121e5de4", counts);
        Check(v != null && v["area"] == "OlegsTradingPost" && v["id"] == "121e5de4" && v["i:f2bc0997c24e573448c6c91d2be88afa"] == "7", "the message carries the area, the host's unit id and the item counts");
        Check(!v.ContainsKey("i:zero"), "a count of 0 is not sent");
        var back = Deathloot.Counts(v);
        Check(back.Count == 1 && back["f2bc0997c24e573448c6c91d2be88afa"] == 7, "the counts read back");
        var empty = Deathloot.Encode("A", "u", new Dictionary<string, int>());
        Check(empty != null && Deathloot.Counts(empty).Count == 0, "an empty body is sent too (the joined copy's body must be emptied)");
        var big = new Dictionary<string, int>();
        for (int i = 0; i <= Deathloot.MaxKinds; i++) big["k" + i] = 1;
        Check(Deathloot.Encode("A", "u", big) == null, "a body with more than " + Deathloot.MaxKinds + " kinds is left to the loot window's own ask");
        Check(Deathloot.Encode("A", "", counts) == null, "no unit id: nothing to send");
        var odd = new Dictionary<string, string> { { "i:x", "-2" }, { "i:y", "abc" }, { "i:z", "3" }, { "other", "5" } };
        var c = Deathloot.Counts(odd);
        Check(c.Count == 1 && c["z"] == 3, "only positive whole counts under i: are read");
    }

    static void Client() {
        Check(Deathloot.Step(true, true, true, 0) == Deathloot.Act.Apply, "the unit is dead here: the body is matched now");
        Check(Deathloot.Step(true, true, false, 1) == Deathloot.Act.Wait, "still alive here (the host's death correction not applied yet): it waits");
        Check(Deathloot.Step(true, false, false, 1) == Deathloot.Act.Wait, "not made here yet: it waits");
        Check(Deathloot.Step(true, true, false, Deathloot.WaitSeconds) == Deathloot.Act.Drop, "never died here within " + Deathloot.WaitSeconds + " s: given up");
        Check(Deathloot.Step(false, true, true, 0) == Deathloot.Act.Drop, "another area: dropped");
    }

    static void Body() {
        // ch7-curse-aura: bd46b871 dismembered on the host (bag 849d7235 with its items, the unit destroyed)
        Check(Deathloot.BodyStep(true, true, false, true, 0) == Deathloot.Act.Apply, "the host's death effect took the body apart: the dead body here is emptied and destroyed");
        Check(Deathloot.BodyStep(true, true, false, false, 2) == Deathloot.Act.Wait, "it still stands here: wait for the death");
        Check(Deathloot.BodyStep(true, true, false, false, Deathloot.WaitSeconds) == Deathloot.Act.Drop, "never died here: left alone");
        Check(Deathloot.BodyStep(false, true, false, true, 0) == Deathloot.Act.Drop, "a bag whose unit is still on the host (items dropped by an action, the unit kept): the body stays");
        Check(Deathloot.BodyStep(true, false, false, true, 0) == Deathloot.Act.Drop, "no such unit here: nothing to do");
        Check(Deathloot.BodyStep(true, true, true, true, 0) == Deathloot.Act.Drop, "already destroyed here: nothing to do");
    }
}
