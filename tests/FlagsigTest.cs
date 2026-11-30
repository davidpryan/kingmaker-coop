using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>Thread "flagsig" (issue #20): the story-flag change signature. No ports.</summary>
static class FlagsigTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[flagsig] " + what); if (!ok) failed++; }

    class Flag { public string Name; public Flag(string n) { Name = n; } public override int GetHashCode() { return 1; } public override bool Equals(object o) { return o is Flag && ((Flag)o).Name == Name; } }

    public static int Run() {
        try { Signature(); Watch(); Cost(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "FLAGSIG PASSED" : "FLAGSIG: " + failed + " FAILED");
        return failed;
    }

    static void Signature()
    {
        var keys = new List<Flag>();
        for (int i = 0; i < 300; i++) keys.Add(new Flag("flag" + i));
        var a = new Dictionary<Flag, int>(); var b = new Dictionary<Flag, int>();
        for (int i = 0; i < keys.Count; i++) a[keys[i]] = i % 3;
        for (int i = keys.Count - 1; i >= 0; i--) b[keys[i]] = i % 3;
        Check(Flagsig.Of(a) == Flagsig.Of(b), "same flags and values in another order: same signature");
        Check(Flagsig.Of(a) == Flagsig.Of(a), "same dictionary twice: same signature");
        long before = Flagsig.Of(a);
        a[keys[17]] = 5;
        Check(Flagsig.Of(a) != before, "one value changed: signature changes");
        a[keys[17]] = 17 % 3;
        Check(Flagsig.Of(a) == before, "value changed back: signature back");
        a.Remove(keys[40]);
        Check(Flagsig.Of(a) != before, "one flag gone: signature changes");
        a[keys[40]] = 40 % 3;
        Check(Flagsig.Of(a) == before, "flag back (re-inserted, other slot order): signature back");
        a[new Flag("new")] = 0;
        Check(Flagsig.Of(a) != before, "one flag added: signature changes");
        // Two values swapped between flags: a plain sum of keys and values would miss this.
        var c = new Dictionary<Flag, int>(); c[keys[0]] = 1; c[keys[1]] = 2;
        var d = new Dictionary<Flag, int>(); d[keys[0]] = 2; d[keys[1]] = 1;
        Check(Flagsig.Of(c) != Flagsig.Of(d), "values swapped between two flags: signatures differ");
        // Identity, not Equals/GetHashCode: a different object with an equal name is a different flag.
        var e = new Dictionary<Flag, int>(); e[new Flag("flag0")] = 1; e[keys[1]] = 2;
        Check(Flagsig.Of(e) != Flagsig.Of(c), "a different key object counts as a different flag (identity hash, no virtual call)");
        Check(Flagsig.Of<Flag>(null) == 0 && Flagsig.Of(new Dictionary<Flag, int>()) != Flagsig.Of(c), "null and empty dictionaries");
        // Changes one at a time over many values: no collisions with the starting signature.
        var f = new Dictionary<Flag, int>(); foreach (var k in keys) f[k] = 0;
        long start = Flagsig.Of(f); var seen = new HashSet<long> { start }; bool clash = false;
        foreach (var k in keys) for (int v = 1; v <= 20; v++) { f[k] = v; if (!seen.Add(Flagsig.Of(f))) clash = true; f[k] = 0; }
        Check(!clash, "6000 single-flag changes give 6000 distinct signatures");
    }

    static void Watch()
    {
        var w = new FlagsigWatch();
        Check(w.Changed(5), "watch: first value counts as a change");
        Check(!w.Changed(5), "watch: same value is no change");
        Check(w.Changed(6) && !w.Changed(6), "watch: a new value is a change once");
        w.Reset();
        Check(w.Changed(6), "watch: after Reset the next value is a change");
        var z = new FlagsigWatch();
        Check(z.Changed(0), "watch: a first signature of 0 still counts as a change");
    }

    static void Cost()
    {
        var f = new Dictionary<Flag, int>();
        for (int i = 0; i < 2000; i++) f[new Flag("f" + i)] = i;
        long sink = Flagsig.Of(f);   // JIT
        var getBytes = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
        long b0 = getBytes != null ? (long)getBytes.Invoke(null, null) : 0;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 1000; i++) sink ^= Flagsig.Of(f);
        watch.Stop();
        long b1 = getBytes != null ? (long)getBytes.Invoke(null, null) : 0;
        double us = watch.Elapsed.TotalMilliseconds * 1000.0 / 1000;
        Console.WriteLine("info [flagsig] 2000 flags: " + us.ToString("0.0") + " us per signature" + (getBytes != null ? ", " + (b1 - b0) + " bytes allocated over 1000 calls" : "") + " (" + (sink & 1) + ")");
        if (getBytes != null) Check(b1 - b0 < 1024, "no allocation per signature (" + (b1 - b0) + " bytes over 1000 calls, the counter's own boxing included)");
        Check(us < 2000, "2000 flags in under 2 ms per signature on any machine (" + us.ToString("0.0") + " us)");
    }
}
