// Thread "pairclosest" (game data scan row 4, late-chapter clones): look-alike units paired closest pairs first
// (src/Pairing.cs), and ScriptMatch using it (src/Campwire.cs). No sockets.
using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

static class PairingTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[pairing] " + what); if (!ok) failed++; }

    static Pairing.Spot S(string id, string kind, float x, float z = 0) { return new Pairing.Spot(id, kind, x, 0, z); }

    static string Show(List<Pairing.Match> pairs, IList<Pairing.Spot> h, IList<Pairing.Spot> l)
    {
        return string.Join(",", pairs.Select(m => h[m.Host].Id + "=" + l[m.Local].Id).ToArray());
    }

    public static int Run()
    {
        failed = 0;

        // The crossing case: host A at 0, host B at 2; local a at 1.2 (A's twin, a little off), local b at 2.1.
        // One by one, A takes b? No: A's nearest is a (1.2) - build the case where it is not: A at 1.0, B at 2.0,
        // locals at 1.6 (B's twin, 0.4 from B, 0.6 from A) and 0.0 (A's twin, 1.0 from A).
        var host = new List<Pairing.Spot> { S("A", "clone", 1.0f), S("B", "clone", 2.0f) };
        var local = new List<Pairing.Spot> { S("a", "clone", 0.0f), S("b", "clone", 1.6f) };
        List<Pairing.Match> old = Pairing.Pair(host, local, 40f, false);
        List<Pairing.Match> best = Pairing.Pair(host, local, 40f, true);
        Check(Show(old, host, local) == "A=b,B=a", "one by one: the first host unit takes the second's twin (the old rule, kept with the switch off): " + Show(old, host, local));
        Check(Show(best, host, local) == "A=a,B=b", "closest first: each takes its own twin: " + Show(best, host, local));
        Check(Pairing.Total(best) < Pairing.Total(old), "closest first moves less in total (" + Pairing.Total(best) + " < " + Pairing.Total(old) + ")");

        // Five clones of one blueprint in a ring, each copy's a little shifted; listed in another order here.
        host = new List<Pairing.Spot>();
        local = new List<Pairing.Spot>();
        for (int i = 0; i < 5; i++)
        {
            double a = i * 2 * Math.PI / 5;
            host.Add(S("H" + i, "LanternKingClone", (float)(3 * Math.Cos(a)), (float)(3 * Math.Sin(a))));
        }
        int[] order = { 3, 0, 4, 1, 2 };
        foreach (int i in order)
        {
            double a = i * 2 * Math.PI / 5 + 0.25;   // turned a little: each local is still nearest its own host unit
            local.Add(S("L" + i, "lanternkingclone", (float)(3 * Math.Cos(a)), (float)(3 * Math.Sin(a))));
        }
        best = Pairing.Pair(host, local, 40f, true);
        Check(best.Count == 5 && best.All(m => host[m.Host].Id.Substring(1) == local[m.Local].Id.Substring(1)), "five look-alike clones in a ring: each paired with its own (kind compared without case): " + Show(best, host, local));
        Check(best.Select(m => m.Host).SequenceEqual(new[] { 0, 1, 2, 3, 4 }), "the pairs come in the host's order");

        // Kinds, radius, leftovers.
        host = new List<Pairing.Spot> { S("A", "wolf", 0), S("B", "bear", 0), S("C", "wolf", 100) };
        local = new List<Pairing.Spot> { S("x", "bear", 0.1f), S("y", "wolf", 0.2f), S("z", "wolf", 0.3f) };
        best = Pairing.Pair(host, local, 20f, true);
        Check(Show(best, host, local) == "A=y,B=x", "another kind is never paired, a unit beyond the radius is left out, a spare local unit stays unpaired: " + Show(best, host, local));
        Check(Pairing.Pair(host, new List<Pairing.Spot>(), 20f, true).Count == 0 && Pairing.Pair(null, local, 20f, true).Count == 0, "nothing to pair: no pairs");

        // Ties: equal distances keep the host's order, then the local one (both copies log the same).
        host = new List<Pairing.Spot> { S("A", "k", 0), S("B", "k", 0) };
        local = new List<Pairing.Spot> { S("a", "k", 1), S("b", "k", -1) };
        Check(Show(Pairing.Pair(host, local, 5f, true), host, local) == "A=a,B=b", "a tie: the host's first unit takes the first local unit");

        // ScriptMatch with the switch's flag: the crossing wave from a level script.
        var m1 = new ScriptMatch { Closest = false };
        var m2 = new ScriptMatch { Closest = true };
        foreach (ScriptMatch m in new[] { m1, m2 })
        {
            m.LocalMade("Area", "a", "clone", 0.0f, 0, 0, 0);
            m.LocalMade("Area", "b", "clone", 1.6f, 0, 0, 0);
            m.HostSaid("Area", new List<CampUnit> { new CampUnit { Id = "A", Blueprint = "clone", X = 1.0f }, new CampUnit { Id = "B", Blueprint = "clone", X = 2.0f } }, "Spawn", true, 0);
        }
        string dropped;
        string s1 = string.Join(",", m1.Step(true, "Area", null, 0.5, out dropped).Select(x => x.HostId + "=" + x.LocalId).ToArray());
        string s2 = string.Join(",", m2.Step(true, "Area", null, 0.5, out dropped).Select(x => x.HostId + "=" + x.LocalId).ToArray());
        Check(s1 == "A=b,B=a", "script units, switch off: crossed as before (" + s1 + ")");
        Check(s2 == "A=a,B=b" && m2.Paired == 2 && m2.Waiting == 0 && m2.LocalWaiting == 0, "script units, switch on: each its own twin, nothing left waiting (" + s2 + ")");

        // A host unit already known here is not paired, and one without a twin is still made after the grace time.
        var m3 = new ScriptMatch();
        m3.LocalMade("Area", "a", "clone", 0, 0, 0, 0);
        m3.HostSaid("Area", new List<CampUnit> { new CampUnit { Id = "K", Blueprint = "clone" }, new CampUnit { Id = "M", Blueprint = "other" } }, "Summon", true, 0);
        List<ScriptStep> st = m3.Step(true, "Area", id => id == "K", 0.5, out dropped);
        Check(st.Count == 0 && m3.Known == 1 && m3.LocalWaiting == 1 && m3.Waiting == 1, "a known host unit is dropped before pairing, so it does not take this copy's own twin");
        st = m3.Step(true, "Area", null, ScriptMatch.GraceSeconds + 0.1, out dropped);
        Check(st.Count == 1 && st[0].Kind == ScriptMatch.Make && st[0].HostId == "M", "a host unit with no twin is made after the grace time (switch on)");

        Check(FeatureSwitches.Find(FeatureSwitches.PairClosest) != null && FeatureSwitches.On(FeatureSwitches.PairClosest), "the switch pairclosest exists and is on by default");
        return failed;
    }
}
