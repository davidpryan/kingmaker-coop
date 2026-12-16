using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>src/Healthcross.cs: the damage "healthtrig-hit cross" deals, checked against the game's own test
/// (UnitHealthTrigger.HandleDamageDealt, IL 2.1.7b) for many hit point totals.</summary>
static class HealthcrossTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[healthcross] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rules(); Sweep(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "HEALTHCROSS PASSED" : "HEALTHCROSS: " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        int crossed; string why;
        int a = Healthcross.CrossAmount(100, 100, new[] { 80, 55 }, out crossed, out why);
        Check(a == 21 && crossed == 80, "full 100 hp, triggers at 80 and 55 %: 21 damage leaves 79, past 80 % (got " + a + ", " + crossed + ")");
        a = Healthcross.CrossAmount(79, 100, new[] { 80, 55 }, out crossed, out why);
        Check(a == 24 && crossed == 55 && Healthcross.Fires(55, 24, 55, 100), "after 80 % the next is 55 %: 0.01 * 55 * 100 is 55.000000000000007 in doubles, as the game computes it, so 55 hp is already under it: 79 -> 55 (got " + a + ")");
        a = Healthcross.CrossAmount(40, 150, new[] { 50, 1 }, out crossed, out why);
        Check(crossed == 1 && a == 39, "40 of 150 (under 50 % already): only 1 % is left, 1.5 hp, so 39 damage leaves 1 (got " + a + ")");
        a = Healthcross.CrossAmount(54, 100, new[] { 80, 55 }, out crossed, out why);
        Check(a == 0 && why != null && why.Contains("crossed already"), "nothing left to cross: 0 and why (" + why + ")");
        Check(Healthcross.CrossAmount(0, 100, new[] { 50 }, out crossed, out why) == 0 && Healthcross.CrossAmount(5, 0, new[] { 50 }, out crossed, out why) == 0, "no hit points or no max: 0");
        Check(Healthcross.Fires(50, 50, 50, 100) == false && Healthcross.Fires(49, 51, 50, 100), "the game's test: 50 of 100 is not under 50 %; 49 is");
        Check(!Healthcross.Fires(20, 5, 50, 100), "a hit that starts under the threshold fires nothing (the 50 % hp-40 spawn of boss-phase)");
    }

    static void Sweep()
    {
        int bad = 0; string first = null;
        foreach (int max in new[] { 1, 2, 3, 7, 10, 33, 99, 100, 101, 150, 333, 1000 })
            for (int hp = 1; hp <= max; hp++)
                foreach (int p in new[] { 1, 2, 10, 11, 33, 50, 55, 80, 95, 100 })
                {
                    int crossed; string why;
                    int a = Healthcross.CrossAmount(hp, max, new List<int> { p }, out crossed, out why);
                    if (a == 0) { if (hp >= Healthcross.Threshold(p, max)) { bad++; first = first ?? max + "/" + hp + "/" + p + " none"; } continue; }
                    bool fires = Healthcross.Fires(hp - a, a, p, max);
                    bool least = a == 1 || !Healthcross.Fires(hp - a + 1, a - 1, p, max);
                    if (!fires || !least || a > hp) { bad++; first = first ?? max + "/" + hp + "/" + p + " -> " + a; }
                }
        Check(bad == 0, "for every max hp, hp left and percentage, cross deals the least damage the game's test fires on (" + bad + " wrong" + (first != null ? ", first " + first : "") + ")");
    }
}
