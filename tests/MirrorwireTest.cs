using System;
using System.Linq;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>Part "mirror" (issue #267): the host sends which Mirror Image images each unit has left; a joined copy removes the others. No ports.</summary>
static class MirrorwireTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[mirror] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Wire(); Host(); Client(); Remove(); Switch(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "MIRROR PASSED" : "MIRROR: " + failed + " FAILED");
        return failed;
    }

    static Dictionary<string, IList<int>> U(params object[] idImages)
    {
        var d = new Dictionary<string, IList<int>>(StringComparer.Ordinal);
        for (int i = 0; i + 1 < idImages.Length; i += 2) d[(string)idImages[i]] = (int[])idImages[i + 1];
        return d;
    }
    static string S(IEnumerable<int> l) { return string.Join(".", l.Select(i => i.ToString()).ToArray()); }

    static void Wire()
    {
        string t = MirrorWire.Encode(U("b", new[] { 4, 1, 3, 3 }, "a", new int[0], "c;x=y", new[] { 2, 99, -1 }));
        Check(t == "a=;b=1.3.4;c x y=2", "encode: units by id, image numbers sorted once, unusable ones and separators dropped (" + t + ")");
        var d = MirrorWire.Decode(t);
        Check(d != null && d.Count == 3 && d["a"].Count == 0 && S(d["b"]) == "1.3.4" && S(d["c x y"]) == "2", "decode: the reverse");
        Check(MirrorWire.Decode("").Count == 0 && MirrorWire.Decode(null).Count == 0 && MirrorWire.Decode("a=1.x") == null && MirrorWire.Decode("=1") == null && MirrorWire.Decode("a") == null && MirrorWire.Decode("a=0") == null && MirrorWire.Decode("a=17") == null,
            "decode: empty is no units; anything unreadable is null");
        var many = new Dictionary<string, IList<int>>();
        for (int i = 0; i < 100; i++) many["u" + i.ToString("000")] = new[] { 1 };
        Check(MirrorWire.Decode(MirrorWire.Encode(many)).Count == MirrorWire.MaxUnits, "encode: at most " + MirrorWire.MaxUnits + " units");
    }

    static void Host()
    {
        var h = new MirrorWire();
        var m = h.HostTick(0, U(), "area", 2);
        Check(m != null && m["u"] == "" && m["area"] == "area", "host: the first look sends, even with no unit (the client then knows the host decides)");
        Check(h.HostTick(1, U(), "area", 2) == null && h.HostTick(4.9, U(), "area", 2) == null, "host: nothing while nothing changes");
        Check(h.HostTick(4.95, U(), "area", 2, 1) != null && h.HostTick(4.96, U(), "area", 2, 1) == null, "host: N players: a newcomer at the same count is sent at once, once");
        h.Reset(); h.HostTick(0, U(), "area", 2);
        Check(h.HostTick(5.1, U(), "area", 2) != null, "host: sent again after " + MirrorWire.ResendSeconds + " s");
        Check(h.HostTick(5.2, U("x", new[] { 1, 2, 3 }), "area", 2)["u"] == "x=1.2.3" && h.HostTick(5.3, U("x", new[] { 1, 3 }), "area", 2)["u"] == "x=1.3", "host: sent at once when a unit gets images or loses one");
        Check(h.HostTick(5.4, U("x", new[] { 3, 1 }), "area", 2) == null, "host: the same images in another order are no change");
        Check(h.HostTick(5.5, U("x", new[] { 1, 3 }), "area", 3) != null && h.HostTick(5.6, U("x", new[] { 1, 3 }), "other", 3) != null && h.HostTick(5.7, U(), "other", 3) != null && h.Sent == 7,
            "host: at once on a join, an area change and a unit losing the part");
    }

    static void Client()
    {
        var h = new MirrorWire(); var c = new MirrorWire();
        Check(!c.Known && !c.Usable(0, "area"), "client: nothing before the host's first message");
        Check(!c.OnMessage(null, 0) && !c.OnMessage(new Dictionary<string, string>(), 0) && !c.OnMessage(new Dictionary<string, string> { { "u", "a=x" } }, 0) && !c.Known, "client: a message that cannot be read changes nothing");
        Check(c.OnMessage(h.HostTick(0, U("x", new[] { 2, 5 }), "area", 2), 10) && c.Known && S(c.Host["x"]) == "2.5" && c.HostArea == "area" && c.Received == 1, "client: the host's list is read");
        Check(c.Usable(15, "area") && !c.Usable(15, "other") && !c.Usable(10 + MirrorWire.FreshSeconds + 1, "area"), "client: used only while fresh and in the host's area");
        c.Reset();
        Check(!c.Known && c.Host.Count == 0, "reset: forgotten (switch off, session over)");
    }

    static void Remove()
    {
        bool fewer;
        var r = MirrorWire.ToRemove(new[] { 1, 3 }, new[] { 1, 2, 3, 4 }, new[] { 1, 2, 3, 4 }, out fewer);
        Check(S(r) == "4.2" && !fewer, "remove: the images the host no longer has, highest first (" + S(r) + ")");
        r = MirrorWire.ToRemove(new[] { 1, 2, 3, 4, 5, 6 }, new[] { 1, 2, 3 }, new[] { 1, 2, 3 }, out fewer);
        Check(r.Count == 0 && fewer, "remove: a copy that rolled fewer removes nothing and says so");
        r = MirrorWire.ToRemove(new[] { 5 }, new[] { 1, 2 }, new[] { 1, 2 }, out fewer);
        Check(S(r) == "2" && fewer, "remove: never the last shown image (that would end the buff here; the host's end comes through the buff corrections)");
        r = MirrorWire.ToRemove(new int[0], new[] { 1 }, new[] { 1 }, out fewer);
        Check(r.Count == 0 && !fewer, "remove: the host at none and one shown here: kept until the buff goes");
        r = MirrorWire.ToRemove(new[] { 1 }, new[] { 1, 2 }, new[] { 1 }, out fewer);
        Check(S(r) == "2" && !fewer, "remove: a shown image no longer counted here goes too");
        r = MirrorWire.ToRemove(new[] { 2 }, new[] { 2 }, new[] { 2, 3 }, out fewer);
        Check(S(r) == "3" && !fewer, "remove: a counted image that is not shown can go even with one shown");
        Check(MirrorWire.ToRemove(null, new[] { 1, 2 }, new[] { 1, 2 }, out fewer).Count == 0 && !fewer && MirrorWire.ToRemove(new[] { 1 }, null, null, out fewer).Count == 0 && fewer, "remove: nothing known, nothing touched");
    }

    static void Switch()
    {
        var f = FeatureSwitches.Find(FeatureSwitches.MirrorHost);
        Check(f != null && f.OptIn && FeatureSwitches.On(FeatureSwitches.MirrorHost) && f.Side == "both", "switch 'mirrorhost' exists, on both sides, and is opt-in, on by default");
    }
}
