using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>src/Healthcross.cs: the damage "healthtrig-hit cross" deals, checked against the game's own test
/// (UnitHealthTrigger.HandleDamageDealt, IL 2.1.7b) for many hit point totals.</summary>
static class HealthcrossTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[healthcross] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rules(); Sweep(); Rehit(); }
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

    /// <summary>PC job 2026-12-16-r15-rerun healthtrig: 35 of 52 landed on Cephal Lorentus (257 hp, 80 %), nothing fired.</summary>
    static void Rehit()
    {
        Check(Healthcross.NextAsk(17, 52, 35) == 26, "35 of 52 landed, 17 still needed: ask 26 (scaled by what landed)");
        Check(Healthcross.NextAsk(10, 10, 10) == 10 && Healthcross.NextAsk(0, 52, 35) == 0, "all landed: ask the need; none needed: 0");
        Check(Healthcross.NextAsk(10, 10, 0) == 20, "nothing landed: twice as much");
        // the fake unit of the PC run: a third of every hit is taken off (35 of 52)
        int hp = 257, max = 257, crossed; string why;
        int need = Healthcross.CrossAmount(hp, max, new[] { 80, 55 }, out crossed, out why), ask = need, askedAll = 0, dealtAll = 0, hits = 0;
        bool fired = false;
        while (hits < Healthcross.MaxHits && ask > 0)
        {
            int dealt = ask * 35 / 52; hits++; askedAll += ask; dealtAll += dealt;
            int before = hp; hp -= dealt;
            if (Healthcross.Fires(hp, dealt, 80, max)) fired = true;
            if (hp < Healthcross.Threshold(80, max)) break;
            ask = Healthcross.NextAsk(before - dealt - (int)Math.Floor(Healthcross.Threshold(80, max)), ask, dealt);
        }
        Check(fired && hp >= Healthcross.Threshold(55, max) && hits <= 3, "a unit that takes 35 of 52: the 80 % trigger fires within 3 hits and 55 % is not crossed (hp " + hp + ", hits " + hits + ")");
        string ok = Healthcross.HitAnswer("Cephal Lorentus", 78, 52, 2, true, 80, 205, 257), no = Healthcross.HitAnswer("Cephal Lorentus", 52, 35, 1, false, 80, 222, 257);
        Check(ok.StartsWith("ok: ") && ok.Contains("crossing 80 %") && no.StartsWith("fail: ") && no.Contains("35 taken") && no.Contains("205.6"), "the answer: ok when crossed; fail naming what was taken and the threshold (" + no + ")");
    }
}
