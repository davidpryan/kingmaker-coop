using System;
using System.Linq;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>Thread "gearowner" (issue #147): gear changed on another player's character is put back, and said once. LifeRig, no ports.</summary>
static class GearownerTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[gearowner] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rules(); Flow(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.GearOwner, true); }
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
}
