using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using KingmakerCoop;

/// <summary>#1115: the autonomy log's action-list table (src/Autolists.cs) keeps nothing of an area from before a load.</summary>
public static class AutolistsTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[autolists] " + what); if (!ok) failed++; }

    /// <summary>Stands for a scene's ActionList: made anew by every load, and reaching the area's objects (here 1 MB).</summary>
    sealed class SceneList { public readonly byte[] Area = new byte[1024 * 1024]; public readonly string Name; public SceneList(string n) { Name = n; } }
    sealed class Stat { public int Runs; }

    const int Loads = 30, ListsPerArea = 12;

    public static int Run() {
        failed = 0;
        KeepsNothingOld();
        OldTableKeptIt();
        MergesAndCaps();
        return failed;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static List<WeakReference> PlayLoads(Action<SceneList, string> run, Action onLoad) {
        var weak = new List<WeakReference>();
        for (int load = 0; load < Loads; load++) {
            onLoad();
            for (int i = 0; i < ListsPerArea; i++) {
                var list = new SceneList("list" + i);
                weak.Add(new WeakReference(list));
                run(list, "Starter" + i + "|ActionA, ActionB");
                run(list, "Starter" + i + "|ActionA, ActionB");   // the same list runs again in the same load
            }
        }
        return weak;
    }

    static int Alive(List<WeakReference> weak, int skipLast) {
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        int n = 0;
        for (int i = 0; i < weak.Count - skipLast; i++) if (weak[i].IsAlive) n++;
        return n;
    }

    static void KeepsNothingOld() {
        var tally = new ListTally<SceneList, Stat>(600);
        long before = GC.GetTotalMemory(true);
        var weak = PlayLoads((list, sig) => {
            Stat s;
            if (!tally.TryFind(list, out s)) s = tally.Take(list, sig, () => new Stat());
            if (s != null) s.Runs++;
        }, () => tally.ForgetObjects());
        tally.ForgetObjects();   // the next load starts
        int alive = Alive(weak, 0);
        double grew = (GC.GetTotalMemory(true) - before) / 1048576.0;
        int runs = 0; foreach (Stat s in tally.Values) runs += s.Runs;
        Check(alive == 0 && grew < 5, "after " + Loads + " loads of an area whose " + ListsPerArea + " lists are made anew each time, none of the old lists is kept ("
            + alive + " of " + weak.Count + " alive; heap +" + grew.ToString("F1") + " MB)");
        Check(tally.Count == ListsPerArea && runs == Loads * ListsPerArea * 2 && tally.Cached == 0,
            "the counts survive the loads, one row per list signature (" + tally.Count + " rows, " + runs + " runs, " + tally.Cached + " objects cached)");
    }

    // What the table did before (keyed by the list object, capped at 600 per area): every load's lists stayed.
    static void OldTableKeptIt() {
        var old = new Dictionary<SceneList, Stat>();
        var weak = PlayLoads((list, sig) => {
            Stat s;
            if (!old.TryGetValue(list, out s) && old.Count < 600) old[list] = s = new Stat();
            if (s != null) s.Runs++;
        }, () => { });
        int alive = Alive(weak, 0);
        Check(alive == Loads * ListsPerArea, "control: a table keyed by the list object keeps every load's lists (" + alive + " alive, about " + alive + " MB here; the soak's joined copies kept about 0.9 MB per load)");
        GC.KeepAlive(old);
    }

    static void MergesAndCaps() {
        var tally = new ListTally<SceneList, Stat>(2, 3);
        var a = new SceneList("a"); var b = new SceneList("b"); var c = new SceneList("c");
        Stat sa = tally.Take(a, "x", () => new Stat()), sb = tally.Take(b, "y", () => new Stat()), sc = tally.Take(c, "z", () => new Stat());
        Stat found; bool cached = tally.TryFind(c, out found);
        Check(sa != null && sb != null && sc == null && cached && found == null && tally.Count == 2,
            "past the cap a new signature gets no row and is remembered as over the cap until the next load (no second look)");
        var a2 = new SceneList("a2");
        Check(tally.Take(a2, "x", () => new Stat()) == sa && tally.Cached <= 3, "a list made again by a load joins its earlier row by signature; the object cache stays at its bound (" + tally.Cached + ")");
        Stat none;
        Check(!tally.TryFind(null, out none) && tally.Take(null, "x", () => new Stat()) == null, "a missing list is ignored");
    }
}
