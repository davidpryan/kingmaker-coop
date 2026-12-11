using System;
using System.Collections.Generic;
using KingmakerCoop;

// src/Combatentry.cs (unhooked-drift row 1): a joined copy that starts a fight before the host's "in combat" arrives.
// A fake fight with a host and three joined players, each on its own link: every joined player's own character walks
// into the enemies' sight on its copy first and on the host one trip later (orders are relayed); the host sends a
// snapshot four times a second; each copy's game (TickUnit, not hooked) puts the whole fight into combat as soon as it
// sees the enemy, and the mod's MatchCombat rule runs on every snapshot that arrives.
public static class CombatentryTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[combatentry] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        try { Unit(); FourPlayers(); HostNeverStarts(); HostEnds(); HostFirst(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        return failed;
    }

    const double Step = 0.05, SnapEvery = 0.25;
    static readonly string[] Units = { "party-H", "party-C1", "party-C2", "party-C3", "kobold-1", "kobold-2" };

    /// <summary>The grace MatchCombat passes: Session.HostWait("combat", 1.5, 4) on a link with this one-way delay.</summary>
    static double Grace(double oneWay) { return Math.Max(CombatEntry.BaseGrace, Math.Min(CombatEntry.MaxGrace, CombatEntry.BaseGrace + 2 * (2 * oneWay))); }

    sealed class Result { public int Restarts; public int Leaves; public double OutAt = double.NaN; }

    /// <summary>
    /// One joined copy over <paramref name="until"/> seconds. The copy's game starts the fight at <paramref name="seeAt"/>
    /// (and starts it again on its next tick whenever the mod takes it out while the enemy is still in sight, up to
    /// <paramref name="sightUntil"/>); the host has the fight from <paramref name="hostIn"/> to <paramref name="hostOut"/>.
    /// Restarts: the copy's party fight ended and began again while the host's fight was starting or going on.
    /// </summary>
    static Result Copy(double oneWay, double seeAt, double sightUntil, double hostIn, double hostOut, bool on, double until = 12)
    {
        var rule = new CombatEntry();
        var r = new Result();
        bool here = false, everIn = false;
        var inFlight = new List<KeyValuePair<double, bool>>();   // arrival time, host's "in combat" at sending
        double nextSnap = 0;
        for (double t = 0; t <= until + 1e-9; t += Step)
        {
            if (t + 1e-9 >= nextSnap) { inFlight.Add(new KeyValuePair<double, bool>(t + oneWay, t >= hostIn && t < hostOut)); nextSnap += SnapEvery; }
            // The game's own TickUnit: in sight of the enemy, not in combat -> the fight starts here.
            if (!here && t >= seeAt && t < sightUntil)
            {
                if (everIn && t < hostOut) r.Restarts++;
                here = true; everIn = true;
            }
            while (inFlight.Count > 0 && inFlight[0].Key <= t + 1e-9)
            {
                bool hostSays = inFlight[0].Value;
                inFlight.RemoveAt(0);
                bool leave = false, join = false;
                foreach (string u in Units)
                {
                    CombatEntry.Act a = rule.Decide(u, hostSays, here, t, Grace(oneWay), on);
                    if (a == CombatEntry.Act.Leave) leave = true;
                    if (a == CombatEntry.Act.Join) join = true;
                }
                if (leave) { here = false; r.Leaves++; if (double.IsNaN(r.OutAt)) r.OutAt = t; }
                if (join) { if (everIn && !here) r.Restarts++; here = true; everIn = true; }
            }
        }
        return r;
    }

    static void Unit()
    {
        var c = new CombatEntry();
        Check(c.Decide("a", true, false, 0, 2, true) == CombatEntry.Act.Join, "host in, here out: join at once");
        Check(c.Decide("a", true, true, 0.25, 2, true) == CombatEntry.Act.None, "both in: nothing");
        Check(c.Decide("a", false, true, 0.5, 2, true) == CombatEntry.Act.None, "host left: first correction waits");
        Check(c.Decide("a", false, true, 0.75, 2, true) == CombatEntry.Act.Leave, "host left: second correction leaves (as before, grace or not)");
        var d = new CombatEntry();
        Check(d.Decide("b", false, true, 0, 2, true) == CombatEntry.Act.None && d.Decide("b", false, true, 0.25, 2, true) == CombatEntry.Act.None
            && d.Decide("b", false, true, 1.75, 2, true) == CombatEntry.Act.None, "own start: kept through the grace");
        Check(d.Decide("b", false, true, 2.0, 2, true) == CombatEntry.Act.Leave && d.EndedAfterGrace == 1, "own start: left once the grace is over");
        var e = new CombatEntry();
        Check(e.Decide("c", false, true, 0, 2, false) == CombatEntry.Act.None && e.Decide("c", false, true, 0.25, 2, false) == CombatEntry.Act.Leave,
            "switch off: the old rule (two corrections), own start or not");
        var g = new CombatEntry();
        Check(g.Decide("d", false, true, 0, 0.1, true) == CombatEntry.Act.None && g.Decide("d", false, true, 1.4, 0.1, true) == CombatEntry.Act.None
            && g.Decide("d", false, true, 1.5, 0.1, true) == CombatEntry.Act.Leave, "a grace below 1.5 s counts as 1.5 s");
        Check(g.Decide("", false, true, 0, 2, true) == CombatEntry.Act.None && g.Decide(null, true, false, 0, 2, true) == CombatEntry.Act.None, "no id: nothing");
    }

