using System;
using System.Collections.Generic;
using System.IO;
using KingmakerCoop;

public static class OrderwaitTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[orderwait] " + what); if (!ok) failed++; }

    public static int Run()
    {
        try { Rule(); Rerun(); Queue(); Wiring(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "ORDERWAIT PASSED" : "ORDERWAIT: " + failed + " FAILED");
        return failed;
    }

    static void Rule()
    {
        Check(OrderWait.Step(false, false, false, 0) == OrderWait.Act.Run, "an order with no target runs at once");
        Check(OrderWait.Step(true, false, false, 0) == OrderWait.Act.Run, "an order whose target is unknown here runs at once (refused as before)");
        Check(OrderWait.Step(true, true, true, 0) == OrderWait.Act.Run, "an order whose target is in the area runs at once");
        Check(OrderWait.Step(true, true, false, 0) == OrderWait.Act.Wait, "an order whose target is not in the area yet waits");
        Check(OrderWait.Step(true, true, false, OrderWait.MaxSeconds) == OrderWait.Act.Run, "it waits at most " + OrderWait.MaxSeconds + " s");
    }

    // The rerun's timing: the order came at 53.094, the target entered at 53.130.
    static void Rerun()
    {
        var q = new OrderWait.Queue<string>();
        bool inGame = false;
        string first = OrderWait.Step(true, true, inGame, 0) == OrderWait.Act.Wait ? null : "ran";
        Check(first == null, "rerun 2026-12-14: the order at a kobold not yet in the host's area is not run at once (the host's Vyleen stood still 12 s)");
        q.Add("vyleen", "attack kobold", 53.094);
        var due = new List<string>();
        for (double t = 53.094; t < 54; t += 1 / 60.0)
        {
            inGame = t >= 53.130;
            due.AddRange(q.Due(t, o => inGame));
            if (due.Count > 0) { Check(t >= 53.130 && t < 53.2, "rerun 2026-12-14: it runs in the first frame the kobold is in (" + t.ToString("0.000") + ")"); break; }
        }
        Check(due.Count == 1 && q.Released == 1 && q.TimedOut == 0 && q.Count == 0, "rerun 2026-12-14: one order let go, by the target, none left (" + q.Report() + ")");
    }

    static void Queue()
    {
        var q = new OrderWait.Queue<string>();
        q.Add("a", "a1", 0); q.Add("b", "b1", 0.1); q.Add("a", "a2", 0.2);
        Check(q.Count == 2 && q.Replaced == 1, "a newer order for the same unit replaces the waiting one (" + q.Report() + ")");
        Check(q.Due(1, o => false).Count == 0, "nothing is let go before the wait runs out while no target is in");
        var due = q.Due(3.15, o => false);
        Check(due.Count == 1 && due[0] == "b1" && q.TimedOut == 1, "after " + OrderWait.MaxSeconds + " s an order runs anyway (as before)");
        due = q.Due(3.25, o => false);
        Check(due.Count == 1 && due[0] == "a2", "the replacing order keeps its own start (" + string.Join(",", due) + ")");
        q.Add("c", "c1", 5);
        Check(q.Forget("c") && q.Count == 0 && !q.Forget("c"), "an order run at once for the unit drops the waiting one");
        q.Add("d", "d1", 6); q.Add("e", "e1", 6.1);
        due = q.Due(6.2, o => true);
        Check(due.Count == 2 && due[0] == "d1" && due[1] == "e1", "orders let go together run in the order they came");
    }

    static void Wiring()
    {
        string d = Directory.GetCurrentDirectory(), root = null;
        for (int i = 0; i < 6 && d != null; i++) { if (File.Exists(Path.Combine(d, "src", "Orderwait.cs"))) { root = d; break; } d = Path.GetDirectoryName(d); }
        if (root == null) { Console.WriteLine("info [orderwait] source not found; wiring not checked"); return; }
        string g = File.ReadAllText(Path.Combine(root, "src/Game/GameBridge.Orderwait.cs"));
        string core = File.ReadAllText(Path.Combine(root, "src/Game/GameBridge.cs"));
        Check(core.Contains("OrderwaitHolds(msg, unit, target)"), "wiring: Execute asks before it builds the order");
        Check(core.Contains("OrderwaitTick("), "wiring: the bridge's tick lets waiting orders go");
        Check(g.Contains("OrderWait.Step(") && g.Contains("_orderWait.Due("), "wiring: the game part uses the rule and the queue");
    }
}
