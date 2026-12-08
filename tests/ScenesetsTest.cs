using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>
/// Thread "scenesets" (blueprint scan S1, S2, S11): an area's extra scenes are the host's pick, and DLC scenes come only from
/// the DLC every copy has. No network: four fake copies load one fake area through the rule as GameBridge.Scenesets does.
/// </summary>
static class ScenesetsTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[scenesets] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Common(); Messages(); FourCopies(); Bounded(); ReloadRace();
            // Second review pass (2026-12-08): a joined copy with it off loads DLC scenes the host left out, the units-on-one-copy bug.
            Check(Array.IndexOf(FeatureSwitches.BothCopies, FeatureSwitches.SceneSets) >= 0, "scenesets must be the same on every copy (MustMatch)"); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "SCENESETS PASSED" : "SCENESETS: " + failed + " FAILED");
        return failed;
    }

    static void Common() {
        var lists = new Dictionary<int, List<string>> { { 1, new List<string> { "Arcane", "Varnhold" } }, { 2, new List<string> { "Varnhold", "Tieflings" } } };
        var c = Scenesets.CommonDlc(new[] { "Arcane", "Tieflings", "Varnhold" }, new[] { 1, 2 }, lists);
        Check(c.SequenceEqual(new[] { "Varnhold" }), "common DLC: only what the host and every joined player have (" + string.Join(",", c.ToArray()) + ")");
        c = Scenesets.CommonDlc(new[] { "Arcane" }, new[] { 1, 3 }, lists);
        Check(c.Count == 0, "a player whose list has not come counts as having no DLC");
        c = Scenesets.CommonDlc(new[] { "Arcane", "Varnhold" }, new int[0], lists);
        Check(c.Count == 2, "host alone: its own DLC");
        Check(!Scenesets.DlcAnswer("Arcane", true, new List<string> { "Varnhold" }), "DLC answer: on here but not common -> off");
        Check(Scenesets.DlcAnswer("Varnhold", true, new List<string> { "Varnhold" }), "DLC answer: on here and common -> on");
        Check(!Scenesets.DlcAnswer("Varnhold", false, new List<string> { "Varnhold" }), "DLC answer: off here stays off");
        Check(Scenesets.DlcAnswer("Arcane", true, null), "no rule (no session): own answer");
        Check(Scenesets.Fingerprint(new[] { "b", "a" }) == Scenesets.Fingerprint(new[] { "a", "b", "a" }), "fingerprint ignores order and repeats");
        Check(Scenesets.Fingerprint(new[] { "a" }) != Scenesets.Fingerprint(new[] { "b" }), "fingerprint differs for different lists");
        Check(Scenesets.Fingerprint(new string[0]).StartsWith("0:"), "fingerprint of none starts with 0:");
    }

    static void Messages() {
        var host = new Scenesets();
        var m = host.HostTick(0, "Area", new[] { "S1" }, new[] { "S2" }, new[] { "Varnhold" }, 2);
        Check(m != null && host.HostVersion == 1, "host: first tick sends, version 1");
        Check(host.HostTick(1, "Area", new[] { "S1" }, new[] { "S2" }, new[] { "Varnhold" }, 2) == null, "host: nothing new, nothing sent");
        Check(host.HostTick(2, "Area", new[] { "S1" }, new[] { "S2" }, new[] { "Varnhold" }, 3) != null && host.HostVersion == 1, "host: a player joins -> sent again, same version");
        Check(host.HostTick(2 + Scenesets.ResendSeconds, "Area", new[] { "S1" }, new[] { "S2" }, new[] { "Varnhold" }, 3) != null && host.HostVersion == 1, "host: resent after ResendSeconds, same version");
        var m2 = host.HostTick(40, "Area", new[] { "S1", "S2" }, new string[0], new[] { "Varnhold" }, 3);
        Check(m2 != null && host.HostVersion == 2, "host: a new pick -> version 2");
        Check(host.HostTick(41, null, null, null, null, 3) == null, "host: no area, nothing sent");

        var c = new Scenesets();
        Check(c.Decide("S1", false, false) == false && c.Own == 1, "joined copy before the host's list: own answer");
        Check(!c.OnMessage(new Dictionary<string, string> { { "area", "Area" } }), "a message without a version is refused");
        Check(!c.Known, "and nothing is taken from it");
        Check(c.OnMessage(m), "joined copy reads the host's list");
        Check(c.HostDlc.SequenceEqual(new[] { "Varnhold" }), "the host's common DLC list is kept for this copy's own picks");
        Check(c.Decide("S1", false, false) && c.Decide("S2", true, false) == false, "host's on and off win over this copy's own answers");
        Check(c.Changed == 2 && c.Followed == 2, "both counted as followed and changed");
        Check(c.Decide("Other", true, false) && c.Own == 2, "a scene not in the host's lists: own answer");
        Check(!c.Decide("S1", false, true) && c.KeptForDlc == 1, "host's on for a scene whose DLC this copy lacks: left out");
        Check(c.Decide("S1", true, true), "the same scene when this copy's own answer is on anyway: on");
        Check(c.Differs("Area", new[] { "S1" }, null) == null, "loaded set matches the host's: no difference");
        Check(c.Differs("Elsewhere", new[] { "X" }, null) == null, "another area: not compared");
        string d = c.Differs("Area", new[] { "S2" }, null);
        Check(d != null && d.Contains("S1") && d.Contains("S2"), "loaded set differs: both directions named (" + d + ")");
        Check(c.Differs("Area", new string[0], new HashSet<string> { "S1" }) == null, "a scene left out for a missing DLC is not a difference");
        c.Reset();
        Check(!c.Known && c.HostDlc == null && c.Followed == 0, "reset forgets the host's list");
    }

    /// <summary>One fake entry: the scene, the DLC its condition asks for (or none), and whether it needs a companion in the party.</summary>
    sealed class Entry { public string Scene, Dlc; public bool NotDlc, NeedsCompanion; }

    static readonly Entry[] Area = {
        new Entry { Scene = "Square_ScrollVendor", Dlc = "Arcane" },
        new Entry { Scene = "Square_Tieflings", Dlc = "Tieflings" },
        new Entry { Scene = "Square_NoTieflings", Dlc = "Tieflings", NotDlc = true },
        new Entry { Scene = "Square_Mimic", Dlc = "Varnhold" },
        new Entry { Scene = "Square_NokNokAlone", NeedsCompanion = false },
        new Entry { Scene = "Square_NokNokWithFriends", NeedsCompanion = true },
    };

    /// <summary>One copy's load of the fake area, as the loader asks each entry with the mod's hooks around it.</summary>
    static List<string> Load(Scenesets rule, bool client, List<string> ownDlc, List<string> common, bool companion, HashSet<string> leftOut) {
        var loaded = new List<string>();
        foreach (Entry e in Area) {
            bool askedMissing = false, own;
            if (e.Dlc != null) {
                bool raw = ownDlc.Contains(e.Dlc);
                if (!raw) askedMissing = true;
                bool answer = Scenesets.DlcAnswer(e.Dlc, raw, common);
                own = e.NotDlc ? !answer : answer;
            }
            else own = e.NeedsCompanion == companion;
            bool result = own;
            if (client && rule.Known) {
                int kept = rule.KeptForDlc;
                result = rule.Decide(e.Scene, own, askedMissing);
                if (rule.KeptForDlc != kept && leftOut != null) leftOut.Add(e.Scene);
            }
            if (result) loaded.Add(e.Scene);
        }
        return loaded;
    }

    static void FourCopies() {
        var hostDlc = new List<string> { "Arcane", "Tieflings", "Varnhold" };
        var dlc = new Dictionary<int, List<string>> {
            { 1, new List<string> { "Tieflings", "Varnhold" } },            // lacks Arcane (the scan's Capital case)
            { 2, new List<string> { "Arcane", "Tieflings", "Varnhold" } },
            { 3, new List<string> { "Arcane", "Tieflings", "Varnhold" } },
        };
        var host = new Scenesets();
        List<string> common = Scenesets.CommonDlc(hostDlc, dlc.Keys, dlc);
        List<string> hostLoaded = Load(host, false, hostDlc, common, true, null);
        Check(!hostLoaded.Contains("Square_ScrollVendor"), "host: a DLC scene one player lacks is not loaded while that player plays");
        Check(hostLoaded.Contains("Square_Tieflings") && hostLoaded.Contains("Square_Mimic"), "host: DLC scenes every copy has are loaded");
        Check(!hostLoaded.Contains("Square_NoTieflings"), "host: a 'DLC absent' scene follows the common answer too");
        var msg = host.HostTick(0, "Square", hostLoaded, Area.Select(a => a.Scene).Where(s => !hostLoaded.Contains(s)), common, 4);

        // Each joined copy: its own DLC, and a party that is a moment behind (the companion not counted yet) on copy 2.
        for (int p = 1; p <= 3; p++) {
            var rule = new Scenesets();
            rule.OnMessage(msg);
            var leftOut = new HashSet<string>();
            List<string> loaded = Load(rule, true, dlc[p], rule.HostDlc, p != 2, leftOut);
            Check(Scenesets.Fingerprint(loaded) == Scenesets.Fingerprint(hostLoaded), "copy " + p + " loads the host's scene set (" + string.Join(",", loaded.ToArray()) + ")");
            Check(rule.Differs("Square", loaded, leftOut) == null, "copy " + p + ": nothing to ask the host for");
        }

        // Without the host's list a joined copy still uses the same DLC rule once it knows the common list.
        var early = new Scenesets();
        early.OnMessage(new Dictionary<string, string> { { "area", "Elsewhere" }, { "on", "" }, { "off", "" }, { "dlc", string.Join(",", common.ToArray()) }, { "v", "1" } });
        List<string> own = Load(early, true, dlc[2], early.HostDlc, true, null);
        Check(!own.Contains("Square_ScrollVendor"), "joined copy before the host's list for this area: the common DLC rule still leaves the vendor out");

        // The host's list arrives after a stale one: a copy that lacks a DLC the host (wrongly) picked keeps it out and does not ask.
        var stale = new Scenesets();
        var all = Area.Select(a => a.Scene).ToList();
        stale.OnMessage(new Scenesets().HostTick(0, "Square", new[] { "Square_ScrollVendor" }, all.Where(s => s != "Square_ScrollVendor"), new[] { "Arcane" }, 2));
        var lo = new HashSet<string>();
        List<string> l1 = Load(stale, true, dlc[1], stale.HostDlc, true, lo);
        Check(!l1.Contains("Square_ScrollVendor") && lo.Contains("Square_ScrollVendor"), "a scene needing a DLC this copy lacks is left out even when the host has it");
        Check(stale.Differs("Square", l1, lo) == null, "and it is not a difference that asks for the host's save (which could never mend it)");
    }

    static void Bounded() {
        var c = new Scenesets();
        c.OnMessage(new Scenesets().HostTick(0, "Square", new[] { "A" }, new string[0], new string[0], 2));
        Check(c.ShouldAsk("Square"), "first difference in an area: ask for the host's save");
        Check(!c.ShouldAsk("Square"), "same area and host list: never ask again (no reload loop)");
        var h = new Scenesets();
        h.HostTick(0, "Square", new[] { "A" }, new string[0], new string[0], 2);
        c.OnMessage(h.HostTick(1, "Square", new[] { "A", "B" }, new string[0], new string[0], 2));
        Check(c.Version == 2 && c.ShouldAsk("Square"), "a new host list for the area may ask once more");
    }

    // Review H3 (2026-12-08): a story step's ReloadMechanic reloads the area on every copy on its own schedule. A joined
    // copy that reloads before the host's new list was forced to the host's old list, then asked for the host's save.
    static void ReloadRace() {
        var host = new Scenesets();
        var c = new Scenesets();
        c.OnMessage(host.HostTick(0, "Village", new[] { "Village_Before" }, new[] { "Village_After" }, new string[0], 2), 0);
        c.Entered("Village");
        // 100 s later the story step runs: this copy reloads first; its own flags now pick Village_After.
        Check(c.LocalReload("Village", 100), "a reload in the host's area with an old host list marks the list stale");
        Check(c.Decide("Village_Before", false, false) == false && c.Decide("Village_After", true, false) == true,
            "while stale the copy keeps its own picks (not the host's old list)");
        Check(c.Waiting(110), "and the comparison (and the save ask) waits for the host's new list");
        // A host list that changed for another reason before the host's own reload does not end the wait.
        c.OnMessage(host.HostTick(112, "Village", new[] { "Village_Before", "Village_Extra" }, new[] { "Village_After" }, new string[0], 2), 112);
        Check(c.Stale, "a newer list from before the host's reload (r unchanged) keeps the stale state");
        // The host reloads 20 s later (past the old 15 s settle) and sends its new list.
        host.HostReload("Village");
        c.OnMessage(host.HostTick(120, "Village", new[] { "Village_After" }, new[] { "Village_Before" }, new string[0], 2), 120);
        Check(!c.Stale && !c.Waiting(121), "the host's list after its reload ends the stale state");
        Check(c.Differs("Village", new[] { "Village_After" }, null) == null, "the copy's own picks match the host's new list: nothing to ask");
        Check(c.Decide("Village_After", false, false), "after the new list, the host's picks are followed again");

        // The host reloaded first: its list is after the reload, a reload here does not mark it stale.
        host.HostReload("Village");
        c.OnMessage(host.HostTick(121, "Village", new[] { "Village_After" }, new[] { "Village_Before" }, new string[0], 2), 121);
        Check(!c.LocalReload("Village", 122), "a host list made after the host's own reload is not stale");
        Check(!c.LocalReload("Elsewhere", 300), "a reload in another area changes nothing");

        // The host's list for the next reload never comes (lost, or the host is stuck): the wait is bounded.
        Check(c.LocalReload("Village", 300), "an old list is stale again at a later reload");
        Check(c.Waiting(300 + Scenesets.StaleWaitSeconds - 1) && !c.Waiting(300 + Scenesets.StaleWaitSeconds), "the wait is bounded");
        Check(!c.Stale && c.Decide("Village_After", false, false), "after the wait the host's list is followed again");
        ReloadLate();
    }

    /// <summary>Third review pass M2: this copy reloads more than 5 s after the host's new list came (uneven loads):
    /// the list is the host's after its reload and is followed, not taken for stale (which asked for a save after 60 s).</summary>
    static void ReloadLate() {
        var host = new Scenesets(); var c = new Scenesets();
        host.HostReload("Village"); host.HostReload("Village");   // the host reloaded twice before this copy came
        c.OnMessage(host.HostTick(0, "Village", new[] { "A" }, new[] { "B" }, new string[0], 2), 0);
        c.Entered("Village");
        host.HostReload("Village");
        c.OnMessage(host.HostTick(1, "Village", new[] { "B" }, new[] { "A" }, new string[0], 2), 1);
        Check(!c.LocalReload("Village", 9) && !c.Stale && c.Decide("B", false, false), "late: a reload 8 s after the host's new list follows that list");
        Check(c.LocalReload("Village", 30) && c.Stale, "late: the next reload here before the host's is stale again");
        var old = new Scenesets();   // a host without the count: the time rule as before
        var m = host.HostTick(40, "Village", new[] { "A" }, new[] { "B" }, new string[0], 3); m.Remove("r");
        old.OnMessage(m, 40);
        Check(!old.LocalReload("Village", 42) && old.LocalReload("Village", 60), "no count from the host: the 5 s rule as before");
    }
}
