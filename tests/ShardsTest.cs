using System;
using System.Collections.Generic;
using System.Linq;

// The split of the whole suite over shards (Suites.AssignShards in tests/LoopbackTest.cs): CI's seven jobs and
// tools/test-quiet.sh --par. Before 2026-12-18 shard 0 ran only LoopbackTest's own checks, so a local --par 4 run waited
// ~300 s on three shards while shard 0 sat idle after 84 s.
public static class ShardsTest
{
    static int _fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[shards] " + what); if (!ok) _fails++; }

    static double[] Loads(List<string> names, Dictionary<string, int> of, int n, bool ci)
    {
        var load = new double[n];
        load[0] = Suites.LoopbackOwnWeight + (ci ? Suites.CiToolsWeight : 0);
        foreach (string s in names) load[of[s]] += Suites.ShardWeight(s);
        return load;
    }

    /// <summary>The old rule: shard 0 only LoopbackTest's own checks, the suites over shards 1..n-1.</summary>
    static double OldMax(List<string> names, int n, bool ci)
    {
        var load = new double[n];
        load[0] = Suites.LoopbackOwnWeight + (ci ? Suites.CiToolsWeight : 0);
        foreach (string s in names.OrderByDescending(Suites.ShardWeight).ThenBy(x => x, StringComparer.Ordinal))
        {
            int best = 1;
            for (int i = 2; i < n; i++) if (load[i] < load[best]) best = i;
            load[best] += Suites.ShardWeight(s);
        }
        return load.Max();
    }

    public static int Run()
    {
        _fails = 0;
        List<string> names = Suites.Discover().Select(t => t.Name).ToList();
        Check(names.Count > 100, "the suite list is found (" + names.Count + " suites)");

        foreach (bool ci in new[] { false, true })
            for (int n = 2; n <= 15; n++)
            {
                var of = Suites.AssignShards(names, n, ci);
                bool once = of.Count == names.Count && names.All(s => of.ContainsKey(s) && of[s] >= 0 && of[s] < n);
                var again = Suites.AssignShards(names.AsEnumerable().Reverse().ToList(), n, ci);
                bool same = names.All(s => again[s] == of[s]);
                if (!once || !same) Check(false, "n=" + n + (ci ? " (CI)" : "") + ": every suite on exactly one shard " + once + ", the same split from any order " + same);
            }
        Check(true, "for 2..15 shards, local and CI: every suite goes to exactly one shard in 0..n-1, and every shard computes the same split");

        // Shard 0 takes suites once the others are as loaded, and the slowest shard gets lighter than with the old rule.
        foreach (var c in new[] { new { n = 4, ci = false }, new { n = 7, ci = true }, new { n = 3, ci = false } })
        {
            var of = Suites.AssignShards(names, c.n, c.ci);
            double[] load = Loads(names, of, c.n, c.ci);
            int on0 = names.Count(s => of[s] == 0);
            double heaviest = names.Max(Suites.ShardWeight);
            Check(on0 > 0, "n=" + c.n + (c.ci ? " (CI)" : "") + ": shard 0 runs " + on0 + " suites after LoopbackTest's own checks");
            Check(load.Max() <= OldMax(names, c.n, c.ci) + 0.001, "n=" + c.n + (c.ci ? " (CI)" : "") + ": the slowest shard is no heavier than with the old split (" + load.Max().ToString("0") + " <= " + OldMax(names, c.n, c.ci).ToString("0") + " rough s)");
            // greedy bound: no shard exceeds the lightest by more than the heaviest single suite
            Check(load.Max() - load.Min() <= Math.Max(heaviest, Suites.LoopbackOwnWeight + Suites.CiToolsWeight) + 0.001, "n=" + c.n + (c.ci ? " (CI)" : "") + ": shards within one heaviest piece of each other (" + string.Join(", ", load.Select(x => x.ToString("0")).ToArray()) + ")");
        }
        var local4 = Suites.AssignShards(names, 4, false);
        Check(Loads(names, local4, 4, false).Max() < OldMax(names, 4, false) * 0.9, "--par 4: the slowest shard is at least 10% lighter than with the old split");
        Check(Suites.ShardWeight("NoSuchSuite") == 3 && Suites.ShardWeight("P2PLobbyTest") > 100, "an unnamed suite weighs 3, a named one its entry");
        return _fails;
    }
}
