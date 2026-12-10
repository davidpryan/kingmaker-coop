using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>Issue #210: the "map.encounter" wire format, the index check against this copy's encounter data, and the note kept through a loading screen. No ports.</summary>
static class EncounterwireTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[encounterwire] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Wire(); Fits(); Pending(); Switch(); HostCheck(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "ENCOUNTERWIRE PASSED" : "ENCOUNTERWIRE: " + failed + " FAILED");
        return failed;
    }

    const string E = "0123456789abcdef0123456789abcdef", P = "ABCDEF0123456789abcdef0123456789", U1 = "11111111111111111111111111111111", U2 = "22222222222222222222222222222222";

    static EncounterNote Note()
    {
        var n = new EncounterNote { Blueprint = E, EnterPoint = P, CR = 7, Avoidance = 1 };
        n.Spawns.Add(new EncounterSpawn(0, 0, U1)); n.Spawns.Add(new EncounterSpawn(0, 2, U2)); n.Spawns.Add(new EncounterSpawn(1, 0, U1));
        return n;
    }

    static bool Bad(Action<Dictionary<string, string>> change, out string why)
    {
        Dictionary<string, string> v = Encounterwire.Encode(Note());
        change(v);
        EncounterNote got;
        return !Encounterwire.TryDecode(v, out got, out why) && got.Spawns.Count == 0 && got.Blueprint == "";
    }

    static void HostCheck()
    {
        // q886 ch1-thylacine-fork: the host's encounter-check answered ok at once on the world map
        Check(Encounterwire.HostCheck(false, true, true, "GlobalMapArea", false, 0, "s").StartsWith("fail: travelling"), "host check: travelling with no fight yet is a fail, for retry");
        Check(Encounterwire.HostCheck(true, false, false, "", false, 0, "s").StartsWith("fail: still loading"), "host check: loading is a fail, for retry");
        Check(Encounterwire.HostCheck(false, false, false, "Forest", true, 0, "s").StartsWith("ok:") && Encounterwire.HostCheck(false, false, false, "Forest", false, 3, "s").StartsWith("ok:"), "host check: in an encounter, or an area with living enemies, is ok");
        Check(Encounterwire.HostCheck(false, true, false, "GlobalMapArea", false, 0, "s").StartsWith("skip:") && Encounterwire.HostCheck(false, true, false, "GlobalMapArea", false, 0, "s").Contains("world map"), "host check: stopped on the map with no fight: skip, the road had none");
        Check(Encounterwire.HostCheck(false, false, false, "OlegsTradingPost", false, 0, "s").StartsWith("skip:"), "host check: arrived in an area with no enemies: skip");
        Check(Encounterwire.HostCheck(false, true, false, "GlobalMapArea", false, 5, "s").StartsWith("skip:"), "host check: enemies counted on the world map are not a fight");
    }

    static void Wire()
    {
        Dictionary<string, string> v = Encounterwire.Encode(Note());
        EncounterNote got; string why;
        bool ok = Encounterwire.TryDecode(v, out got, out why);
        Check(ok && got.Blueprint == E && got.EnterPoint == P.ToLowerInvariant() && got.CR == 7 && got.Avoidance == 1 && got.Spawns.Count == 3
            && got.Spawns[1].Group == 0 && got.Spawns[1].Spawner == 2 && got.Spawns[1].Unit == U2 && got.Spawns[2].Group == 1 && got.Spawns[2].Unit == U1,
            "an encounter with three units in two groups comes back as sent (" + v["spawns"] + ")");
        Check(v["n"] == "3" && v["cr"] == "7" && v["avoid"] == "1" && Encounterwire.Topic == "map.encounter", "the count, challenge rating and avoidance result are sent as plain numbers");

        var none = new EncounterNote { Blueprint = E, EnterPoint = P, CR = 0, Avoidance = 0 };
        Check(Encounterwire.TryDecode(Encounterwire.Encode(none), out got, out why) && got.Spawns.Count == 0, "an encounter without units is read (the game spawns none)");

        Check(!Encounterwire.TryDecode(null, out got, out why), "no values: refused");
        Check(Bad(x => x.Remove("bp"), out why) && why.Contains("encounter"), "no encounter: refused (" + why + ")");
        Check(Bad(x => x["bp"] = "xyz", out why), "an encounter that is no guid: refused");
        Check(Bad(x => x["point"] = E + "0", out why) && why.Contains("enter point"), "an enter point that is no guid: refused (" + why + ")");
        Check(Bad(x => x["cr"] = "-1", out why) && why.Contains("challenge"), "a negative challenge rating: refused (" + why + ")");
        Check(Bad(x => x["cr"] = "61", out why) && Bad(x => x["cr"] = "seven", out why) && Bad(x => x.Remove("cr"), out why), "a challenge rating above " + Encounterwire.MaxCR + ", a word, or none: refused");
        Check(Bad(x => x["avoid"] = "3", out why) && why.Contains("avoidance"), "an avoidance result of 3: refused (" + why + ")");
        Check(Bad(x => x["n"] = "2", out why) && why.Contains("count"), "a count that does not match: refused (" + why + ")");
        Check(Bad(x => x["spawns"] = "0.0." + U1 + ";0.1", out why), "an entry of two parts: refused");
        Check(Bad(x => x["spawns"] = "0.0." + U1 + ";0.x." + U2 + ";1.0." + U1, out why) && why.Contains("entry 2"), "a spawner index that is no number: refused, naming the entry (" + why + ")");
        Check(Bad(x => x["spawns"] = "0.0." + U1 + ";0.64." + U2 + ";1.0." + U1, out why), "a spawner index of 64: refused");
        Check(Bad(x => x["spawns"] = "0.0." + U1 + ";-1.0." + U2 + ";1.0." + U1, out why), "a negative group: refused");
        Check(Bad(x => x["spawns"] = "0.0." + U1 + ";0.1.nothex;1.0." + U1, out why) && why.Contains("unit blueprint"), "a unit that is no guid: refused (" + why + ")");
        Check(Bad(x => x["spawns"] = "0.0." + U1 + ";0.0." + U2 + ";1.0." + U1, out why) && why.Contains("twice"), "the same spawner twice: refused (" + why + ")");
        var many = new EncounterNote { Blueprint = E, EnterPoint = P };
        for (int i = 0; i <= Encounterwire.MaxSpawns; i++) many.Spawns.Add(new EncounterSpawn(i / 8, i % 8, U1));
        Check(!Encounterwire.TryDecode(Encounterwire.Encode(many), out got, out why) && why.Contains("at most"), (Encounterwire.MaxSpawns + 1) + " units: refused (" + why + ")");
    }

    static void Fits()
    {
        string why;
        Check(Encounterwire.Fits(Note(), new[] { 3, 1 }, out why) && why == "", "indexes inside this copy's groups (3 and 1 spawners) fit");
        Check(!Encounterwire.Fits(Note(), new[] { 3 }, out why) && why.Contains("group 1"), "a group this copy's encounter does not have: refused (" + why + ")");
        Check(!Encounterwire.Fits(Note(), new[] { 2, 1 }, out why) && why.Contains("spawner 2"), "a spawner this copy's group does not have: refused (" + why + ")");
        Check(Encounterwire.Fits(new EncounterNote(), new int[0], out why), "no units fit any encounter");
    }

    static void Pending()
    {
        var p = new EncounterPending(); string dropped;
        Check(!p.Waiting && p.Take(true, 0, out dropped) == null && dropped == null, "nothing kept: nothing to do, no line");
        EncounterNote n = Note();
        p.Hold(n, 10);
        Check(p.Waiting && p.Take(false, 20, out dropped) == null && dropped == null && p.Waiting, "while this copy loads the note is kept");
        Check(ReferenceEquals(p.Take(true, 30, out dropped), n) && dropped == null && !p.Waiting, "back in the game: handed over once");
        Check(p.Take(true, 31, out dropped) == null && dropped == null, "and not a second time");
        p.Hold(n, 100);
        Check(p.Take(true, 100 + EncounterPending.KeepSeconds + 1, out dropped) == null && dropped != null && dropped.Contains("not entered") && !p.Waiting, "after " + (int)EncounterPending.KeepSeconds + " s it is given up with one line: " + dropped);
        p.Hold(n, 200); p.Hold(Note(), 201);
        Check(!ReferenceEquals(p.Take(true, 202, out dropped), n), "a newer note replaces the kept one");
        p.Hold(n, 300); p.Clear();
        Check(!p.Waiting, "Clear forgets it");
    }

    static void Switch()
    {
        FeatureInfo f = FeatureSwitches.Find(FeatureSwitches.EncounterFollow);
        Check(f != null && FeatureSwitches.EncounterFollow == "encounterfollow" && !f.OptIn && f.Side == "client", "the switch 'encounterfollow' exists, client side, on by default");
    }
}
