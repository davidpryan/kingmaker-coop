using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>#324 item 1 (switch "buffstacks"): stacking buffs are counted.</summary>
static class BuffstacksTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[buffstacks] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        try { Rules(); Wiring(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "BUFFSTACKS PASSED" : "BUFFSTACKS " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        Check(Buffstacks.Count(new[] { "p", "p", "b", "", null }).SequenceEqual(new Dictionary<string, int> { { "p", 2 }, { "b", 1 } }), "instances counted per blueprint, empty ids left out");
        Check(Buffstacks.Plan(new[] { "p", "p", "b" }, new[] { "p", "b" }).SequenceEqual(new Dictionary<string, int> { { "p", 1 } }), "two poison stacks on the host, one here: add one");
        Check(Buffstacks.Plan(new[] { "p" }, new[] { "p", "p", "p" })["p"] == -2, "one on the host, three here: take two away");
        Check(Buffstacks.Plan(new[] { "x" }, new string[0]).Count == 0 && Buffstacks.Plan(new string[0], new[] { "x" }).Count == 0, "a blueprint only one side has is left to the usual add and remove");
        Check(Buffstacks.Plan(Enumerable.Repeat("p", 10), new[] { "p" })["p"] == Buffstacks.MaxStep && Buffstacks.Plan(new[] { "p" }, Enumerable.Repeat("p", 10))["p"] == -Buffstacks.MaxStep, "at most " + Buffstacks.MaxStep + " either way per correction");
        Check(Buffstacks.Plan(new[] { "a", "a" }, new[] { "a", "a" }).Count == 0, "same count: nothing");
        Check(Buffstacks.Key("u", "p", 2) != Buffstacks.Key("u", "p", -2) && Buffstacks.Key("u", "p", 1) != Buffstacks.Key("u", "p", 2), "the pending key names the direction and size");
    }

    static void Wiring()
    {
        var info = FeatureSwitches.Find(FeatureSwitches.BuffStacks);
        Check(info != null && info.OptIn && info.Side == "client", "switch 'buffstacks': opt-in, client side");
    }
}
