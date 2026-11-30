using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>Issue #211: the "camp.units" wire format and the list a client keeps through a loading screen. No ports.</summary>
static class CampwireTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[campwire] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Wire(); Pending(); Switch(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "CAMPWIRE PASSED" : "CAMPWIRE: " + failed + " FAILED");
        return failed;
    }

    const string A = "0123456789abcdef0123456789abcdef", B = "ABCDEF0123456789abcdef0123456789";

    static Dictionary<string, string> Msg(string area, string n, string units)
    {
        var v = new Dictionary<string, string>();
        if (area != null) v["area"] = area;
        if (n != null) v["n"] = n;
        if (units != null) v["units"] = units;
        return v;
    }

    static void Wire()
    {
        var sent = new List<CampUnit> { new CampUnit("6f1c-22", A, 1.5f, -0.25f, 1234.125f), new CampUnit("unit_2", B, 0.1f, 0f, -3e-5f) };
        Dictionary<string, string> v = Campwire.Encode("Thorn_Ford", sent);
        string area, why; List<CampUnit> got;
        bool ok = Campwire.TryDecode(v, out area, out got, out why);
        Check(ok && area == "Thorn_Ford" && got.Count == 2 && got[0].Id == "6f1c-22" && got[0].Blueprint == A && got[0].X == 1.5f && got[0].Y == -0.25f && got[0].Z == 1234.125f
            && got[1].Id == "unit_2" && got[1].X == 0.1f && got[1].Z == -3e-5f, "two units come back as sent, positions exact (" + v["units"] + ")");
        Check(got.Count == 2 && got[1].Blueprint == B.ToLowerInvariant(), "a blueprint guid is read in lower case");
        Check(v["n"] == "2", "the count is sent");

        string one = "u1," + A + ",1,2,3";
        Check(Campwire.TryDecode(Msg("X", "1", one), out area, out got, out why) && got.Count == 1, "one well-formed unit is read");
        Check(!Campwire.TryDecode(null, out area, out got, out why) && got.Count == 0, "no values: refused");
        Check(!Campwire.TryDecode(Msg(null, "1", one), out area, out got, out why) && why.Contains("area"), "no area: refused (" + why + ")");
        Check(!Campwire.TryDecode(Msg("X", "1", ""), out area, out got, out why) && why.Contains("no unit"), "an empty list: refused (" + why + ")");
        Check(!Campwire.TryDecode(Msg("X", "2", one), out area, out got, out why) && why.Contains("count"), "a count that does not match: refused (" + why + ")");
        Check(!Campwire.TryDecode(Msg("X", null, one), out area, out got, out why), "no count: refused");
        Check(!Campwire.TryDecode(Msg("X", "1", "u1," + A + ",1,2"), out area, out got, out why) && why.Contains("parts"), "four parts: refused (" + why + ")");
        Check(!Campwire.TryDecode(Msg("X", "1", "u 1," + A + ",1,2,3"), out area, out got, out why) && why.Contains("unit id"), "an id with a space: refused (" + why + ")");
        Check(!Campwire.TryDecode(Msg("X", "1", "," + A + ",1,2,3"), out area, out got, out why), "an empty id: refused");
        Check(!Campwire.TryDecode(Msg("X", "1", "u1,nothex,1,2,3"), out area, out got, out why) && why.Contains("blueprint"), "a blueprint that is no guid: refused (" + why + ")");
        Check(!Campwire.TryDecode(Msg("X", "1", "u1," + A + ",1,NaN,3"), out area, out got, out why) && why.Contains("position"), "NaN as a position: refused (" + why + ")");
        Check(!Campwire.TryDecode(Msg("X", "1", "u1," + A + ",1,x,3"), out area, out got, out why), "a word as a position: refused");
        Check(!Campwire.TryDecode(Msg("X", "1", "u1," + A + ",1,1e9,3"), out area, out got, out why), "a position a million metres away: refused");
        Check(!Campwire.TryDecode(Msg("X", "2", one + ";" + one), out area, out got, out why) && why.Contains("twice") && got.Count == 0, "the same id twice: refused whole, nothing kept (" + why + ")");
        var many = new List<CampUnit>();
        for (int i = 0; i <= Campwire.MaxUnits; i++) many.Add(new CampUnit("u" + i, A, i, 0, 0));
        Check(!Campwire.TryDecode(Campwire.Encode("X", many), out area, out got, out why) && why.Contains("at most"), (Campwire.MaxUnits + 1) + " units: refused (" + why + ")");
        many.RemoveAt(0);
        Check(Campwire.TryDecode(Campwire.Encode("X", many), out area, out got, out why) && got.Count == Campwire.MaxUnits, Campwire.MaxUnits + " units: read");
        Check(Campwire.Topic == "camp.units", "the topic is camp.units");
    }

    static void Pending()
    {
        var two = new List<CampUnit> { new CampUnit("a", A, 1, 2, 3), new CampUnit("b", A, 4, 5, 6) };
        string dropped;
        var p = new CampPending();
        Check(p.Count == 0 && p.Take(true, "Camp", 0, out dropped).Count == 0 && dropped == null, "nothing kept: nothing to make, no line");

        p.Hold("Camp", two, 10);
        List<CampUnit> now = p.Take(true, "Camp", 10, out dropped);
        Check(now.Count == 2 && now[0].Id == "a" && now[1].Id == "b" && dropped == null && p.Count == 0, "in the game in the same area: both are made at once, and once only");
        Check(p.Take(true, "Camp", 11, out dropped).Count == 0 && dropped == null, "a second look makes nothing");

        p.Hold("Camp", two, 20);
        Check(p.Take(false, null, 25, out dropped).Count == 0 && dropped == null && p.Count == 2, "while loading: kept, nothing made");
        now = p.Take(true, "Camp", 40, out dropped);
        Check(now.Count == 2 && dropped == null && p.Count == 0, "back from the loading screen in the camp's area: made then");

        p.Hold("Camp", two, 50);
        now = p.Take(true, "Elsewhere", 51, out dropped);
        Check(now.Count == 0 && p.Count == 0 && dropped != null && dropped.Contains("Camp") && dropped.Contains("Elsewhere") && dropped.Contains("2 camp attacker"), "in another area: none made, one line: " + dropped);
        Check(p.Take(true, "Camp", 52, out dropped).Count == 0 && dropped == null, "dropped units are not made later");

        p.Hold("Camp", two, 100);
        Check(p.Take(false, null, 100 + CampPending.KeepSeconds - 1, out dropped).Count == 0 && dropped == null && p.Count == 2, "still loading just before the limit: kept");
        now = p.Take(true, "Camp", 100 + CampPending.KeepSeconds + 1, out dropped);
        Check(now.Count == 0 && p.Count == 0 && dropped != null && dropped.Contains("save"), "after " + (int)CampPending.KeepSeconds + " s: given up, one line: " + dropped);

        p.Hold("Camp", two, 300);
        p.Hold("Camp", new List<CampUnit> { new CampUnit("b", A, 0, 0, 0), new CampUnit("c", A, 7, 8, 9) }, 301);
        Check(p.Count == 3, "a second announcement for the same area adds new ids only");
        p.Hold("Other", new List<CampUnit> { new CampUnit("z", A, 0, 0, 0) }, 302);
        Check(p.Count == 1 && p.Area == "Other", "an announcement for another area replaces what was kept");
    }

    static void Switch()
    {
        FeatureInfo f = FeatureSwitches.Find(FeatureSwitches.CampUnits);
        Check(f != null && FeatureSwitches.CampUnits == "campunits" && !f.OptIn, "the switch 'campunits' exists and is on by default");
    }
}
