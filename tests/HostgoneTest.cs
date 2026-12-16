using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Thread "hostgone" (full suite 2026-12-09, boss-leaves): a unit the host's game took out leaves the joined copy within seconds, and comes back with it. No ports.</summary>
static class HostgoneTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[hostgone] " + what); if (!ok) failed++; }
    static string[] A(params string[] s) { return s; }

    public static int Run() {
        try { Vanish(); NeverMatched(); MadeForHost(); Flicker(); Back(); Bounded(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "HOSTGONE PASSED" : "HOSTGONE: " + failed + " FAILED");
        return failed;
    }

    // boss-leaves: Zorek matched, then the host's snapshots (4 a second) stop listing him
    static void Vanish()
    {
        var g = new Hostgone();
        Check(g.Look(0, A("zorek", "wolf"), A("zorek", "wolf")).Count == 0, "listed by the host: nothing to do");
        var due = new List<string>();
        double t = 0.25;
        for (int i = 0; i < 3; i++, t += 0.25) due.AddRange(g.Look(t, A("wolf"), A("zorek", "wolf")));
        Check(due.Count == 0, "three snapshots without it (0.75 s) are not enough: one lost snapshot or a short gap is not a leave");
        for (; t < 1.8 && due.Count == 0; t += 0.25) due.AddRange(g.Look(t, A("wolf"), A("zorek", "wolf")));
        Check(due.Count == 1 && due[0] == "zorek" && t <= 2.0, "taken out after four snapshots and 1.5 s (" + string.Join(",", due.ToArray()) + " at " + t + " s), not the 10 s of the slow path");
        Check(g.Look(t + 0.25, A("wolf"), A("zorek", "wolf")).Count == 0, "answered once: a unit still here starts a new run of misses");
    }

    // hour-of-rage-late (PC job 2026-12-16-rerun-round11): the area's gate trigger (BrevoyBorderlandsOutdoor, SummonPoolTrigger
    // BarbarianGateDefenders) runs Spawn Nilak and, two actions later in the same list, Destroy Nilak. The host's Spawn postfix
    // named the unit in script.units before the Destroy; no snapshot of the host ever listed it. The joined copy made it under
    // the host's id (ScriptMatch Make) and kept it: "units.oneSided: host=0 here=1 (here only: Nilak)", a units resend could
    // not mend it, the host's save did. A unit made here because the host said its game had it is one the host had.
    static void MadeForHost()
    {
        var g = new Hostgone();
        g.HostSaid("nilak");
        var due = new List<string>();
        double t = 0;
        for (; t < 3 && due.Count == 0; t += 0.25) due.AddRange(g.Look(t, A("wolf"), A("nilak", "wolf")));
        Check(due.Count == 1 && due[0] == "nilak" && t <= 2.0, "a unit made here for the host, which the host's snapshots never list, is taken out within 2 s (" + string.Join(",", due.ToArray()) + " at " + t + " s)");
        var h = new Hostgone();
        h.HostSaid("dugath");
        var none = new List<string>();
        for (double u = 0; u < 3; u += 0.25) none.AddRange(h.Look(u, A("dugath", "wolf"), A("dugath", "wolf")));
        Check(none.Count == 0, "made for the host and listed by it: stays");
    }

    static void NeverMatched()
    {
        var g = new Hostgone();
        var due = new List<string>();
        for (double t = 0; t < 5; t += 0.25) due.AddRange(g.Look(t, A("wolf"), A("ghost", "wolf")));
        Check(due.Count == 0, "a unit the host never listed (this copy's own) is the slow path's, not this one's");
    }

    static void Flicker()
    {
        var g = new Hostgone();
        g.Look(0, A("zorek"), A("zorek"));
        var due = new List<string>();
        for (double t = 0.25; t < 6; t += 0.25)
            due.AddRange(g.Look(t, ((int)(t * 4)) % 4 == 0 ? A("zorek") : A(), A("zorek")));
        Check(due.Count == 0, "listed again before 1.5 s each time: the count starts over");
        var dead = new Hostgone();
        dead.Look(0, A("zorek"), A("zorek"));
        due.Clear();
        for (double t = 0.25; t < 3; t += 0.25) due.AddRange(dead.Look(t, A(), A()));
        Check(due.Count == 0, "dead or gone here too (not in this copy's living list): nothing to take out");
    }

    static void Back()
    {
        var g = new Hostgone();
        g.Look(0, A("loc-z"), A("loc-z"));
        g.TookOut("loc-z", "host-z");
        Check(g.OutNow == 1 && g.BackOnHost(A("wolf")).Count == 0, "kept out while the host does not list it");
        List<string> back = g.BackOnHost(A("wolf", "host-z"));
        Check(back.Count == 1 && back[0] == "loc-z" && g.OutNow == 0, "put back (this copy's id) when the host lists it again under its own id");
        Check(g.BackOnHost(A("host-z")).Count == 0, "answered once");
        g.TookOut("loc-y", "host-y");
        g.Reset();
        Check(g.OutNow == 0 && g.BackOnHost(A("host-y")).Count == 0, "Reset (another area) forgets");
    }

    static void Bounded()
    {
        var g = new Hostgone();
        var many = Enumerable.Range(0, Hostgone.MaxRemembered + 10).Select(i => "u" + i).ToArray();
        g.Look(0, many, many);
        Check(true, "more ids than remembered do not throw");
    }
}
