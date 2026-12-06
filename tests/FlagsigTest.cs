using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>Thread "flagsig" (issue #20): the story-flag change signature. No ports.</summary>
static class FlagsigTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[flagsig] " + what); if (!ok) failed++; }

    class Flag { public string Name; public Flag(string n) { Name = n; } public override int GetHashCode() { return 1; } public override bool Equals(object o) { return o is Flag && ((Flag)o).Name == Name; } }

    public static int Run() {
        try { Signature(); Watch(); Cost(); Sums(); QuietSession(); }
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

    // ---------------------------------------------------------------- issue #155: nothing is rebuilt while nothing changes

    static readonly System.Reflection.MethodInfo Bytes = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
    static long Allocated() { return Bytes != null ? (long)Bytes.Invoke(null, null) : 0; }

    /// <summary>A stand-in game that keeps every state summary it handed out, with a copy, to see whether anyone changed one.</summary>
    class WatchedGame : FakeGame
    {
        public WatchedGame(string n) : base(n) { }
        public readonly List<KeyValuePair<Dictionary<string, string>, Dictionary<string, string>>> Handed = new List<KeyValuePair<Dictionary<string, string>, Dictionary<string, string>>>();
        public bool Keep;
        public int Summaries;
        public long OwnBytes;   // allocated inside the stand-in's own GetDigest (it sorts and joins every flag): not the session's
        public override Dictionary<string, string> GetDigest()
        {
            long b0 = Allocated();
            var d = base.GetDigest();
            OwnBytes += Allocated() - b0;
            Summaries++;
            if (Keep) Handed.Add(new KeyValuePair<Dictionary<string, string>, Dictionary<string, string>>(d, new Dictionary<string, string>(d)));
            return d;
        }
        public bool AllUntouched() { return Handed.All(kv => kv.Key.Count == kv.Value.Count && kv.Key.All(x => { string v; return kv.Value.TryGetValue(x.Key, out v) && v == x.Value; })); }
    }

    static void Sums()
    {
        var a = new Dictionary<string, string>(); var b = new Dictionary<string, string>();
        for (int i = 0; i < 500; i++) a["flag-" + i] = (i % 7).ToString();
        for (int i = 499; i >= 0; i--) b["flag-" + i] = (i % 7).ToString();
        Check(Flagsig.OfText(a) == Flagsig.OfText(b) && Flagsig.OfText(a) != 0, "text signature: the same entries in another order give the same value");
        b["flag-250"] = "9"; long changed = Flagsig.OfText(b); b["flag-250"] = (250 % 7).ToString();
        Check(changed != Flagsig.OfText(a) && Flagsig.OfText(b) == Flagsig.OfText(a), "text signature: one changed value changes it, and changing it back restores it");
        b.Remove("flag-3"); long fewer = Flagsig.OfText(b); b["flag-3x"] = "3";
        Check(fewer != Flagsig.OfText(a) && Flagsig.OfText(b) != Flagsig.OfText(a), "text signature: a removed or renamed entry changes it");
        var swapped = new Dictionary<string, string> { { "a", "b" } }; var other = new Dictionary<string, string> { { "b", "a" } };
        Check(Flagsig.OfText(swapped) != Flagsig.OfText(other), "text signature: name and value are not interchangeable");
        Check(Flagsig.OfText(null) == 0 && Flagsig.OfText(new Dictionary<string, string>()) != 0 && Flagsig.OfCounts(null) == 0 && Flagsig.OfCounts(new Dictionary<string, int>()) != 0, "0 only means 'not known' (null)");
        var items = new Dictionary<string, int>(); for (int i = 0; i < 400; i++) items["item-" + i] = i + 1;
        long before = Flagsig.OfCounts(items); items["item-9"]++; long after = Flagsig.OfCounts(items); items["item-9"]--;
        var two = new Dictionary<string, int>(items); two["item-1"]++; two["item-2"]--;   // the total stays the same
        Check(before != after && Flagsig.OfCounts(items) == before && Flagsig.OfCounts(two) != before, "count signature: a changed stack changes it, also when the total does not");
        var s1 = new Sigsum(); s1.Add(1, 2); s1.Add(3, 4); var s2 = new Sigsum(); s2.Add(3, 4); s2.Add(1, 2); var s3 = new Sigsum(); s3.Add(1, 4); s3.Add(3, 2);
        Check(s1.Value == s2.Value && s1.Value != s3.Value && new Sigsum().Value != 0, "pair sums: order does not matter, which value belongs to what does");
        // item states (host itemstate watcher): order free, and place, blueprint and state each matter
        Func<string[][], long> itemSig = list => { var s = new Sigsum(); foreach (var t in list) Flagsig.AddItemState(ref s, t[0], t[1], t[2]); return s.Value; };
        long i1 = itemSig(new[] { new[] { "inv", "g1", "c=2" }, new[] { "stash", "g2", "id=1" } });
        Check(i1 == itemSig(new[] { new[] { "stash", "g2", "id=1" }, new[] { "inv", "g1", "c=2" } }), "item signature: order does not matter");
        Check(i1 != itemSig(new[] { new[] { "stash", "g1", "c=2" }, new[] { "stash", "g2", "id=1" } }) && i1 != itemSig(new[] { new[] { "inv", "g2", "c=2" }, new[] { "stash", "g1", "id=1" } })
            && i1 != itemSig(new[] { new[] { "inv", "g1", "c=1" }, new[] { "stash", "g2", "id=1" } }) && i1 != itemSig(new[] { new[] { "inv", "g1", "c=2" } }),
            "item signature: place, blueprint, state and the number of items each change it");
        long heap0 = GC.GetTotalMemory(true); long junk = 0;
        for (int k = 0; k < 10000; k++) { var s = new Sigsum(); Flagsig.AddItemState(ref s, "inv", "g1", "c=2"); junk += s.Value; }
        Check(GC.GetTotalMemory(false) - heap0 < 64 * 1024, "item signature: no allocation per item (" + (GC.GetTotalMemory(false) - heap0) + " bytes for 10000, " + (junk & 1) + ")");
        long sink = Flagsig.OfText(a) ^ Flagsig.OfCounts(items);
        long b0 = Allocated();
        for (int i = 0; i < 200; i++) sink ^= Flagsig.OfText(a) ^ Flagsig.OfCounts(items);
        long b1 = Allocated();
        if (Bytes != null) Check(b1 - b0 < 1024, "no allocation per text or count signature (" + (b1 - b0) + " bytes over 200 calls, " + (sink & 1) + ")");
    }

    class Quiet
    {
        public WatchedGame HG = new WatchedGame("h"), CG = new WatchedGame("c");
        public Session H, C;
        public long HostBytes, ClientBytes;
        public Quiet(int flags, int keys)
        {
            FeatureSwitches.FilePath = null; FeatureSwitches.SetAll(true);
            for (int i = 0; i < flags; i++) HG.Flags["0123456789abcdef0123456789ab" + i.ToString("0000")] = (i % 5).ToString();
            CG.Flags = new Dictionary<string, string>(HG.Flags);
            for (int i = 0; i < keys; i++) HG.Digest["party.key" + i] = "value " + i;
            CG.Digest = new Dictionary<string, string>(HG.Digest);
            H = new Session(HG) { AutoSendSaves = false }; C = new Session(CG);
            MemLink[] pair = MemLink.Pair();
            H.StartHost(pair[0], "H", "hosting"); C.Join(pair[1], "Cleo", "joining");
            Step(20, () => C.Welcomed); Step(8, null);
        }
        public void Step(double seconds, Func<bool> done)
        {
            for (double t = 0; t < seconds && (done == null || !done()); t += 1 / 60.0)
            {
                long a = Allocated(); H.Update(1 / 60f);
                long b = Allocated(); C.Update(1 / 60f);
                long c = Allocated();
                HostBytes += b - a; ClientBytes += c - b;
            }
        }
        /// <summary>Bytes per second each copy's session code allocates over 30 quiet seconds (the stand-in game's own summary not counted).</summary>
        public void Measure(out long host, out long client)
        {
            HostBytes = ClientBytes = 0; HG.OwnBytes = CG.OwnBytes = 0;
            Step(30, null);
            host = (HostBytes - HG.OwnBytes) / 30; client = (ClientBytes - CG.OwnBytes) / 30;
        }
        public void Stop() { C.Stop(); H.Stop(); }
    }

    static void QuietSession()
    {
        var q = new Quiet(800, 150);
        try
        {
            Check(q.C.Welcomed && q.CG.Flags.Count == q.HG.Flags.Count, "#155: joined with 800 story flags on both copies");
            int hr = q.HG.FlagReads, cr = q.CG.FlagReads, hs = q.H.FlagReadsSkipped, cs = q.C.FlagReadsSkipped;
            q.HG.Keep = q.CG.Keep = true;
            q.Step(30, null);
            Check(q.HG.FlagReads - hr <= 1 && q.CG.FlagReads - cr <= 1, "#155: in 30 quiet seconds each copy reads its flags at most once (host " + (q.HG.FlagReads - hr) + ", client " + (q.CG.FlagReads - cr) + "; it was 30 each)");
            Check(q.H.FlagReadsSkipped - hs >= 28 && q.C.FlagReadsSkipped - cs >= 28, "#155: and counts how often it did not need to (host " + (q.H.FlagReadsSkipped - hs) + ", client " + (q.C.FlagReadsSkipped - cs) + ")");
            // step 2 of #155: the state summary itself is read once per check while nothing changes, not once a second
            int hsum = q.HG.Summaries, csum = q.CG.Summaries, hskip = q.H.SamplesSkipped, cskip = q.C.SamplesSkipped;
            q.Step(30, null);
            Check(q.HG.Summaries - hsum <= 8 && q.CG.Summaries - csum <= 14, "#155: in 30 quiet seconds the state summary is read about once per check (host " + (q.HG.Summaries - hsum) + ", client " + (q.CG.Summaries - csum) + " readings; it was 30 and 36)");
            Check(q.H.SamplesSkipped - hskip >= 20 && q.C.SamplesSkipped - cskip >= 15, "#155: the readings left out are counted (host " + (q.H.SamplesSkipped - hskip) + ", client " + (q.C.SamplesSkipped - cskip) + ")");
            q.HG.Digest["party.key5"] = "moved"; q.CG.Digest["party.key5"] = "moved"; q.Step(6, null);   // found by the next reading at the latest
            for (int i = 0; i < 12; i++)   // the first change is found by the next reading (at most one check away); from then on every second
            {
                if (i == 7) { hsum = q.HG.Summaries; csum = q.CG.Summaries; }
                q.HG.Digest["party.key5"] = "moving " + i; q.CG.Digest["party.key5"] = "moving " + i; q.Step(1, null);
            }
            Check(q.HG.Summaries - hsum >= 5 && q.CG.Summaries - csum >= 5, "#155: while a value keeps changing the summary is read every second again (host " + (q.HG.Summaries - hsum) + ", client " + (q.CG.Summaries - csum) + " readings in 5 s)");
            q.Step(8, null);
            hsum = q.HG.Summaries; q.H.QuietSampling = false; q.Step(10, null);
            Check(q.HG.Summaries - hsum >= 10, "#155: with QuietSampling off the host reads it every second as before (" + (q.HG.Summaries - hsum) + " in 10 s)");
            hsum = q.HG.Summaries; q.H.QuietSampling = true; FeatureSwitches.Set("quietsample", false); q.Step(10, null); FeatureSwitches.Set("quietsample", true);
            Check(q.HG.Summaries - hsum >= 10, "#155: and with the 'quietsample' switch off (" + (q.HG.Summaries - hsum) + " in 10 s)");
            q.Step(8, null);
            // a flag changes on the host
            hr = q.HG.FlagReads;
            q.HG.Flags["met-the-stag-lord"] = "1";
            q.Step(1.1, null);
            Check(q.HG.FlagReads - hr >= 1, "#155: a flag changed on the host is read again within a second");
            q.Step(0.9, null);
            Check(q.CG.Flags.ContainsKey("met-the-stag-lord") && q.CG.Flags.Count == q.HG.Flags.Count, "#155: and reaches the client within 2 s");
            q.HG.Flags["0123456789abcdef0123456789ab0007"] = "42"; q.Step(2, null);
            Check(q.CG.Flags["0123456789abcdef0123456789ab0007"] == "42", "#155: a changed value reaches the client within 2 s");
            q.HG.Flags.Remove("met-the-stag-lord"); q.Step(2, null);
            Check(!q.CG.Flags.ContainsKey("met-the-stag-lord"), "#155: a flag gone on the host is gone on the client within 2 s");
            // a flag changes on the client only: put back
            int copied = q.C.FlagsCopied;
            q.CG.Flags["only-here"] = "1"; q.Step(2, null);
            Check(!q.CG.Flags.ContainsKey("only-here") && q.C.FlagsCopied > copied, "#155: a flag set on the client only is still cleared to match the host within 2 s");
            hr = q.HG.FlagReads; cr = q.CG.FlagReads;
            q.Step(20, null);
            Check(q.HG.FlagReads - hr <= 1 && q.CG.FlagReads - cr <= 2, "#155: quiet again afterwards (host " + (q.HG.FlagReads - hr) + " reads, client " + (q.CG.FlagReads - cr) + " in 20 s)");
            // the dictionaries the game handed out for the state summary are kept, not copied: nobody may change them
            Check(q.HG.Handed.Count >= 10 && q.CG.Handed.Count >= 10 && q.HG.AllUntouched() && q.CG.AllUntouched(), "#155: no state summary the game handed out was changed afterwards (host " + q.HG.Handed.Count + ", client " + q.CG.Handed.Count + " summaries)");
            Check(!q.HG.Logs.Concat(q.CG.Logs).Any(l => l.Contains("same object twice")), "#155: the stand-in game's summaries are new objects, so none had to be copied");
            Check(q.C.LastStateCheck.StartsWith("State check: in step"), "#155: the state check still passes (" + q.C.LastStateCheck + ")");
            q.HG.Digest["party.key3"] = "changed"; q.Step(12, null);
            Check(q.C.LastStateCheck.Contains("party.key3") || q.CG.Logs.Any(l => l.Contains("party.key3")), "#155: and still reports a value that differs (" + q.C.LastStateCheck + ")");
        }
        finally { q.Stop(); }

        if (Bytes == null) return;
        long eh, ec, fh, fc;
        var empty = new Quiet(0, 0);
        try { empty.Measure(out eh, out ec); } finally { empty.Stop(); }
        var full = new Quiet(800, 150);
        try { full.Measure(out fh, out fc); } finally { full.Stop(); }
        Console.WriteLine("info [flagsig] quiet session, session code only (without the stand-in game's own summary), per second: empty host " + (eh / 1024) + " KB, client " + (ec / 1024)
            + " KB; with 800 flags and 150 summary values host " + (fh / 1024) + " KB (+" + ((fh - eh) / 1024) + "), client " + (fc / 1024) + " KB (+" + ((fc - ec) / 1024) + ")");
        // Before #155: +54 KB/s on the host and +63 KB/s on the client. What is left is mostly the summary sent and compared
        // every 5 s, where the stand-in game's "story.flags" is a 28 KB text (the real game sends a short fingerprint).
        Check(fh - eh < QuietBudget && fc - ec < QuietBudget, "#155: 800 flags and 150 summary values add under " + (QuietBudget / 1024) + " KB/s on each copy in a quiet session (host +" + ((fh - eh) / 1024) + ", client +" + ((fc - ec) / 1024) + " KB/s; it was +54 and +63)");
    }
    const long QuietBudget = 40 * 1024;
}
