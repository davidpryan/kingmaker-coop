using System;
using System.Linq;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>Thread "gearowner" (issue #147): gear changed on another player's character is put back, and said once. LifeRig, no ports.</summary>
static class GearownerTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[gearowner] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rules(); Flow(); AfterLoad(); WearerRules(); WearerRace(); WearerHostLater(); WearerOff(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.GearOwner, true); FeatureSwitches.Set(FeatureSwitches.Wearer, true); }
        Console.WriteLine(failed == 0 ? "GEAROWNER PASSED" : "GEAROWNER: " + failed + " FAILED");
        return failed;
    }

    static List<string> L(params string[] s) { return new List<string>(s); }

    static void Rules()
    {
        var g = new GearOwner();
        Check(!g.Undoes("u", L("sword", ""), L("", "")), "the owner's list arrives and the character does not wear it yet: the owner's change, not an undo");
        Check(!g.Undoes("u", L("sword", ""), L("sword", "")), "it matches now: settled");
        Check(g.Undoes("u", L("sword", ""), L("club", "")) && g.Undone == 1, "the same list, another item worn here: a change made on this copy is undone");
        Check(g.Undoes("u", L("sword", ""), L("", "")) && g.Undone == 2, "an item taken off here is an undo too");
        Check(!g.Undoes("u", L("axe", ""), L("sword", "")), "the owner changed the list: applying it is not an undo");
        Check(!g.Undoes("u", L("axe", ""), L("sword", "")), "still not while the new item is missing here (no unworn copy yet)");
        Check(!g.Undoes("u", L("axe", ""), L("axe", "")) && g.Undoes("u", L("axe", ""), L("sword", "")), "settled on the new list; a change here after that is an undo again");
        Check(!g.Undoes("u", L("axe", ""), L("axe", "", "")) && !g.Undoes("", L("a"), L("b")) && !g.Undoes("u", null, L("b")) && !g.Undoes("u", L("a"), null), "another slot layout, no unit, no list: nothing");
        Check(!g.Undoes("v", L("axe", ""), L("club", "")), "a character that never matched is not blamed on the player");
        g.Forget("u");
        Check(!g.Undoes("u", L("axe", ""), L("sword", "")), "forgotten (it changed hands): nothing known");

        Check(g.Due("u", 100) && !g.Due("u", 110) && g.Due("v", 110) && g.Due("u", 120.5), "one line per character in " + GearOwner.Seconds + " s");
        g.Forget();
        Check(g.Due("u", 121), "a new session: said again");
        Check(GearOwner.Line("Valerie", "Hosty") == "Valerie is Hosty's character: only they can change its equipment (the item is back in the shared inventory for them to put on)", "the line (" + GearOwner.Line("Valerie", "Hosty") + ")");
        Check(GearOwner.Line("", null).StartsWith("That character is another player's character"), "without names: stand-in words");
        Check(GearOwner.PlayerDidIt(10, 9) && GearOwner.PlayerDidIt(10, 7.5) && !GearOwner.PlayerDidIt(10, 7) && !GearOwner.PlayerDidIt(10, -100), "the player's doing only when a mouse button was released at most " + GearOwner.InputSeconds + " s before");
        Check(!GearOwner.PlayerDidIt(10, 10.5) && GearOwner.PlayerDidIt(10, 10), "a mouse release stamped after now (a clock from before a load or a new session) is not the player's doing");
        Check(FeatureSwitches.All.Any(f => f.Name == FeatureSwitches.GearOwner && f.Side == "both" && !f.OptIn) && FeatureSwitches.On(FeatureSwitches.GearOwner), "the switch 'gearowner' exists and is on by default");
    }

    static void Flow()
    {
        FeatureSwitches.Set(FeatureSwitches.GearOwner, true);
        var r = new LifeRig();
        r.H.ReadySaveMinutes = 0;
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 20);
        Check(joined, "the client joined (" + r.C.Phase + ")");
        r.H.Assign("u-amiri", r.C.LocalId);
        r.Step(3);
        Check(r.C.OwnerOf("u-amiri") == r.C.LocalId && r.C.OwnerOf("u-main") == Session.HostId, "Amiri is the client's, the Baron the host's");

        // the owner's own changes arrive: applied, nothing said
        r.HG.Worn["u-main"] = L("sword", "shield");
        r.Until(() => r.CG.Worn.ContainsKey("u-main") && r.CG.Worn["u-main"][0] == "sword", 4);
        r.Step(2);
        Check(r.CG.Worn["u-main"][0] == "sword" && r.C.GearSerial == 0 && r.C.GearUndone == 0, "the host's own change arrives on the client: applied, no line");
        r.CG.Worn["u-amiri"] = L("greataxe", "");
        r.Until(() => r.HG.Worn.ContainsKey("u-amiri") && r.HG.Worn["u-amiri"][0] == "greataxe", 4);
        r.Step(2);
        Check(r.HG.Worn["u-amiri"][0] == "greataxe" && r.H.GearSerial == 0, "the client's own change arrives on the host: applied, no line");

        // the client changes a slot of the host's character
        r.CG.Worn["u-main"] = L("club", "shield");
        r.Until(() => r.CG.Worn["u-main"][0] == "sword", 3);
        Check(r.CG.Worn["u-main"][0] == "sword" && r.HG.Worn["u-main"][0] == "sword", "the client puts a club on the host's Baron: put back within a second, the host's copy untouched");
        string want = "Baron is H's character: only they can change its equipment";
        Check(r.C.GearSerial == 1 && r.C.GearNotice.StartsWith(want) && r.C.GearSeconds < 1.5 && r.H.GearSerial == 0, "one notice on the client, naming the owner (" + r.C.GearNotice + ")");
        Check(r.CG.Logs.Count(l => l.StartsWith("Co-op: " + want)) == 1, "logged once");
        r.Step(2);
        r.CG.Worn["u-main"] = L("", "shield");
        r.Until(() => r.CG.Worn["u-main"][0] == "sword", 3);
        Check(r.CG.Worn["u-main"][0] == "sword" && r.C.GearSerial == 1 && r.C.GearUndone == 2, "a second try within " + GearOwner.Seconds + " s: put back, no second notice");
        r.Step(GearOwner.Seconds);
        r.CG.Worn["u-main"] = L("club", "shield");
        r.Until(() => r.CG.Worn["u-main"][0] == "sword", 3);
        Check(r.C.GearSerial == 2, "after " + GearOwner.Seconds + " s it is said again");

        // the host changes a slot of the client's character: the same on the host's copy
        r.HG.Worn["u-amiri"] = L("", "");
        r.Until(() => r.HG.Worn["u-amiri"][0] == "greataxe", 3);
        Check(r.HG.Worn["u-amiri"][0] == "greataxe" && r.H.GearSerial == 1 && r.H.GearNotice.StartsWith("Amiri is C's character"), "the host takes the client's Amiri's axe off: put back, the host is told (" + r.H.GearNotice + ")");

        // the owner changes at the moment the other copy differs: the owner's change, no notice
        r.Step(GearOwner.Seconds + 1);
        int before = r.C.GearSerial;
        r.HG.Worn["u-main"] = L("spear", "");
        r.Until(() => r.CG.Worn["u-main"][0] == "spear", 4);
        r.Step(2);
        Check(r.CG.Worn["u-main"][0] == "spear" && r.C.GearSerial == before, "the owner's next change: applied, no notice");

        // switched off: put back, nothing said
        FeatureSwitches.Set(FeatureSwitches.GearOwner, false);
        r.CG.Worn["u-main"] = L("club", "");
        r.Until(() => r.CG.Worn["u-main"][0] == "spear", 3);
        Check(r.CG.Worn["u-main"][0] == "spear" && r.C.GearSerial == before, "switched off: still put back, nothing said");
        FeatureSwitches.Set(FeatureSwitches.GearOwner, true);

        // handed over: the new owner's changes are its own
        r.H.Assign("u-main", r.C.LocalId);
        r.Step(3);
        r.CG.Worn["u-main"] = L("club", "");
        r.Until(() => r.HG.Worn["u-main"][0] == "club", 4);
        r.Step(2);
        Check(r.CG.Worn["u-main"][0] == "club" && r.HG.Worn["u-main"][0] == "club" && r.C.GearSerial == before, "after a hand-over the new owner's change stays and reaches the host, no notice");
        r.Stop();
    }
    static Dictionary<string, List<string>> D(params object[] kv)
    {
        var d = new Dictionary<string, List<string>>();
        for (int i = 0; i < kv.Length; i += 2) d[(string)kv[i]] = (List<string>)kv[i + 1];
        return d;
    }
    static Dictionary<string, int> N(params object[] kv)
    {
        var d = new Dictionary<string, int>();
        for (int i = 0; i < kv.Length; i += 2) d[(string)kv[i]] = (int)kv[i + 1];
        return d;
    }
    static string S(List<Wearer.Pick> picks) { return string.Join(" ", picks.Select(p => p.ToString()).ToArray()); }

    /// <summary>#382: the game-free rule (who keeps a contested item).</summary>
    /// <summary>Full suite 2026-12-09 (gear-owner "put back 0"): after the client loads the host's save it still puts back
    /// a change to the host's character (the host sends its lists again when the client is back in the game).</summary>
    static void AfterLoad()
    {
        FeatureSwitches.Set(FeatureSwitches.GearOwner, true);
        var r = new LifeRig();
        r.H.ReadySaveMinutes = 0;
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 20);
        Check(joined, "after a load: the client joined (" + r.C.Phase + ")");
        r.HG.Worn["u-main"] = L("sword", "shield");
        r.Until(() => r.CG.Worn.ContainsKey("u-main") && r.CG.Worn["u-main"][0] == "sword", 4);
        r.Step(2);
        int loaded = r.H.LoadedArrivals;
        r.C.SendResync(byHand: true);   // straight to the save (RequestResync tries a live catch-up first)
        bool back = r.Until(() => r.H.LoadedArrivals > loaded && r.C.Phase == SessionPhase.InStep, 90);
        Check(back && r.CG.Logs.Any(l => l.StartsWith("Host's save received")), "after a load: the client loaded the host's save (" + r.C.Phase + ")");
        r.Step(3);
        int undone = r.C.GearUndone;
        r.CG.Worn["u-main"] = L("club", "shield");
        bool putBack = r.Until(() => r.CG.Worn["u-main"][0] == "sword", 5);
        Check(putBack && r.C.GearUndone == undone + 1, "after a load: the client's change to the host's Baron is put back (put back " + (r.C.GearUndone - undone) + ", resends on the host " + r.H.EquipResends + ")");
        r.Stop();
    }

    static void WearerRules()
    {
        // the host: the owner's new list against what the host gives the others
        var c = Wearer.Contested("a", L("ring", "sword"), D("b", L("ring", "")), N("ring", 1, "sword", 1));
        Check(S(c) == "a#0=ring>b", "one ring, already on b: a's ring slot is refused, its sword is not (" + S(c) + ")");
        Check(Wearer.Contested("a", L("ring", ""), D("b", L("ring", "")), N("ring", 2)).Count == 0, "two rings, one on b: a may have the other");
        Check(Wearer.Contested("a", L("ring", ""), D("b", L("", "")), N("ring", 0)).Count == 0, "the host has no ring at all (not arrived yet): not refused, left to the inventory sync as before");
        Check(Wearer.Contested("a", L("ring", ""), D("a", L("ring", ""), "b", L("", "")), N("ring", 1)).Count == 0, "a moves its own ring: its own list does not count against it");
        c = Wearer.Contested("a", L("ring", "ring"), D("b", L("ring", "")), N("ring", 2));
        Check(S(c) == "a#1=ring>b", "two rings, b holds one, a wants two: the first kept, the second refused (" + S(c) + ")");
        c = Wearer.Contested("a", L("ring", ""), D("c", L("ring", ""), "b", L("ring", "")), N("ring", 2));
        Check(S(c) == "a#0=ring>b", "both copies held by others: refused, naming the first holder by id (" + S(c) + ")");
        Check(Wearer.Contested("a", null, D(), N()).Count == 0 && Wearer.Contested("a", L("ring"), null, N()).Count == 0 && Wearer.Contested("a", L("", ""), D("b", L("", "")), null).Count == 0, "no list, no others, nothing worn: nothing");

        // every copy: this player's own character gives up an item another's list needs
        var y = Wearer.Yield(new[] { "mine" }, D("mine", L("ring", ""), "other", L("", "")), D("other", L("ring", "")), N("ring", 1));
        Check(S(y) == "mine#0=ring>other", "one ring on mine, the other's list wants it and none is free: mine gives it up (" + S(y) + ")");
        Check(Wearer.Yield(new[] { "mine" }, D("mine", L("ring", ""), "other", L("", "")), D("other", L("ring", "")), N("ring", 2)).Count == 0, "a second ring is free: nothing to give up (the other gets that one)");
        Check(Wearer.Yield(new[] { "mine" }, D("mine", L("ring", ""), "other", L("", "ring")), D("other", L("ring", "")), N("ring", 2)).Count == 0, "the other moves its own ring from slot 1 to slot 0: that copy frees up, nothing taken from mine");
        Check(Wearer.Yield(new[] { "mine" }, D("mine", L("", ""), "other", L("", "")), D("other", L("ring", "")), N("ring", 0)).Count == 0, "the ring is missing here and mine does not wear one: nothing");
        Check(Wearer.Yield(new[] { "mine" }, D("mine", L("ring", ""), "other", L("ring", "")), D("other", L("ring", "")), N("ring", 2)).Count == 0, "the other already wears its ring here: no demand");
        Check(Wearer.Yield(new[] { "mine", "other" }, D("mine", L("ring", ""), "other", L("", "")), D("other", L("ring", "")), N("ring", 1)).Count == 0, "a claim for one of mine (stale) is not counted");
        Check(Wearer.Yield(new[] { "mine" }, D("mine", L("ring", ""), "other", L("", "", "")), D("other", L("ring", "")), N("ring", 1)).Count == 0, "another slot layout: left alone (the save settles it)");
        y = Wearer.Yield(new[] { "m2", "m1" }, D("m1", L("ring", "ring"), "m2", L("ring", ""), "o", L("", "")), D("o", L("ring", "ring")), N("ring", 3));
        Check(S(y) == "m1#1=ring>o m1#0=ring>o", "two short: taken from mine in id order, last slot first (" + S(y) + ")");
        Check(Wearer.Yield(null, D(), D(), N()).Count == 0 && Wearer.Yield(new[] { "m" }, D(), D(), null).Count == 0, "nothing known: nothing");

        var w = Wearer.Without(L("ring", "sword", "ring"), new[] { new Wearer.Pick { Slot = 2, Item = "ring" }, new Wearer.Pick { Slot = 1, Item = "ring" }, new Wearer.Pick { Slot = 9, Item = "ring" } });
        Check(string.Join("|", w.ToArray()) == "ring|sword|", "Without empties only slots that still hold the item (" + string.Join("|", w.ToArray()) + ")");
        Check(Wearer.RefusedLine("Amiri", "Baron") == "Amiri cannot wear that item: the host's game already has it on Baron (it was taken off and is back in the shared inventory)", "the refusal line");
        Check(Wearer.YieldLine(null, null).StartsWith("Your character took off an item that another character wears"), "the yield line without names");
        Check(FeatureSwitches.All.Any(f => f.Name == FeatureSwitches.Wearer && f.Side == "both" && !f.OptIn) && FeatureSwitches.On(FeatureSwitches.Wearer), "the switch 'wearer' exists and is on by default");
    }

    static LifeRig WearerRig()
    {
        var r = new LifeRig();
        r.H.ReadySaveMinutes = 0;
        r.HG.EquipNeedsCopy = r.CG.EquipNeedsCopy = true;
        r.HG.Inv.Items["ring"] = 1; r.CG.Inv.Items["ring"] = 1;
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 20);
        r.H.Assign("u-amiri", r.C.LocalId);
        r.Step(3);
        Check(joined && r.C.OwnerOf("u-amiri") == r.C.LocalId, "wearer: the client joined and has Amiri");
        return r;
    }

    static string W(LifeGame g, string unit) { return g.Worn.ContainsKey(unit) ? g.Worn[unit][0] : ""; }

    /// <summary>The race of #382: both players put the one ring on their own character in the same moment.</summary>
    static void WearerRace()
    {
        FeatureSwitches.Set(FeatureSwitches.Wearer, true);
        var r = WearerRig();
        r.HG.Worn["u-main"] = L("ring", "");
        r.CG.Worn["u-amiri"] = L("ring", "");
        r.Step(8);
        Check(W(r.HG, "u-main") == "ring" && W(r.CG, "u-main") == "ring", "the host's Baron wears the ring on both copies (host " + W(r.HG, "u-main") + ", client " + W(r.CG, "u-main") + ")");
        Check(W(r.HG, "u-amiri") == "" && W(r.CG, "u-amiri") == "", "the client's Amiri wears it on neither (host '" + W(r.HG, "u-amiri") + "', client '" + W(r.CG, "u-amiri") + "')");
        Check(r.H.WearerRefusals == 1 && r.C.WearerYields >= 1, "the host refused Amiri's ring once, the client took it off (refusals " + r.H.WearerRefusals + ", yields " + r.C.WearerYields + ")");
        Check(r.C.LastRefusal.StartsWith("Amiri cannot wear that item: the host's game already has it on Baron"), "the client's player is told (" + r.C.LastRefusal + ")");
        Check(r.H.WearerYields == 0 && r.C.WearerSplit == "" && r.H.WearerSplit == "", "the host's Baron kept it; no split left on either copy");
        r.Step(10);
        Check(W(r.HG, "u-main") == "ring" && W(r.CG, "u-main") == "ring" && W(r.CG, "u-amiri") == "" && r.H.WearerRefusals == 1, "still settled 10 s later (no back and forth)");
        // the ring comes free: the client may put it on Amiri now
        r.HG.Worn["u-main"] = L("", "");
        r.Until(() => W(r.CG, "u-main") == "", 4);
        r.Step(1);
        r.CG.Worn["u-amiri"] = L("ring", "");
        r.Until(() => W(r.HG, "u-amiri") == "ring", 4);
        r.Step(3);
        Check(W(r.HG, "u-amiri") == "ring" && W(r.CG, "u-amiri") == "ring" && r.H.WearerRefusals == 1, "after the Baron takes it off, Amiri's ring is accepted on the host");
        r.Stop();
    }

    /// <summary>The host's own player puts the ring on after the host accepted Amiri's (in the second before it was applied).</summary>
    static void WearerHostLater()
    {
        FeatureSwitches.Set(FeatureSwitches.Wearer, true);
        var r = WearerRig();
        r.HG.EquipHeld = true;   // the host's copy applies nothing until its player has grabbed the ring
        r.CG.Worn["u-amiri"] = L("ring", "");
        r.Until(() => r.HG.Logs.Any(l => l.StartsWith("Equipment from C for u-amiri: 1")), 4);
        Check(r.H.WearerRefusals == 0 && W(r.HG, "u-amiri") == "", "Amiri's list is accepted (the ring is free on the host), not applied yet");
        r.HG.Worn["u-main"] = L("ring", ""); r.HG.EquipHeld = false;   // the host's player grabs the ring before that
        r.Step(8);
        Check(W(r.HG, "u-amiri") == "ring" && W(r.HG, "u-main") == "", "the host's Baron, the later wearer, gave it up and Amiri wears it on the host (Baron '" + W(r.HG, "u-main") + "', Amiri '" + W(r.HG, "u-amiri") + "')");
        Check(W(r.CG, "u-amiri") == "ring" && W(r.CG, "u-main") == "", "the client's copy agrees and its Amiri kept it (the host's correction came within the client's grace)");
        Check(r.H.WearerYields == 1 && r.C.WearerYields == 0 && r.H.GearNotice.StartsWith("Baron took off an item that Amiri wears"), "one yield, on the host, said there (" + r.H.GearNotice + ")");
        r.Stop();
    }

    /// <summary>Switched off: the split of #382 stays (each copy keeps its own wearer).</summary>
    static void WearerOff()
    {
        FeatureSwitches.Set(FeatureSwitches.Wearer, false);
        var r = WearerRig();
        r.HG.Worn["u-main"] = L("ring", "");
        r.CG.Worn["u-amiri"] = L("ring", "");
        r.Step(10);
        Check(W(r.HG, "u-main") == "ring" && W(r.HG, "u-amiri") == "" && W(r.CG, "u-amiri") == "ring" && W(r.CG, "u-main") == "", "switched off: each copy keeps its own wearer (the old split)");
        Check(r.H.WearerRefusals == 0 && r.C.WearerYields == 0 && r.H.WearerYields == 0, "switched off: nothing refused or taken off");
        FeatureSwitches.Set(FeatureSwitches.Wearer, true);
        r.Step(8);
        Check(W(r.CG, "u-amiri") == "" && W(r.CG, "u-main") == "ring" && r.C.WearerYields == 1, "switched on again: the client's split is seen and its Amiri gives the ring up after the grace (" + r.C.WearerYields + ")");
        r.Stop();
    }
}
