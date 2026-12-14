using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>
/// src/Geargone.cs: the host's game took an item out of a slot of a character another player owns (2026-12-13 nightly,
/// vendor-buyback: the host sold the ranger's LightShield and the joined copy kept it on). Rules, then a host and three
/// joined players on the in-memory hub.
/// </summary>
static class GeargoneTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[geargone] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        try { Rules(); Table(); Wiring(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.Wearer, true); }
        Console.WriteLine(failed == 0 ? "GEARGONE PASSED" : "GEARGONE " + failed + " FAILED");
        return failed;
    }

    static List<string> L(params string[] s) { return new List<string>(s); }
    static Dictionary<string, int> N(params object[] kv) { var d = new Dictionary<string, int>(); for (int i = 0; i < kv.Length; i += 2) d[(string)kv[i]] = (int)kv[i + 1]; return d; }
    static string S(IEnumerable<Wearer.Pick> picks) { return string.Join(" ", picks.Select(p => p.UnitId + "#" + p.Slot + "=" + p.Item).ToArray()); }

    static void Rules()
    {
        var g = new Geargone();
        var lists = new Dictionary<string, List<string>> { { "a", L("shield", "ring") } };
        Check(g.Look(lists, N("shield", 1, "ring", 1)).Count == 0, "the host has both items: nothing gone");
        var gone = g.Look(lists, N("ring", 1));
        Check(gone.Count == 1 && S(gone["a"]) == "a#0=shield", "the shield had a copy and has none now: gone (" + (gone.ContainsKey("a") ? S(gone["a"]) : "none") + ")");
        Check(g.PendingUnits == 1 && g.Due(0).SequenceEqual(new[] { "a" }), "pending, and due at once");
        g.Sent("a", 0);
        Check(g.Due(5).Count == 0 && g.Due(Geargone.ResendSeconds).SequenceEqual(new[] { "a" }), "due again after " + Geargone.ResendSeconds + " s");
        Check(g.Look(lists, N("ring", 1)).Count == 0, "gone once: not reported twice");
        Check(S(g.OnOwnerList("a", L("shield", "ring"), N("ring", 1))) == "a#0=shield", "the owner's list still names it: refused again");
        Check(g.OnOwnerList("a", L("", "ring"), N("ring", 1)).Count == 0 && g.PendingUnits == 0, "the owner's list without it: forgotten");

        var h = new Geargone();
        var l2 = new Dictionary<string, List<string>> { { "b", L("crown", "") } };
        Check(h.Look(l2, N()).Count == 0, "an item the host never had (the owner's pick-up still on its way): left alone");
        Check(h.Look(l2, N("crown", 1)).Count == 0 && h.Look(l2, N()).Count == 1, "once the host had it, losing it is gone");
        h.Look(new Dictionary<string, List<string>>(), N());
        Check(h.PendingUnits == 0, "a character no longer in the lists is forgotten (tables stay party-sized)");

        var k = new Geargone();
        var l3 = new Dictionary<string, List<string>> { { "c", L("shield", "") } };
        k.Look(l3, N("shield", 1)); k.Look(l3, N());
        Check(k.OnOwnerList("c", L("shield", ""), N("shield", 1)).Count == 0 && k.PendingUnits == 0, "the host has a copy again (bought back): forgotten, not refused");

        Check(S(Geargone.GoneHere("u", L("shield", "ring", ""), N("ring", 1), null)) == "u#0=shield", "after a catch-up: the worn item the host has none of");
        Check(Geargone.GoneHere("u", L("crown", ""), N(), new[] { "crown" }).Count == 0, "after a catch-up: an item kept for a pick-up is left");
        Check(Geargone.GoneHere("u", null, N(), null).Count == 0 && Geargone.GoneHere("u", L("x"), null, null).Count == 0, "nothing known: nothing");
        Check(Geargone.Line("Amiri").StartsWith("Amiri took off an item the host's game no longer has"), "the owner's line");
    }

    static void Table()
    {
        FeatureSwitches.Set(FeatureSwitches.Wearer, true);
        var hg = new FakeGame("gg-host") { EquipNeedsCopy = true };
        hg.Inv.Items["shield"] = 1; hg.Inv.Items["ring"] = 1;
        var host = new Session(hg) { ReadySaveMinutes = 0, AutoSendSaves = false };
        var hub = new PartyHub();
        host.StartHost(hub, "H", "hosting");
        var all = new List<Session> { host };
        var gs = new List<FakeGame>();
        var cs = new List<Session>();
        for (int i = 0; i < 3; i++)
        {
            var g = new FakeGame("gg-c" + i) { EquipNeedsCopy = true };
            g.Inv.Items["shield"] = 1; g.Inv.Items["ring"] = 1;
            var s = new Session(g) { AutoLoadSaves = false };
            s.Join(hub.Connect(), "P" + (i + 2), "joining");
            all.Add(s); cs.Add(s); gs.Add(g);
        }
        Action<double> step = sec => { for (double e = 0; e < sec; e += 0.05) foreach (Session s in all) s.Update(0.05f); };
        for (double e = 0; e < 20 && !cs.All(s => s.Welcomed); e += 0.25) step(0.25);
        string[] units = { "u-amiri", "u-linzi", "u-valerie" };
        for (int i = 0; i < 3; i++) host.Assign(units[i], cs[i].LocalId);
        step(4);
        Check(cs.All(s => s.Welcomed) && cs[0].OwnerOf("u-amiri") == cs[0].LocalId && cs[2].OwnerOf("u-valerie") == cs[2].LocalId, "three joined players, each with a character");

        // The second player's Amiri puts the shield on; every copy follows.
        gs[0].Worn["u-amiri"] = L("shield", "");
        step(4);
        Func<FakeGame, string> amiri = g => g.Worn.ContainsKey("u-amiri") ? g.Worn["u-amiri"][0] : "";
        Check(amiri(hg) == "shield" && amiri(gs[1]) == "shield" && amiri(gs[2]) == "shield", "Amiri wears the shield on the host and on the other joined copies");

        // The host's game sells it (the deal takes it out of Amiri's slot and out of the inventory).
        hg.Worn["u-amiri"] = L("", ""); hg.Inv.Items.Remove("shield");
        step(5);
        Check(amiri(gs[0]) == "" && !gs[0].Inv.Items.ContainsKey("shield"), "the owner's copy took the shield off and it left the inventory there too (worn '" + amiri(gs[0]) + "', count " + (gs[0].Inv.Items.ContainsKey("shield") ? gs[0].Inv.Items["shield"] : 0) + ")");
        Check(amiri(hg) == "" && amiri(gs[1]) == "" && amiri(gs[2]) == "", "no copy has it on Amiri (host '" + amiri(hg) + "', P3 '" + amiri(gs[1]) + "', P4 '" + amiri(gs[2]) + "')");
        Check(host.GearGoneSeen == 1 && cs[0].GearGoneTakenOff == 1 && cs[1].GearGoneTakenOff == 0 && cs[2].GearGoneTakenOff == 0, "one slot seen gone on the host, taken off on the owner's copy only (seen " + host.GearGoneSeen + ", taken off " + cs[0].GearGoneTakenOff + ")");
        Check(gs[0].Logs.Any(l => l.Contains("Amiri took off an item the host's game no longer has")), "the owner's copy says why");
        int sent = host.GearGoneSent;
        step(25);
        Check(host.GearGoneSent == sent && host.GearGoneSeen == 1 && amiri(gs[0]) == "", "settled: no further messages and no back and forth (" + host.GearGoneSent + " sent)");

        // A lost "take it off": the owner's copy cannot apply it the first time; the host tells it again.
        gs[2].Worn["u-valerie"] = L("ring", "");
        step(4);
        Func<FakeGame, string> val = g => g.Worn.ContainsKey("u-valerie") ? g.Worn["u-valerie"][0] : "";
        Check(val(hg) == "ring" && val(gs[0]) == "ring", "Valerie wears the ring everywhere");
        gs[2].EquipHeld = true;
        hg.Worn["u-valerie"] = L("", ""); hg.Inv.Items.Remove("ring");
        step(3);
        Check(val(gs[2]) == "ring" && cs[2].GearGoneTakenOff == 0, "first message not applied on the owner's copy (still worn)");
        gs[2].EquipHeld = false;
        step(Geargone.ResendSeconds + 2);
        Check(val(gs[2]) == "" && cs[2].GearGoneTakenOff == 1 && host.GearGoneSent >= sent + 2, "the host told the owner again and the ring came off (" + host.GearGoneSent + " sent)");

        // An item the host never had (an owner's pick-up on its way) is not taken off by this rule.
        int seen = host.GearGoneSeen;
        gs[1].Inv.Items["crown"] = 1; gs[1].Worn["u-linzi"] = L("crown", "");
        step(1.5);
        Check(host.GearGoneSeen == seen, "an item the host never had is not called gone");
        foreach (Session s in all) s.Stop();

        // Switched off: the old split stays.
        FeatureSwitches.Set(FeatureSwitches.Wearer, false);
        var hg2 = new FakeGame("gg-host2") { EquipNeedsCopy = true }; hg2.Inv.Items["shield"] = 1;
        var h2 = new Session(hg2) { ReadySaveMinutes = 0, AutoSendSaves = false };
        var hub2 = new PartyHub(); h2.StartHost(hub2, "H", "hosting");
        var g2 = new FakeGame("gg-c2") { EquipNeedsCopy = true }; g2.Inv.Items["shield"] = 1;
        var c2 = new Session(g2) { AutoLoadSaves = false }; c2.Join(hub2.Connect(), "P2", "joining");
        Action<double> step2 = sec => { for (double e = 0; e < sec; e += 0.05) { h2.Update(0.05f); c2.Update(0.05f); } };
        for (double e = 0; e < 20 && !c2.Welcomed; e += 0.25) step2(0.25);
        h2.Assign("u-amiri", c2.LocalId); step2(3);
        g2.Worn["u-amiri"] = L("shield", ""); step2(4);
        hg2.Worn["u-amiri"] = L("", ""); hg2.Inv.Items.Remove("shield"); step2(6);
        Check(h2.GearGoneSeen == 0 && c2.GearGoneTakenOff == 0 && amiri(g2) == "shield", "switch 'wearer' off: the owner's copy keeps it (the old behaviour)");
        h2.Stop(); c2.Stop();
        FeatureSwitches.Set(FeatureSwitches.Wearer, true);
    }

    static void Wiring()
    {
        string recover = File.ReadAllText(Path.Combine("src", Path.Combine("Game", "GameBridge.Recover.cs")));
        Check(recover.Contains("Session.GearGoneAfterCatchUp(") && recover.Contains("Session.NoteGearGoneTakenOff("), "a catch-up takes off this player's own item the host has none of (GameBridge.Recover.cs)");
    }
}
