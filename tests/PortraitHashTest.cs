using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using KingmakerCoop;

/// <summary>Thread "portraithash" (issue #157): portrait files hashed on a background worker. Game-free; files in a temp folder, no ports.</summary>
static class PortraitHashTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[portraithash] " + what); if (!ok) failed++; }

    public static int Run() {
        string folder = Path.Combine(Path.GetTempPath(), "cooptest-portraithash-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try { PendingThenDone(folder); Changed(folder); Unreadable(folder); Bytes(); Worker(folder); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { try { Directory.Delete(folder, true); } catch (Exception) { } }
        Console.WriteLine(failed == 0 ? "PORTRAITHASH PASSED" : "PORTRAITHASH: " + failed + " FAILED");
        return failed;
    }

    static byte[] Png(int size, int seed) {
        var b = new byte[size]; new Random(seed).NextBytes(b);
        byte[] magic = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }; Array.Copy(magic, b, 8); return b;
    }

    /// <summary>A queue whose worker runs only when the test says so (Step), on the test's own thread.</summary>
    sealed class Rig {
        public readonly PortraitHashQueue Q = new PortraitHashQueue();
        public readonly List<Action> Starts = new List<Action>();
        public readonly List<string> Reads = new List<string>();
        public double Now;
        public Rig() { Q.Start = Starts.Add; Q.Seconds = () => Now; Q.Read = path => { Reads.Add(Path.GetFileName(path)); return File.ReadAllBytes(path); }; }
        /// <summary>Runs the worker to the end of its queue.</summary>
        public void Step() { var s = Starts.ToArray(); Starts.Clear(); foreach (Action a in s) a(); }
        public PortraitFileHash Look(string path) { var i = new FileInfo(path); return Q.Look(path, i.Length, i.LastWriteTimeUtc); }
    }

    static void PendingThenDone(string folder)
    {
        string a = Path.Combine(folder, "Small.png"), b = Path.Combine(folder, "Medium.png"), text = Path.Combine(folder, "Fulllength.png");
        byte[] da = Png(3000, 1), db = Png(9000, 2);
        File.WriteAllBytes(a, da); File.WriteAllBytes(b, db); File.WriteAllText(text, "not an image at all");
        var r = new Rig();
        int v0 = r.Q.Version;
        Check(r.Look(a) == null && r.Look(b) == null && r.Q.Pending == 2 && r.Reads.Count == 0, "a file seen for the first time is 'not known yet' and nothing is read on the caller's thread");
        Check(r.Look(a) == null && r.Look(a) == null && r.Q.Pending == 2 && r.Starts.Count == 1, "asking again while it waits queues nothing more, and one worker is started for all");
        Check(r.Q.Drain() == 0 && r.Look(a) == null && r.Q.Version == v0, "nothing is known before the worker ran");
        r.Step();
        Check(r.Reads.Count == 2 && r.Reads.Count(x => x == "Small.png") == 1, "the worker read each file once (" + string.Join(", ", r.Reads.ToArray()) + ")");
        Check(r.Look(a) == null, "a finished result is not used before Drain took it in");
        Check(r.Q.Drain() == 2 && r.Q.Pending == 0 && r.Q.Version != v0, "Drain takes both results in and the version moves");
        PortraitFileHash fa = r.Look(a), fb = r.Look(b);
        Check(fa != null && fa.Hash == PortraitRules.Sha1(da) && fa.Image && fa.Length == 3000 && fb != null && fb.Hash == PortraitRules.Sha1(db), "then the file is known: the same SHA-1 and image check as on the caller's thread before");
        int v1 = r.Q.Version;
        Check(ReferenceEquals(r.Look(a), fa) && r.Starts.Count == 0 && r.Q.Version == v1 && r.Q.Drain() == 0, "an unchanged file is answered from what is known: no worker, no new version");

        Check(r.Look(text) == null, "a file that is not an image is read too");
        r.Step(); r.Q.Drain();
        PortraitFileHash ft = r.Look(text);
        Check(ft != null && !ft.Image && PortraitRules.IsHash(ft.Hash) && ft.Error == "", "and known as 'not an image' with its hash (the caller's 'own picture only')");

        string empty = Path.Combine(folder, "empty.png");
        File.WriteAllBytes(empty, new byte[0]);
        PortraitFileHash fe = r.Look(empty);
        PortraitFileHash big = r.Q.Look(Path.Combine(folder, "huge.png"), PortraitRules.MaxFileBytes + 1L, DateTime.UtcNow);
        Check(fe != null && fe.Hash == null && !fe.Image && big != null && big.Hash == null && r.Starts.Count == 0, "an empty file and one over the size limit are known at once, without a hash and without reading");

        r.Q.Clear();
        Check(r.Look(a) == null && r.Q.Pending == 1, "after Clear everything is read again");
        r.Step(); r.Q.Drain();
        Check(r.Look(a) != null && r.Q.Hashed == 4, "and known again (" + r.Q.Describe() + ")");
    }

    static void Changed(string folder)
    {
        string path = Path.Combine(folder, "changing.png");
        byte[] first = Png(2000, 3), second = Png(2500, 4);
        File.WriteAllBytes(path, first);
        var r = new Rig();
        DateTime t1 = new DateTime(2026, 11, 30, 10, 0, 0, DateTimeKind.Utc), t2 = t1.AddSeconds(5);
        Check(r.Q.Look(path, 2000, t1) == null, "queued at its first size and time");
        // The file changes before the worker gets to it; the owner sees the new size and time and asks again.
        File.WriteAllBytes(path, second);
        Check(r.Q.Look(path, 2500, t2) == null && r.Q.Pending == 1, "a file that changed while it waited is queued again (one request stays open)");
        r.Step();
        int kept = r.Q.Drain();
        PortraitFileHash f = r.Q.Look(path, 2500, t2);
        Check(kept == 1 && r.Q.Dropped == 1 && f != null && f.Hash == PortraitRules.Sha1(second) && f.Length == 2500, "the result for the old size and time is dropped, the new one is kept (" + r.Q.Describe() + ")");
        Check(r.Q.Look(path, 2000, t1) == null && r.Q.Pending == 1, "what is known answers only for exactly that size and time: another time is read again");
        r.Step(); r.Q.Drain();
        f = r.Q.Look(path, 2000, t1);
        Check(f != null && f.Hash == null && f.Error.Contains("changed"), "a file whose size is not the one asked for gives no hash (it changed under the reader): " + (f == null ? "" : f.Error));

        // Same size, new time (an edit that keeps the length).
        byte[] third = Png(2500, 5);
        File.WriteAllBytes(path, third);
        Check(r.Q.Look(path, 2500, t2.AddSeconds(1)) == null, "the same size with a new time is read again");
        r.Step(); r.Q.Drain();
        Check(r.Q.Look(path, 2500, t2.AddSeconds(1)).Hash == PortraitRules.Sha1(third), "and gets the new content's hash");
    }

    static void Unreadable(string folder)
    {
        string path = Path.Combine(folder, "locked.png");
        byte[] data = Png(1000, 6);
        File.WriteAllBytes(path, data);
        var r = new Rig();
        bool locked = true;
        r.Q.Read = p => { if (locked) throw new IOException("sharing violation for the test"); return File.ReadAllBytes(p); };
        r.Look(path); r.Step();
        Check(r.Q.Drain() == 1, "a read error is a result too");
        PortraitFileHash f = r.Look(path);
        Check(f != null && f.Hash == null && !f.Image && f.Error.Contains("sharing violation") && r.Q.Failed == 1, "an unreadable file is known without a hash and not as an image: 'own picture only', as before (" + (f == null ? "" : f.Error) + ")");
        r.Now = 10; locked = false;
        Check(r.Look(path) != null && r.Starts.Count == 0, "it is not read again at once");
        r.Now = PortraitHashQueue.RetrySeconds + 1;
        Check(r.Look(path) == null && r.Q.Pending == 1, "after " + PortraitHashQueue.RetrySeconds + " s it is read again, though its size and time are the same");
        r.Step(); r.Q.Drain();
        f = r.Look(path);
        Check(f != null && f.Hash == PortraitRules.Sha1(data) && f.Image, "and then it is known with its hash");

        // No worker can be started at all: nothing waits for ever.
        var none = new PortraitHashQueue();
        none.Start = work => { throw new InvalidOperationException("no threads for the test"); };
        var info = new FileInfo(path);
        Check(none.Look(path, info.Length, info.LastWriteTimeUtc) == null && none.Drain() == 1, "when no worker can be started the request is answered as unreadable");
        f = none.Look(path, info.Length, info.LastWriteTimeUtc);
        Check(f != null && f.Hash == null && f.Error.Contains("no background worker") && none.Pending == 0, "so the caller is not left waiting (" + (f == null ? "" : f.Error) + ")");
    }

    static void Bytes()
    {
        var r = new Rig();
        byte[] blank = Png(500, 7);
        string h;
        r.Q.RequestBytes("blank0", blank); r.Q.RequestBytes("blank0", blank); r.Q.RequestBytes("blank1", null);
        Check(!r.Q.TryBytes("blank0", out h) && r.Q.Pending == 2 && r.Starts.Count == 1, "bytes the owner already has (the game's blank images) are queued once per key");
        r.Step();
        Check(!r.Q.TryBytes("blank0", out h), "and not known before Drain");
        Check(r.Q.Drain() == 2 && r.Q.TryBytes("blank0", out h) && h == PortraitRules.Sha1(blank) && r.Q.TryBytes("blank1", out h) && h == PortraitRules.Sha1(new byte[0]) && r.Q.Pending == 0, "then their hashes are there, the same as PortraitRules.Sha1 gives");
        r.Q.RequestBytes("blank0", Png(10, 8));
        Check(r.Starts.Count == 0 && r.Q.TryBytes("blank0", out h) && h == PortraitRules.Sha1(blank), "a key that is done is not hashed again");
    }

    /// <summary>The real worker (the thread pool): six portraits of three files each, asked for the way the game's tick does.</summary>
    static void Worker(string folder)
    {
        string dir = Path.Combine(folder, "real");
        Directory.CreateDirectory(dir);
        var files = new Dictionary<string, byte[]>();
        for (int i = 0; i < 18; i++) { string p = Path.Combine(dir, "p" + i + ".png"); byte[] d = Png(200000 + i * 1000, 20 + i); File.WriteAllBytes(p, d); files[p] = d; }
        var q = new PortraitHashQueue();
        int mainThread = Thread.CurrentThread.ManagedThreadId, readsOnMain = 0, reads = 0;
        q.Read = p => { Interlocked.Increment(ref reads); if (Thread.CurrentThread.ManagedThreadId == mainThread) Interlocked.Increment(ref readsOnMain); return File.ReadAllBytes(p); };
        var watch = System.Diagnostics.Stopwatch.StartNew();
        double worstLook = 0; int rounds = 0, known = 0;
        while (known < files.Count && watch.Elapsed.TotalSeconds < 30)
        {
            rounds++; known = 0;
            q.Drain();
            foreach (var kv in files)
            {
                var info = new FileInfo(kv.Key);
                double t0 = watch.Elapsed.TotalMilliseconds;
                PortraitFileHash f = q.Look(kv.Key, info.Length, info.LastWriteTimeUtc);
                worstLook = Math.Max(worstLook, watch.Elapsed.TotalMilliseconds - t0);
                if (f != null) known++;
            }
            if (known < files.Count) Thread.Sleep(5);
        }
        bool right = files.All(kv => { var info = new FileInfo(kv.Key); PortraitFileHash f = q.Look(kv.Key, info.Length, info.LastWriteTimeUtc); return f != null && f.Image && f.Hash == PortraitRules.Sha1(kv.Value); });
        Check(known == files.Count && right, "the thread-pool worker hashes 18 files (3.7 MB) and every hash is right (" + rounds + " rounds, " + watch.Elapsed.TotalMilliseconds.ToString("0") + " ms; " + q.Describe() + ")");
        Check(reads == files.Count && readsOnMain == 0, "every file was read once, none on the asking thread");
        Console.WriteLine("      #157 here: the slowest Look on the asking thread took " + worstLook.ToString("0.00") + " ms; hashing the same 18 files on it takes about " + Time(() => { foreach (var kv in files) PortraitRules.Sha1(File.ReadAllBytes(kv.Key)); }).ToString("0") + " ms");
    }

    static double Time(Action a) { var w = System.Diagnostics.Stopwatch.StartNew(); a(); return w.Elapsed.TotalMilliseconds; }
}
