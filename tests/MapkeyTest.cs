using System;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>Thread "mapkey" (issue #214): the world map in the state check (story.map). TCP port 12938.</summary>
static class MapkeyTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[mapkey] " + what); if (!ok) failed++; }
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }

    public static int Run() {
        try { Rules(); Catch(); Flow(12938); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.MapCheck, true); FeatureSwitches.Set(FeatureSwitches.ReadyOnce, true); }
        Console.WriteLine(failed == 0 ? "MAPKEY PASSED" : "MAPKEY: " + failed + " FAILED");
        return failed;
    }

    const string G1 = "11111111aaaaaaaaaaaaaaaaaaaaaaaa", G2 = "22222222bbbbbbbbbbbbbbbbbbbbbbbb", G3 = "33333333cccccccccccccccccccccccc";
    static string[] L(params string[] s) { return s; }

    static void Rules()
    {
        string at = Mapkey.Text("Oleg Trading Post", G1, "", "", 0f, L(G1, G2), L(G1));
        Check(at.StartsWith("at:Oleg_Trading_Post#11111111|revealed:2:") && at.Contains("|opened:1:") && !at.Contains(" "), "standing at a location: its blueprint name, a part of its guid, and the two fingerprints, in one word (" + at + ")");
        Check(at == Mapkey.Text("Oleg Trading Post", G1, "", "", 0.7f, L(G2, G1, G1), L(G1)), "the order of the revealed locations and repeats do not matter; the road position does not count at a location");
        Check(at != Mapkey.Text("Oleg Trading Post", G1, "", "", 0f, L(G1, G2, G3), L(G1)), "one more revealed location changes it");
        Check(at != Mapkey.Text("Oleg Trading Post", G1, "", "", 0f, L(G1, G2), L(G1, G2)), "one more location with opened roads changes it");
        Check(at != Mapkey.Text("Thorn Ford", G2, "", "", 0f, L(G1, G2), L(G1)), "another location changes it");
        string road = Mapkey.Text("", "", "Edge 12", G3, 0.4312f, L(G1), L());
        Check(road.StartsWith("road:Edge_12#33333333@0.43|revealed:1:") && road.EndsWith("|opened:0:811c9dc5"), "on a road: the road and how far along it, to 0.01 (" + road + ")");
        Check(road == Mapkey.Text("", "", "Edge 12", G3, 0.4290f, L(G1), L()) && road != Mapkey.Text("", "", "Edge 12", G3, 0.45f, L(G1), L()), "a hair's difference along the road is the same place, two hundredths are not");
        Check(Mapkey.Text(null, null, null, null, 0f, null, null).StartsWith("nowhere|revealed:0:"), "no position and no lists: still a value");
        // #271: a party stopped part-way has no PartyPosition; the game part now passes the travel data's road and place
        string stopA = Mapkey.Text("", "", "Edge 12", G3, 0.20f, L(G1), L()), stopB = Mapkey.Text("", "", "Edge 12", G3, 0.35f, L(G1), L());
        string nowhere = Mapkey.Text("", "", "", "", 0f, L(G1), L());
        Check(stopA.StartsWith("road:Edge_12#33333333@0.20|") && stopB.StartsWith("road:Edge_12#33333333@0.35|") && !Mapkey.Same(stopA, stopB),
            "two stops on the same road at different places differ (" + stopA + " / " + stopB + ")");
        Check(Mapkey.Same(stopA, Mapkey.Text("", "", "Edge 12", G3, 0.2f, L(G1), L())) && !Mapkey.Same(stopA, nowhere) && !Mapkey.Same(stopA, Mapkey.Text("Oleg", G1, "", "", 0f, L(G1), L())),
            "the same stop is the same; a stop is neither 'nowhere' nor the place it set out from");
        Check(Mapkey.Same(at, at) && !Mapkey.Same(at, road), "two copies standing on the map: the same or not");
        Check(Mapkey.Same(Mapkey.Travelling, at) && Mapkey.Same(at, Mapkey.Travelling) && !Mapkey.Comparable(Mapkey.Travelling, at), "a travelling party is not comparable yet: no difference");
        Check(Mapkey.Same("", at) && Mapkey.Same(at, "") && Mapkey.Same("", "") && Mapkey.Same(null, at), "a copy that is not on the world map is not comparable: no difference");
        var diffs = Session.DigestDifferences(new Dictionary<string, string> { { Mapkey.Key, at } }, new Dictionary<string, string> { { Mapkey.Key, road } });
        Check(diffs.Count == 1 && diffs[0].StartsWith("story.map: host=at:"), "the state check's comparison counts it (" + string.Join("; ", diffs.ToArray()) + ")");
        Check(Session.DigestDifferences(new Dictionary<string, string> { { Mapkey.Key, Mapkey.Travelling } }, new Dictionary<string, string> { { Mapkey.Key, road } }).Count == 0
            && Session.DigestDifferences(new Dictionary<string, string> { { Mapkey.Key, "" } }, new Dictionary<string, string> { { Mapkey.Key, "" } }).Count == 0, "and does not count travelling or off the map");
        var info = FeatureSwitches.Find(FeatureSwitches.MapCheck);
        Check(info != null && info.Side == "client" && FeatureSwitches.On(FeatureSwitches.MapCheck) && !Session.IsReportOnly(Mapkey.Key), "the switch 'mapcheck' exists (client, on) and the key is counted");
        FeatureSwitches.Set(FeatureSwitches.MapCheck, false);
        Check(Session.IsReportOnly(Mapkey.Key), "switched off, story.map is report-only");
        FeatureSwitches.Set(FeatureSwitches.MapCheck, true);
    }

    /// <summary>Switch "mapcatch" (thread "catch up after time skips"): places off the map, closed locations, ReadyStale, the in-place plan.</summary>
    static void Catch()
    {
        string off = Mapkey.OffMapText(L(G1, G2), L(G1), L());
        string at = Mapkey.Text("Capital", G1, "", "", 0f, L(G1, G2), L(G1), L());
        string atFewer = Mapkey.Text("Capital", G1, "", "", 0f, L(G1), L(G1), L());
        Check(off.StartsWith("offmap|revealed:2:") && off.Contains("|closed:0:") && Mapkey.Where(off) == Mapkey.OffMap && Mapkey.Where(at) == "at:Capital#11111111", "off the map: 'offmap' and the places, closed included (" + off + ")");
        Check(Mapkey.Same(off, at) && Mapkey.Same(at, off), "off the map and on it with the same places: the same (where it stands is not judged)");
        Check(!Mapkey.Same(Mapkey.OffMapText(L(G1), L(G1), L()), at) && !Mapkey.Same(at, Mapkey.OffMapText(L(G1), L(G1), L())), "off the map with one revealed location fewer: a difference (the PC run's case, seen as \"\" before)");
        Check(!Mapkey.Same(off, Mapkey.OffMapText(L(G1, G2), L(G1), L(G2))), "a closed location only one copy has: a difference");
        Check(Mapkey.Same(at, Mapkey.Text("Capital", G1, "", "", 0f, L(G1, G2), L(G1))) && !Mapkey.Same(atFewer, Mapkey.Text("Capital", G1, "", "", 0f, L(G1, G2), L(G1))),
            "a value without the closed part (switch off on that copy) is judged on the parts both have");
        Check(Mapkey.Text("Capital", G1, "", "", 0f, L(G1, G2), L(G1)) == Mapkey.Text("Capital", G1, "", "", 0f, L(G1, G2), L(G1), null), "without closed the value is exactly as before the switch");
        Check(!Mapkey.Same(at, Mapkey.Text("Ford", G2, "", "", 0f, L(G1, G2), L(G1), L())), "two copies on the map at different places: still a difference");
        Check(Mapkey.Same("", off) && Mapkey.Same(Mapkey.Travelling, off), "an empty or travelling value is still not comparable");
        Check(Session.DigestDifferences(new Dictionary<string, string> { { Mapkey.Key, at } }, new Dictionary<string, string> { { Mapkey.Key, Mapkey.OffMapText(L(G1), L(G1), L()) } }).Count == 1,
            "the state check counts a places difference between a copy on the map and one off it");

        // the save kept ready (switch readyonce)
        Check(Mapkey.ReadyStale("", at) && Mapkey.ReadyStale(Mapkey.Travelling, at) && Mapkey.ReadyStale(at, ""), "a save made where the map could not be read is out of date once the value differs");
        Check(!Mapkey.ReadyStale("", "") && !Mapkey.ReadyStale(at, at) && !Mapkey.ReadyStale(off, at) && Mapkey.ReadyStale(atFewer, at) && !Mapkey.ReadyStale(null, ""), "the same, or the same places on and off the map: still current");
        var ready = new Dictionary<string, string> { { "area", "GlobalMapArea" }, { Mapkey.Key, "" } };
        var now = new Dictionary<string, string> { { "area", "GlobalMapArea" }, { Mapkey.Key, at } };
        Check(Session.DigestDifferences(ready, now).Count == 0, "the state check's own comparison sees no change there (why the same save went out three times)");

        // the plan for a correction in place
        var host = new Dictionary<string, string>();
        Mapkey.PutDetail(host, at, L(G2, G1), L(G1), L(G3));
        Check(host[Mapkey.DetailRevealed] == G1 + "," + G2 && host[Mapkey.DetailClosed] == G3 && host[Mapkey.DetailWhere] == at, "the host's detail: where, and the sorted lists");
        Mapkey.Plan p = Mapkey.MakePlan(host, atFewer, L(G1), L(), L());
        Check(p.Refused == null && p.Reveal.SequenceEqual(L(G2)) && p.Open.SequenceEqual(L(G1)) && p.Close.SequenceEqual(L(G3)) && p.Unclose.Count == 0, "a copy that lacks a reveal, an opened road and a closed mark takes them (" + p.Summary() + ")");
        p = Mapkey.MakePlan(host, Mapkey.OffMapText(L(G1), L(), L(G2)), L(G1), L(), L(G2));
        Check(p.Refused == null && p.Reveal.SequenceEqual(L(G2)) && p.Unclose.SequenceEqual(L(G2)), "off the map too; a location closed only here is opened again");
        p = Mapkey.MakePlan(host, Mapkey.Text("Ford", G2, "", "", 0f, L(G1), L(G1), L()), L(G1), L(G1), L());
        Check(p.Refused != null && p.Refused.Contains("stands elsewhere"), "the party elsewhere on the map: refused, the host's save moves it (" + p.Refused + ")");
        p = Mapkey.MakePlan(host, at, L(G1, G2, G3), L(G1), L(G3));
        Check(p.Refused != null && p.Refused.Contains("1 revealed location(s)"), "a location revealed only here: refused, nothing is hidden (" + p.Refused + ")");
        p = Mapkey.MakePlan(host, at, L(G1, G2), L(G1), L(G3));
        Check(p.Nothing && p.Summary().StartsWith("revealed 0"), "nothing missing: nothing to do");
        Check(Mapkey.MakePlan(new Dictionary<string, string>(), at, L(), L(), L()).Refused != null && Mapkey.MakePlan(null, at, L(), L(), L()).Refused != null, "no detail from the host: refused");
        var oldHost = new Dictionary<string, string>(host); oldHost.Remove(Mapkey.DetailClosed);
        p = Mapkey.MakePlan(oldHost, at, L(G1), L(G1), L(G2));
        Check(p.Refused == null && p.Close.Count == 0 && p.Unclose.Count == 0 && p.Reveal.SequenceEqual(L(G2)), "a host detail without closed leaves closed alone");
    }

    static void Flow(int port)
    {
        string oleg = Mapkey.Text("Oleg", G1, "", "", 0f, L(G1, G2), L(G1)), ford = Mapkey.Text("Ford", G2, "", "", 0f, L(G1, G2, G3), L(G1, G2));
        var hg = new FakeGame("mk-host"); var cg = new FakeGame("mk-c");
        var host = new Session(hg); var c = new Session(cg);
        host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
        Until(() => c.Welcomed, 20, host, c);

        // in an area: never differs
        hg.Digest[Mapkey.Key] = ""; cg.Digest[Mapkey.Key] = "";
        Fast(25, host, c);
        int loads = cg.Loads, resyncs = host.StoryResyncs;
        Check(c.LastStateCheck.StartsWith("State check: in step") && cg.Loads == loads, "in an area both have no world-map value: in step (" + c.LastStateCheck + ")");

        // both on the map at the same place
        hg.Digest[Mapkey.Key] = oleg; cg.Digest[Mapkey.Key] = oleg;
        Fast(25, host, c);
        Check(c.LastStateCheck.StartsWith("State check: in step") && cg.Loads == loads && host.StoryResyncs == resyncs, "both on the world map at the same place: in step");

        // the host travels: not comparable, no save asked mid-journey
        hg.Digest[Mapkey.Key] = Mapkey.Travelling;
        Fast(45, host, c);
        Check(c.LastStateCheck.StartsWith("State check: in step") && cg.Loads == loads && host.StoryResyncs == resyncs, "while the host's party travels nothing differs and no save is asked for (" + c.LastStateCheck + ")");

        // switched off: the host has arrived elsewhere, the hours are the same: a note only
        FeatureSwitches.Set(FeatureSwitches.MapCheck, false);
        hg.Digest[Mapkey.Key] = ford;
        Fast(45, host, c);
        Check(c.LastStateCheck.StartsWith("State check: in step") && c.LastStateNotes.Contains("story.map: host=at:Ford") && cg.Loads == loads && host.StoryResyncs == resyncs, "switch off: the other place is a note, nothing is loaded (" + c.LastStateNotes + ")");

        // switched on: the check differs on story.map although the hours are equal, and one save is loaded
        FeatureSwitches.Set(FeatureSwitches.MapCheck, true);
        Until(() => cg.Loads > loads, 90, host, c);
        Check(cg.Loads == loads + 1 && host.StoryResyncs == resyncs + 1 && cg.Logs.Any(l => l.Contains("story.map: host=at:Ford") && l.Contains("here=at:Oleg")),
            "switch on: the host stands elsewhere within the same hour: the check differs on story.map and the host's save is loaded (" + (cg.Loads - loads) + " load)");
        cg.Digest[Mapkey.Key] = ford;   // what the loaded save holds
        Fast(60, host, c);
        Check(cg.Loads == loads + 1 && host.StoryResyncs == resyncs + 1 && c.LastStateCheck.StartsWith("State check: in step"), "and once is enough: in step afterwards, no second save (" + c.LastStateCheck + ")");
        c.Stop(); host.Stop();
    }
}
