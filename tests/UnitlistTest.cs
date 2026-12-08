using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>#266 (and #216 later): the host's list of unit ids, game-free. No ports.</summary>
static class UnitlistTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[unitlist] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rules(); Host(); Client(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "UNITLIST PASSED" : "UNITLIST: " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        Check(HostUnitList.Encode(new[] { "b", "a", "b", "", null, "x,y" }) == "a,b", "encode: sorted, no duplicates, no empty ids, no ids with a comma");
        Check(HostUnitList.Encode(null) == "" && HostUnitList.Decode("").Count == 0 && HostUnitList.Decode(null).Count == 0, "the empty list both ways");
        var many = Enumerable.Range(0, 100).Select(i => "u" + i.ToString("000")).ToList();
        string enc = HostUnitList.Encode(many);
        Check(enc.Split(',').Length == HostUnitList.Cap && enc.StartsWith("u000,") && HostUnitList.Decode(enc).Count == HostUnitList.Cap, "at most " + HostUnitList.Cap + " ids, the same ones every time");
        Check(HostUnitList.Decode(" a , b,,a ").SetEquals(new[] { "a", "b" }), "decode trims and drops empty parts");
        List<string> add, remove;
        HostUnitList.Diff(new[] { "a", "b", "z" }, new[] { "b", "c" }, new[] { "a", "b", "c" }, out add, out remove);
        Check(string.Join(",", add.ToArray()) == "a" && string.Join(",", remove.ToArray()) == "c", "diff: a to add, c to remove, z unknown here is left out (" + string.Join(",", add.ToArray()) + " / " + string.Join(",", remove.ToArray()) + ")");
        HostUnitList.Diff(new[] { "a" }, new[] { "a" }, null, out add, out remove);
        Check(add.Count == 0 && remove.Count == 0, "the same set: nothing to change");
        HostUnitList.Diff(new string[0], new[] { "q" }, null, out add, out remove);
        Check(add.Count == 0 && remove.Count == 1, "an empty host list removes what is set here");
    }

    static void Host()
    {
        var h = new HostUnitList(0.5);
        Check(h.HostTick(0, new[] { "a" }, "Oleg", 1) == null, "host alone: nothing sent");
        var m = h.HostTick(0.1, new[] { "a" }, "Oleg", 2);
        Check(m != null && m["ids"] == "a" && m["area"] == "Oleg" && m["n"] == "1", "a player joined: sent at once");
        Check(h.HostTick(0.2, new[] { "a" }, "Oleg", 2) == null, "nothing new within the interval: nothing sent");
        Check(h.HostTick(0.3, new[] { "a", "b" }, "Oleg", 2) != null, "the list changed: sent at once");
        Check(h.HostTick(0.4, new[] { "b", "a" }, "Oleg", 2) == null, "the same list in another order is no change");
        Check(h.HostTick(0.5, new[] { "a", "b" }, "Ford", 2) != null, "another area: sent at once");
        Check(h.HostTick(0.6, new[] { "a", "b" }, "Ford", 3) != null, "another player joined: sent at once");
        Check(h.HostTick(1.2, new[] { "a", "b" }, "Ford", 3) != null && h.Sent == 5, "the interval passed: sent again (" + h.Sent + " in all)");
        Check(h.HostTick(1.3, new string[0], "Ford", 3)["ids"] == "", "an empty list is sent too (everyone stood up)");
        {   // N players: one leaves and another joins between two ticks, so the count stays the same
            var n = new HostUnitList(1.0);
            n.HostTick(0, new[] { "a" }, "Oleg", 3, 2);
            Check(n.HostTick(0.1, new[] { "a" }, "Oleg", 3, 2) == null, "N players: same count, nobody new: not sent within the interval");
            Check(n.HostTick(0.2, new[] { "a" }, "Oleg", 3, 3) != null, "N players: a leave and a join between two ticks (same count) is a join: sent at once");
        }
    }

    static void Client()
    {
        var c = new HostUnitList(0.5);
        Check(!c.Usable(0, "Oleg"), "client: nothing to act on before the first list");
        Check(!c.OnMessage(new Dictionary<string, string>(), 1) && !c.Known, "a message without ids is ignored");
        Check(c.OnMessage(new Dictionary<string, string> { { "ids", "a,b" }, { "area", "Oleg" } }, 1) && c.Ids.SetEquals(new[] { "a", "b" }) && c.Received == 1, "a list is taken");
        Check(c.Usable(2, "Oleg") && !c.Usable(2, "Ford"), "acted on only in the host's area");
        Check(!c.Usable(1 + HostUnitList.StaleSeconds + 0.1, "Oleg"), "a list older than " + HostUnitList.StaleSeconds + " s is not acted on");
        c.Reset();
        Check(!c.Known && c.Ids.Count == 0 && c.Received == 0, "reset forgets the list");
    }
}