    /// <summary>
    /// Host + 3 joined players on a LAN, bad-link-like and far-flaky-like links. Player i's own character sees the
    /// kobolds at 2.0 s on its copy; the host's copy runs that walk one trip later and its game starts the fight after
    /// 0.3 s more (the host's own lateness on a crowded machine, as measured by HostLag in attack-wait).
    /// </summary>
    static void FourPlayers()
    {
        double[] links = { 0.02, 0.15, 0.4 };   // one-way seconds: C1 LAN, C2 bad-link, C3 far and flaky
        string[] names = { "C1 LAN", "C2 bad link", "C3 far" };
        int oldTotal = 0;
        for (int i = 0; i < links.Length; i++)
        {
            double seeAt = 2.0, hostIn = seeAt + links[i] + 0.3;
            Result before = Copy(links[i], seeAt, 20, hostIn, 20, false);
            Result after = Copy(links[i], seeAt, 20, hostIn, 20, true);
            oldTotal += before.Restarts;
            Console.WriteLine("     [combatentry] " + names[i] + ": old rule " + before.Restarts + " restarts of this copy's fight, new rule " + after.Restarts);
            Check(after.Restarts == 0 && after.Leaves == 0, names[i] + ": the fight this copy started first is kept until the host's arrives (restarts " + after.Restarts + ", leaves " + after.Leaves + ")");
            if (links[i] >= 0.15) Check(before.Restarts >= 1, names[i] + ": the old rule ended and restarted it (the gap is real in the rule; " + before.Restarts + ")");
        }
        Check(oldTotal >= 2, "old rule over the three joined players: " + oldTotal + " restarts (shown, not only guessed)");
    }

    /// <summary>The host never starts this fight (the copy's view was off): it ends here after the grace, and again each time the game starts it.</summary>
    static void HostNeverStarts()
    {
        Result r = Copy(0.15, 2.0, 20, 99, 99, true, 12);
        double g = Grace(0.15);
        Check(!double.IsNaN(r.OutAt) && r.OutAt <= 2.0 + g + SnapEvery + 0.15 + 1e-6, "never on the host: ended here " + (r.OutAt - 2.0).ToString("0.00") + " s after it began (grace " + g.ToString("0.00") + " s)");
        Check(r.Leaves >= 3 && r.Leaves <= (int)Math.Ceiling(10.0 / g) + 1, "never on the host: one end per grace, not one per half second (" + r.Leaves + " ends in 10 s)");
        Result off = Copy(0.15, 2.0, 20, 99, 99, false, 12);
        Check(off.Leaves > r.Leaves, "switch off ends it more often (" + off.Leaves + " ends)");
        Result gone = Copy(0.15, 2.0, 3.0, 99, 99, true, 12);
        Check(gone.Leaves == 1, "out of sight after 1 s: ended once after the grace and not started again");
    }

    /// <summary>The host's fight ends: every joined copy leaves after two corrections, as before.</summary>
    static void HostEnds()
    {
        foreach (bool on in new[] { true, false })
        {
            Result r = Copy(0.15, 2.0, 6.0, 1.0, 6.0, on, 10);   // host in first, so the old rule has nothing to flap on
            Check(r.Restarts == 0 && r.Leaves == 1 && r.OutAt <= 6.0 + 2 * SnapEvery + 0.15 + 1e-6,
                "host ends the fight at 6 s (switch " + (on ? "on" : "off") + "): left here at " + r.OutAt.ToString("0.00") + " s, once");
        }
    }

    /// <summary>A host-owned character leads: the host starts first and the copy joins at the first snapshot, nothing held.</summary>
    static void HostFirst()
    {
        Result r = Copy(0.15, 3.0, 20, 2.0, 20, true);
        Check(r.Restarts == 0 && r.Leaves == 0, "host first: joined, never left");
    }
}
