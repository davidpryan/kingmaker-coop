// Design docs/design/efficiency.md stage 2: the state hash in two tiers (src/Statetier.cs). The round plan (quick or
// deep), the skip list for oversized items, the quick sums (content, any order, equal across copies), and a fake-game
// benchmark: a 186-item area round with quick sums against the deep path's normalize-and-hash of JSON of run C's size.
// No ports.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using KingmakerCoop;

static class StatetierTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[statetier] " + what); if (!ok) failed++; }
    static string N(double v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }

    static readonly System.Reflection.MethodInfo _allocated = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
    static long Allocated() { return _allocated == null ? -1 : (long)_allocated.Invoke(null, null); }

    public static int Run()
    {
        try { Plan(); Skips(); Sums(); Benchmark(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "STATETIER PASSED" : "STATETIER: " + failed + " FAILED");
        return failed;
    }

    static void Plan()
    {
        var t = new StateTier();
        var area = Enumerable.Range(0, 12).Select(i => t.NextIsDeep("area|A", false)).ToList();
        Check(area.Count(d => d) == 3 && !area[0] && area[3] && area[7] && area[11],
            "a section's rounds: quick, quick, quick, deep, ... (every " + StateTier.DeepEvery + "th deep; a new area starts quick)");
        Check(!t.NextIsDeep("area|B", false) && !t.NextIsDeep("party|", false), "each section (and each area) counts its own rounds");
        Check(t.NextIsDeep("party|", true), "a forced round is always deep");
        t.Clear();
        Check(!t.NextIsDeep("area|A", false), "Clear starts counting again");
    }

    static void Skips()
    {
        var t = new StateTier();
        t.NoteSize("small", 50000);
        t.NoteSize("big", StateTier.CapChars + 1);
        var keys = new[] { "small", "big", "never-seen" };
        Check(t.SkipList(keys, false).SequenceEqual(new[] { "big" }), "a deep round leaves out only items over the cap last time");
        Check(t.SkipList(keys, true).Count == 0, "a forced round leaves nothing out");
        t.NoteSize("big", 1000);
        Check(t.SkipList(keys, false).Count == 0, "an item that shrank is serialized again");
        var set = StateTier.ParseKeys(StateTier.FormatKeys(new List<string> { "a", "b c", "d" }));
        Check(set.Count == 3 && set.Contains("b c") && StateTier.ParseKeys("").Count == 0 && StateTier.FormatKeys(null) == "", "the skip list survives statehash.begin's text");
    }

    static string UnitSum(string bp, int dmg, bool dead, int lvl, int xp, params string[] buffs)
    {
        Sigsum s = StateTier.Unit(bp, dmg, dead, lvl, xp, true);
        foreach (string b in buffs) StateTier.AddBuff(ref s, b);
        return StateTier.Quick(s);
    }

    static void Sums()
    {
        string a = UnitSum("bp1", 5, false, 3, 900, "x", "y");
        Check(a == UnitSum("bp1", 5, false, 3, 900, "y", "x"), "a unit's quick sum: buffs in any order give the same sum (two copies list them differently)");
        Check(StateTier.IsQuick(a) && a.Length == 18, "a quick sum reads q: and 16 hex digits (" + a + ")");
        var changed = new[]
        {
            UnitSum("bp2", 5, false, 3, 900, "x", "y"), UnitSum("bp1", 6, false, 3, 900, "x", "y"), UnitSum("bp1", 5, true, 3, 900, "x", "y"),
            UnitSum("bp1", 5, false, 4, 900, "x", "y"), UnitSum("bp1", 5, false, 3, 901, "x", "y"), UnitSum("bp1", 5, false, 3, 900, "x"),
            UnitSum("bp1", 5, false, 3, 900, "x", "y", "y"),
        };
        Check(changed.All(c => c != a) && changed.Distinct().Count() == changed.Length, "every field it reads changes the sum: blueprint, damage, dead, level, experience, a buff less, a buff twice");
        Sigsum inGame = StateTier.Unit("bp1", 5, false, 3, 900, true), outOf = StateTier.Unit("bp1", 5, false, 3, 900, false);
        Check(StateTier.Quick(inGame) != StateTier.Quick(outOf), "in game or not changes the sum");
        Check(!StateTier.IsQuick(StateHash.Hash("{}")) && !StateTier.IsQuick(StateTier.Skipped), "a deep sum or a skipped item never reads as a quick sum");
        // The comparison the client already makes (StateHash.Compare) works on quick sums unchanged.
        var host = new Dictionary<string, string> { { "u1", a }, { "u2", UnitSum("bp9", 0, false, 1, 0) } };
        var here = new Dictionary<string, string> { { "u1", a }, { "u2", UnitSum("bp9", 3, false, 1, 0) } };
        var cmp = StateHash.Compare(host, here);
        Check(cmp.Differ.Count == 1 && cmp.Differ[0] == "u2", "StateHash.Compare on quick sums names the one unit whose damage differs");
    }

    // ---------------------------------------------------------------- benchmark
    // One area round as in run C: 186 items. Deep path stand-in: StateHash.NormalizeText and Hash on JSON of 50 KB an item
    // (run C: 8.7-9.3 MB for 185-186 items; the game's own serialization, about as long again, is not in it). Quick
    // path: each item's quick sum from 6 fields and 6 buffs (the game's field reads are not in it either).
    static void Benchmark()
    {
        const int Items = 186;
        string json = MakeJson(50 * 1024);
        StateHashRules rules = StateHashRules.Default();
        StateHash.Hash(StateHash.NormalizeText(json, rules));   // warm up
        int deepItems = 20;   // a sample, scaled to the round
        long a0 = Allocated(); var sw = Stopwatch.StartNew();
        for (int i = 0; i < deepItems; i++) StateHash.Hash(StateHash.NormalizeText(json, rules));
        double deepMs = sw.Elapsed.TotalMilliseconds * Items / deepItems; long deepBytes = (Allocated() - a0) * Items / deepItems;

        var buffs = Enumerable.Range(0, 6).Select(i => Guid.NewGuid().ToString("N")).ToArray();
        var bps = Enumerable.Range(0, Items).Select(i => Guid.NewGuid().ToString("N")).ToArray();
        var sums = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < Items; i++) sums["k" + i] = "";
        var keys = sums.Keys.ToList();
        long b0 = Allocated(); sw = Stopwatch.StartNew();
        const int Rounds = 50;
        for (int r = 0; r < Rounds; r++)
            for (int i = 0; i < Items; i++)
            {
                Sigsum s = StateTier.Unit(bps[i], i, false, 5, 1000 * i, true);
                foreach (string b in buffs) StateTier.AddBuff(ref s, b);
                sums[keys[i]] = StateTier.Quick(s);
            }
        double quickMs = sw.Elapsed.TotalMilliseconds / Rounds; long quickBytes = (Allocated() - b0) / Rounds;
        Console.WriteLine("info [statetier] one 186-item area round: deep (normalize + hash, serialization not counted) " + N(deepMs) + " ms and "
            + (deepBytes < 0 ? "?" : (deepBytes / (1024 * 1024)).ToString(CultureInfo.InvariantCulture)) + " MB allocated; quick " + N(quickMs) + " ms and "
            + (quickBytes < 0 ? "?" : (quickBytes / 1024).ToString(CultureInfo.InvariantCulture)) + " KB");
        Check(quickMs * 100 < deepMs, "a quick round costs under 1% of the deep round's normalize-and-hash (" + N(quickMs) + " vs " + N(deepMs) + " ms)");
        Check(quickBytes < 0 || deepBytes < 0 || quickBytes * 100 < deepBytes, "and allocates under 1% of it");
        // Expected average over rounds: 1 deep in DeepEvery, with the deep one's oversized items left out.
        double avg = (deepMs + (StateTier.DeepEvery - 1) * quickMs) / StateTier.DeepEvery;
        Console.WriteLine("info [statetier] average per area round with one deep round in " + StateTier.DeepEvery + ": " + N(avg) + " ms (all deep before: " + N(deepMs) + " ms)");
    }

    /// <summary>JSON shaped like a unit's save data: nested objects, ids, numbers, arrays.</summary>
    static string MakeJson(int size)
    {
        var r = new Random(3);
        var b = new StringBuilder("{\"$id\":\"1\",\"m_Facts\":[");
        int n = 0;
        while (b.Length < size)
        {
            if (n > 0) b.Append(',');
            b.Append("{\"$id\":\"").Append(n + 2).Append("\",\"Blueprint\":\"").Append(Guid.NewGuid().ToString("N")).Append("\",\"Rank\":").Append(r.Next(5))
             .Append(",\"Time\":").Append((r.NextDouble() * 100).ToString("0.000", CultureInfo.InvariantCulture)).Append(",\"Sources\":[{\"m_Name\":\"src").Append(n).Append("\",\"Value\":").Append(r.Next(100)).Append("}]}");
            n++;
        }
        b.Append("],\"Damage\":3}");
        return b.ToString();
    }
}
