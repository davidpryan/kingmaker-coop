using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>#424: memory around each load (src/Loadmem.cs and the session's lines), and the opt-in "loadquiet" switch:
/// snapshots dropped undecoded and the game layer's work held back while a copy loads (fake game, loopback network).
/// TCP ports 12994-12995.</summary>
static class LoadmemTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[loadmem] " + what); if (!ok) failed++; }
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(4); } }

    public static int Run() {
        failed = 0;
        Readings();
        Watch();
        Defer();
        Rules();
        try { Handoff(12994, false); } catch (Exception ex) { Check(false, "the handoff with the switch off threw: " + ex); }
        try { Handoff(12995, true); } catch (Exception ex) { Check(false, "the handoff with the switch on threw: " + ex); }
        return failed;
    }

    const long MB = 1024 * 1024;

    static void Readings() {
        var r = new MemReading { Managed = 512 * MB, Collections = 120, UnityAllocated = 2100 * MB, UnityReserved = 2600 * MB, MonoHeap = 700 * MB, MonoUsed = 512 * MB, Process = 4100 * MB };
        Check(r.Text() == "managed 512 MB, collections 120, Unity allocated 2100 MB, reserved 2600 MB, Mono heap 700 MB (used 512 MB), process 4100 MB", "a reading's text names every known figure in MB (" + r.Text() + ")");
        Check(new MemReading().Text() == "not readable" && new MemReading { Managed = 3 * MB }.Text() == "managed 3 MB", "unknown figures (-1) are left out");
        MemReading b = MemReading.Basic();
        Check(b.Managed > 0 && b.Collections >= 0 && b.UnityAllocated == -1 && b.Process == -1, "Basic reads the .NET heap and collection count only");
    }

    static void Watch() {
        var w = new LoadMemWatch();
        Check(!w.Active && w.End(new MemReading(), 1) == "" && w.Loads == 0, "a watch that was not begun gives no line");
        w.Begin(new MemReading { Managed = 500 * MB, Collections = 10, UnityAllocated = 2000 * MB, Process = 4000 * MB }, 100, "the host's save");
        w.Sample(new MemReading { Managed = 900 * MB, Collections = 15, UnityAllocated = 2600 * MB });
        w.Sample(new MemReading { Managed = 700 * MB, Collections = 18, UnityAllocated = 2400 * MB });
        Check(w.Active && w.What == "the host's save", "begun: active, with what it is for");
        string line = w.End(new MemReading { Managed = 600 * MB, Collections = 22, UnityAllocated = 2300 * MB, Process = 4300 * MB }, 112.5);
        Check(line == "memory before/peak/after: managed 500/900/600 MB, Unity allocated 2000/2600/2300 MB, process 4000/4300/4300 MB; 12 collection(s) during it; 2 frame(s) sampled in 12.5 s",
            "the line gives before/peak/after per figure, the collections during the load, the frames and the time (" + line + ")");
        Check(!w.Active && w.Loads == 1 && w.LastSummary == line, "ended: the last line is kept, one load counted");
        w.Begin(new MemReading { Managed = 1 }, 0, "x"); w.Cancel();
        Check(!w.Active && w.Loads == 1, "a cancelled watch counts nothing");
    }

    static void Defer() {
        var d = new LoadDefer { ReleasePerFrame = 2, Max = 4 };
        var ran = new List<string>();
        Check(d.Run("k", () => ran.Add("now")) && ran.SequenceEqual(new[] { "now" }), "not quiet: work runs at once");
        d.Quiet = true;
        Check(!d.Run("log", () => ran.Add("log1")) && !d.Run(null, () => ran.Add("a")) && !d.Run(null, () => ran.Add("b")) && !d.Run("log", () => ran.Add("log2")),
            "quiet: work is held");
        Check(ran.Count == 1 && d.Count == 3 && d.Replaced == 1 && d.Held == 3, "a newer copy with the same key replaces the held one; unkeyed work all waits (" + d.Describe() + ")");
        Check(d.Tick() == 0 && ran.Count == 1, "nothing runs while still quiet");
        d.Run(null, () => ran.Add("c"));
        Check(d.Run(null, () => ran.Add("over")) && ran.Last() == "over" && d.Overflow == 1, "past Max, new work runs at once (nothing waits without bound)");
        d.Quiet = false;
        int first = d.Tick();
        Check(first == 2 && ran.Skip(2).SequenceEqual(new[] { "log2", "a" }), "after the load: at most 2 a frame, in their order, the newest log write in the first one's place (" + string.Join(",", ran.ToArray()) + ")");
        d.Tick();
        Check(d.Count == 0 && ran.Skip(2).SequenceEqual(new[] { "log2", "a", "b", "c" }) && d.Released == 4, "the next frame runs the rest");
        d.Quiet = true; d.Run(null, () => { throw new InvalidOperationException("boom"); }); d.Run(null, () => ran.Add("after-throw"));
        Check(d.Flush() == 2 && ran.Last() == "after-throw", "Flush runs everything held; a failing item does not stop the others");
    }

    static void Rules() {
        Check(LoadQuiet.Applies(SessionPhase.LoadingHostSave) && LoadQuiet.Applies(SessionPhase.HostLoading), "quiet while loading the host's save, and on the host out of its game");
        Check(!LoadQuiet.Applies(SessionPhase.ReceivingSave) && !LoadQuiet.Applies(SessionPhase.InStep) && !LoadQuiet.Applies(SessionPhase.Hosting) && !LoadQuiet.Applies(SessionPhase.AtMenuWaitingForSave),
            "not while the save is arriving (the game still plays), in play, or at the menu waiting");
        byte[] snap = Protocol.Encode(new Message { Type = MsgType.Snapshot, Area = "Oleg", Units = new List<UnitSnapshot>() });
        byte[] order = Protocol.Encode(new Message { Type = MsgType.Command, Command = new CommandMsg { UnitId = "u", Kind = CommandKind.Move } });
        Check(LoadQuiet.Droppable(snap) && !LoadQuiet.Droppable(order) && !LoadQuiet.Droppable(null) && !LoadQuiet.Droppable(new byte[0]), "only snapshots may be dropped undecoded");
        FeatureInfo f = FeatureSwitches.Find(FeatureSwitches.LoadQuietSwitch);
        Check(f != null && f.OptIn && !FeatureSwitches.On(FeatureSwitches.LoadQuietSwitch), "switch 'loadquiet' exists and is opt-in (off) until a game run");
    }

    /// <summary>
    /// The host sends its save and keeps sending snapshots while the joined copy has not run a frame (as when the host's
    /// snapshots are on their way when the load starts). The joined copy takes the save, starts loading, and meets the
    /// snapshots while loading. Both copies log the memory line; with the switch on the snapshots are dropped undecoded.
    /// </summary>
    static void Handoff(int port, bool quiet) {
        string tag = quiet ? "on: " : "off: ";
        bool was = FeatureSwitches.On(FeatureSwitches.LoadQuietSwitch);
        FeatureSwitches.Set(FeatureSwitches.LoadQuietSwitch, quiet);
        var hg = new FakeGame("lm-h"); var cg = new FakeGame("lm-c");
        var host = new Session(hg); host.AutoSendSaves = false;
        var c = new Session(cg);
        long fakeHeap = 400 * MB; int reads = 0;
        c.MemReader = full => { reads++; return new MemReading { Managed = fakeHeap, Collections = reads, UnityAllocated = 2 * fakeHeap, Process = full ? 4000 * MB : -1 }; };
        bool holdLoad = false;
        cg.OnLoad = () => { holdLoad = true; cg.InGame = false; };
        try {
            host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
            for (int i = 0; i < 80 && !c.Welcomed; i++) { host.Update(0.25f); c.Update(0.25f); TW.Nap(6); }
            Check(c.Welcomed, tag + "joined");
            Fast(2, host, c);
            hg.BeginSave(); host.SendLatestSave();
            for (int i = 0; i < 12; i++) { host.Update(0.25f); TW.Nap(6); }   // the save and several snapshots, the joined copy not running
            TW.Nap(100);
            int recv0 = c.SnapshotsReceived;
            var deferredRan = new List<string>();
            for (int i = 0; i < 6; i++) { c.Update(0.25f); TW.Nap(10); if (i == 2) { fakeHeap = 900 * MB; c.Deferred.Run("autonomy-write", () => deferredRan.Add("write")); } if (i == 3) fakeHeap = 700 * MB; }
            Check(cg.Loads == 1 && holdLoad && c.Phase == SessionPhase.LoadingHostSave, tag + "the joined copy took the save and is loading it (" + c.Phase + ")");
            if (quiet) {
                Check(c.SnapshotsDroppedLoading >= 5 && c.SnapshotsReceived - recv0 <= 1, tag + "the snapshots that came after the save were dropped undecoded (one may come before it; " + c.SnapshotsDroppedLoading + " dropped, " + (c.SnapshotsReceived - recv0) + " decoded)");
                Check(deferredRan.Count == 0 && c.Deferred.Count == 1 && c.LoadQuietNow, tag + "work given to the load queue waits during the load");
            } else {
                Check(c.SnapshotsDroppedLoading == 0 && c.SnapshotsReceived > recv0, tag + "the snapshots are decoded as before (" + (c.SnapshotsReceived - recv0) + ")");
                Check(deferredRan.Count == 1 && !c.LoadQuietNow, tag + "work given to the load queue runs at once");
            }
            Check(c.LoadMem.Active && c.LoadMem.What == "the host's save", tag + "the memory watch runs during the load");
            fakeHeap = 600 * MB;
            cg.InGame = true;
            Fast(3, host, c);
            string line = cg.Logs.LastOrDefault(l => l.StartsWith("Co-op: the host's save loaded in "));
            Check(line != null && line.Contains("; memory before/peak/after: managed 400/900/600 MB, Unity allocated 800/1800/1200 MB, process 4000/4000/4000 MB; ") && line.Contains(" collection(s) during it"),
                tag + "the load line carries memory before, at the peak and after (" + (line ?? "no line") + ")");
            Check(deferredRan.Count == 1 && c.Deferred.Count == 0, tag + "after the load the held work has run");
            Check(cg.Applied != null && !c.LoadQuietNow, tag + "after the load the host's snapshots are applied again");
            Check(c.MemText().StartsWith("memory now: managed 600 MB") && c.MemText().Contains("last load (1 measured): memory before/peak/after"), tag + "the bot's 'mem' text has the reading now and the last load (" + c.MemText() + ")");

            // the host's own load: out of its game, then back
            hg.InGame = false; Fast(1, host, c);
            Check(host.LoadQuietNow == quiet && host.LoadMem.Active, tag + "the host out of its game: the watch runs" + (quiet ? ", and the host is quiet" : ""));
            hg.InGame = true; Fast(1, host, c);
            Check(hg.Logs.Any(l => l.StartsWith("Co-op: back in the game after a load or the menu (") && l.Contains("; memory before/peak/after: managed ")), tag + "the host logs memory around its own load");
        } finally { c.Stop(); host.Stop(); FeatureSwitches.Set(FeatureSwitches.LoadQuietSwitch, was); }
    }
}
