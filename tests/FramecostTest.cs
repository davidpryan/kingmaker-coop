using System;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>Thread "framecost" (issue #28): the frame-cost meter with a fake clock, its text, and its own cost. No ports.
/// Runs after the session suites, so it first checks that their sessions were counted (the wiring in Session.cs).</summary>
static class FramecostTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[framecost] " + what); if (!ok) failed++; }

    static long _t; static int _hook;
    const long Tps = 1000000;   // fake clock: one tick = 1 us
    static void Spend(int slot, long us) { long b = Framecost.Begin(); _t += us; Framecost.End(slot, b); }

    public static int Run() {
        try { _hook = Framecost.RegisterHook("test.hook"); _sub = Framecost.Register("session.messages.game"); Wiring(); Fake(); Text(); PlayLoadsCollector(); StallKeys(); Tables(); Cost(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { Framecost.WallClock = null; Framecost.Heap = null; Framecost.Collections = null; Framecost.Clock = null; Framecost.TicksPerSecond = System.Diagnostics.Stopwatch.Frequency; Framecost.Enabled = true; Framecost.Reset(); }
        Console.WriteLine(failed == 0 ? "FRAMECOST PASSED" : "FRAMECOST: " + failed + " FAILED");
        return failed;
    }

    static int _sub;

    // Soak 2026-12-14: the host's 24.5 s frame was named only "session.messages" (the parent always outweighs its parts)
    // and no log came back. The minute's worst in-play frame now also names the part inside it, when it ended on the wall
    // clock, and how many in-play frames took a second or more.
    static void StallKeys()
    {
        Framecost.Reset(); Framecost.Enabled = true;
        Framecost.Clock = () => _t; Framecost.TicksPerSecond = Tps;
        double wall = 1797264000;   // 2026-12-14 16:00:00Z
        Framecost.WallClock = () => wall;
        // Frame 1, in play: 3 ms in the messages.
        long s0 = Framecost.Begin(); Spend(Framecost.Handle, 3000); Framecost.End(Framecost.Session, s0);
        Framecost.FrameEnd(true, 1);
        // Frame 2, in play, 5 s later on the wall clock: 24.5 s in the messages, 24.4 s of it in the game messages.
        wall += 5;
        s0 = Framecost.Begin(); long m0 = Framecost.Begin(); Spend(_sub, 24400000); _t += 100000; Framecost.End(Framecost.Handle, m0); Framecost.End(Framecost.Session, s0);
        Framecost.FrameEnd(true, 1);
        // Frame 3, around a load: 2 s, not a stall in play.
        wall += 60;
        s0 = Framecost.Begin(); Spend(Framecost.Digest, 2000000); Framecost.End(Framecost.Session, s0);
        Framecost.FrameEnd(false, 1);
        var d = new System.Collections.Generic.Dictionary<string, double>();
        Framecost.TakeMinute(d);
        Check(d["mod.worst_play_ms"] == 24500 && d.ContainsKey("mod.worst_play_part.session.messages") && d.ContainsKey("mod.worst_play_sub.session.messages.game"),
            "the worst in-play frame names its part and the part inside it: " + string.Join(" ", d.Keys.Where(k => k.StartsWith("mod.worst_play")).ToArray()));
        Check(d["mod.worst_play_utc"] == 1797264005 && d["mod.play_frames_over_1s"] == 1, "its wall-clock time and the count of in-play frames over 1 s (the load's frame is not one): "
            + d["mod.worst_play_utc"] + ", " + d["mod.play_frames_over_1s"]);
        var d2 = new System.Collections.Generic.Dictionary<string, double>();
        Framecost.TakeMinute(d2);
        Check(!d2.ContainsKey("mod.worst_play_utc") && !d2.Keys.Any(k => k.StartsWith("mod.worst_play_sub.")) && d2["mod.play_frames_over_1s"] == 0, "the next minute starts empty");
        // A frame whose largest part has no part inside it gives no sub key.
        s0 = Framecost.Begin(); Spend(Framecost.Apply, 5000); Framecost.End(Framecost.Session, s0);
        Framecost.FrameEnd(true, 1);
        var d3 = new System.Collections.Generic.Dictionary<string, double>();
        Framecost.TakeMinute(d3);
        Check(d3.ContainsKey("mod.worst_play_part.session.apply") && !d3.Keys.Any(k => k.StartsWith("mod.worst_play_sub.")), "no part inside: no sub key");
        Framecost.WallClock = null;
    }

    static void Wiring()
    {
        Check(Framecost.SentBytes(MsgType.Hello) > 0 && Framecost.ReceivedBytes(MsgType.Welcome) > 0 && Framecost.Calls(Framecost.Handle) > 0,
            "the earlier session suites' messages were counted by type, and their message handling was timed (Session.cs wiring)");
    }

    static void Fake()
    {
        Framecost.Reset(); Framecost.Enabled = true;
        Framecost.Clock = () => _t; Framecost.TicksPerSecond = Tps; _t = 1000;
        int a = Framecost.Register("test.a"), b = Framecost.Register("test.b");
        Check(Framecost.Register("test.a") == a && a != b && Framecost.Register("session", true) == Framecost.Session, "a name always gets the same slot");

        // Frame 1: session 300 us containing apply 200 us; bridge 500 us containing a 100 and b 350.
        long s0 = Framecost.Begin(); Spend(Framecost.Apply, 200); _t += 100; Framecost.End(Framecost.Session, s0);
        long b0 = Framecost.Begin(); Spend(a, 100); Spend(b, 350); _t += 50; Framecost.End(Framecost.Bridge, b0);
        Framecost.FrameEnd();
        // Frame 2: bridge 6 ms, all in a.
        b0 = Framecost.Begin(); Spend(a, 6000); Framecost.End(Framecost.Bridge, b0);
        Framecost.FrameEnd();
        // Frame 3: nothing timed.
        Framecost.FrameEnd();
        Check(Framecost.Frames == 3, "three frames counted (" + Framecost.Frames + ")");
        Check(Framecost.TotalTicks(Framecost.Session) == 300 && Framecost.TotalTicks(Framecost.Bridge) == 6500 && Framecost.TotalTicks(a) == 6100 && Framecost.Calls(a) == 2 && Framecost.MaxTicks(a) == 6000,
            "per slot: calls, total and worst call add up");
        Check(Math.Abs(Framecost.AverageFrameMs - (0.8 + 6.0) / 3) < 1e-9, "a frame's cost is its top slots only (parts inside are not counted twice): avg " + Framecost.AverageFrameMs + " ms");
        Check(Framecost.WorstFrameTicks == 6000 && Framecost.WorstFramePart == "test.a", "the worst frame and its largest part (" + Framecost.WorstFrameTicks + " us, " + Framecost.WorstFramePart + ")");
        Check(Framecost.Over(a, 1) == 1 && Framecost.Over(a, 4) == 1 && Framecost.Over(a, 16) == 0 && Framecost.Over(b, 1) == 0, "calls over 1 / 4 / 16 ms");

        Framecost.Enabled = false;
        long off = Framecost.Begin(); _t += 5000; Framecost.End(a, off); Framecost.FrameEnd(); Framecost.Sent(new byte[] { 7, 1, 2 });
        Check(off == Framecost.Off && Framecost.Calls(a) == 2 && Framecost.Frames == 3 && Framecost.SentBytes(MsgType.Snapshot) == 0, "switched off: nothing is counted");
        Framecost.Enabled = true;
        long late = Framecost.Begin(); Framecost.Enabled = false; Framecost.End(a, late); Framecost.Enabled = true;
        Check(Framecost.Calls(a) == 2, "switched off between Begin and End: not counted");

        Framecost.Sent(new byte[100]); // type 0: unknown
        var snap = new byte[1000]; snap[0] = (byte)MsgType.Snapshot;
        for (int i = 0; i < 3; i++) Framecost.Sent(snap);
        var game = new byte[50]; game[0] = (byte)MsgType.Game; Framecost.Received(game); Framecost.Received(null); Framecost.Received(new byte[0]);
        Check(Framecost.SentBytes(MsgType.Snapshot) == 3000 && Framecost.ReceivedBytes(MsgType.Game) == 50, "bytes per message type, sent and received; empty messages ignored");
        long mark = Framecost.Begin(); _t += 30; Framecost.Lap(b, ref mark); _t += 70; Framecost.Lap(b, ref mark);
        Check(Framecost.Calls(b) == 3 && Framecost.TotalTicks(b) == 450 && mark == _t, "laps: each adds the time since the last mark and moves it");
        long offMark = Framecost.Off; Framecost.Lap(b, ref offMark);
        Check(Framecost.Calls(b) == 3 && offMark == Framecost.Off, "a lap from a Begin made while switched off does nothing");
    }

    static void Text()
    {
        string report = Framecost.Report();
        Check(report.Contains("test.a") && report.Contains("session.apply") && report.Contains("Snapshot") && report.Contains("type0") && report.Contains("3 frames"),
            "the table lists the parts, the message types and the frames:\n" + report);
        string line = Framecost.WindowLine(300);
        Check(line.StartsWith("mod frame cost last 5 min: avg 2.267 ms, worst in play 6.000 ms (test.a), worst around loads -, 3 frames; top: test.a 2.033") && line.Contains("KB/min sent") && line.Contains("most Snapshot 95%"),
            "the five-minute line: " + line);
        Check(Framecost.WindowFrames == 0 && Framecost.Frames == 3, "the line starts a new window; the table's counts stay");
        Check(Framecost.WindowLine(30).StartsWith("mod frame cost last 30 s: no frames counted"), "an empty window says so: " + Framecost.WindowLine(30));
        Check(Framecost.Brief().StartsWith("frames=3 avg=2.267ms worst=6.000ms (test.a)"), "the bot's line: " + Framecost.Brief());
        Framecost.Reset();
        Check(Framecost.Frames == 0 && Framecost.Calls(Framecost.Register("test.a")) == 0 && Framecost.SentBytes(MsgType.Snapshot) == 0 && Framecost.Brief() == "no frames counted", "perf-reset clears everything");
        int overflow = -1;
        for (int i = 0; i < Framecost.MaxSlots + 5; i++) overflow = Framecost.Register("many." + i);
        Check(overflow == Framecost.MaxSlots - 1, "more names than slots: the last slot takes the rest");
    }

    // #156: in play against around loads, the collector's mark, heap growth per top slot, hook slots, the soak's keys.
    static void PlayLoadsCollector()
    {
        Framecost.Reset(); Framecost.Enabled = true;
        Framecost.Clock = () => _t; Framecost.TicksPerSecond = Tps;
        int hook = _hook;   // registered before Text() fills every slot
        // Frame 1, in play: session 2 ms, digest 1.5 ms of it. Collections 5 (the first count: no rise known yet).
        long s0 = Framecost.Begin(); Spend(Framecost.Digest, 1500); _t += 500; Framecost.End(Framecost.Session, s0);
        Framecost.FrameEnd(true, 5);
        // Frame 2, in play: 38 ms in digest and the collection count rose.
        s0 = Framecost.Begin(); Spend(Framecost.Digest, 38000); Framecost.End(Framecost.Session, s0);
        Framecost.FrameEnd(true, 6);
        // Frame 3, around a load: 610 ms in the messages, no collection.
        s0 = Framecost.Begin(); Spend(Framecost.Handle, 610000); Framecost.End(Framecost.Session, s0);
        Framecost.FrameEnd(false, 6);
        // Frame 4, in play: a hook takes 900 ms inside the game's frame; the mod's own frame is 1 ms.
        Spend(hook, 900000);
        s0 = Framecost.Begin(); Spend(Framecost.Apply, 1000); Framecost.End(Framecost.Session, s0);
        Framecost.FrameEnd(true, 6);
        Check(Framecost.WorstTicks(true) == 38000 && Framecost.WorstPart(true) == "session.digest" && Framecost.WorstCollected(true),
            "the worst frame in play, its largest part, and that the collector ran in it (" + Framecost.WorstTicks(true) + " us, " + Framecost.WorstPart(true) + ")");
        Check(Framecost.WorstTicks(false) == 610000 && Framecost.WorstPart(false) == "session.messages" && !Framecost.WorstCollected(false),
            "the worst frame around loads is kept apart (" + Framecost.WorstTicks(false) + " us, " + Framecost.WorstPart(false) + ")");
        Check(Framecost.CollectorFrames == 1, "frames in which the collection count rose: " + Framecost.CollectorFrames);
        Check(Framecost.WorstFrameTicks == 610000 && Framecost.Calls(hook) == 1 && Framecost.TotalTicks(hook) == 900000,
            "a hook's time is counted in its slot but is not part of the mod's frame or its largest part (worst frame " + Framecost.WorstFrameTicks + " us)");
        string brief = Framecost.Brief();
        Check(brief.Contains("worst-in-play=38.000ms(gc)") && brief.Contains("worst-around-loads=610.000ms") && brief.Contains("gc-frames=1"), "the bot's line has both: " + brief);
        string report = Framecost.Report();
        Check(report.Contains("worst in play 38.000 ms (session.digest, collector ran), worst around loads 610.000 ms (session.messages)") && report.Contains("collector ran while the mod did in 1 frame(s)") && report.Contains("timed hooks"),
            "the table's head says both worst frames, the collector frames and the hooks:\n" + string.Join("\n", report.Split('\n').Take(4).ToArray()));

        var d = new System.Collections.Generic.Dictionary<string, double>();
        Framecost.TakeMinute(d);
        Check(d["mod.frames"] == 4 && Math.Abs(d["mod.avg_ms"] - (2 + 38 + 610 + 1) / 4.0) < 0.001 && d["mod.worst_play_ms"] == 38 && d["mod.worst_play_gc"] == 1
            && d.ContainsKey("mod.worst_play_part.session.digest") && d["mod.worst_load_ms"] == 610 && d["mod.gc_frames"] == 1 && d.ContainsKey("net.sent_kb"),
            "the soak's keys for the minute: " + string.Join(" ", d.Select(kv => kv.Key + "=" + kv.Value).ToArray()));
        var d2 = new System.Collections.Generic.Dictionary<string, double>();
        Framecost.TakeMinute(d2);
        Check(d2["mod.frames"] == 0 && d2["mod.worst_play_ms"] == 0 && !d2.Keys.Any(k => k.StartsWith("mod.worst_play_part.")) && Framecost.WorstTicks(true) == 38000, "taking the minute starts a new one; the totals stay");

        string line = Framecost.WindowLine(300);
        Check(line.Contains("worst in play 38.000 ms (session.digest, collector ran), worst around loads 610.000 ms (session.messages), 4 frames, collector ran in 1 (38.000 ms of mod time in them); top: session.messages"),
            "the five-minute line: " + line);

        // Heap growth per top slot: counted when no collection ran in between; a collection inside marks the frame.
        Framecost.Reset();
        long heap = 1000000; int colls = 10;
        Framecost.Heap = () => heap; Framecost.Collections = () => colls;
        Framecost.AllocBegin(); s0 = Framecost.Begin(); heap += 1800; _t += 100; Framecost.End(Framecost.Session, s0); Framecost.AllocEnd(Framecost.Session);
        Framecost.AllocBegin(); s0 = Framecost.Begin(); heap += 3000; _t += 100; Framecost.End(Framecost.Bridge, s0); Framecost.AllocEnd(Framecost.Bridge);
        Framecost.FrameEnd(true, colls);
        colls++;   // a collection between the frames (the game's own): not the mod's
        Framecost.AllocBegin(); s0 = Framecost.Begin(); heap -= 500000; colls++; _t += 20000; Framecost.End(Framecost.Session, s0); Framecost.AllocEnd(Framecost.Session);
        Framecost.FrameEnd(true, colls);
        colls++;
        Framecost.AllocBegin(); s0 = Framecost.Begin(); _t += 100; Framecost.End(Framecost.Session, s0); Framecost.AllocEnd(Framecost.Session);
        Framecost.FrameEnd(true, colls);
        Check(Framecost.AllocBytes(Framecost.Session) == 1800 && Framecost.AllocBytes(Framecost.Bridge) == 3000, "heap growth per top slot (" + Framecost.AllocBytes(Framecost.Session) + ", " + Framecost.AllocBytes(Framecost.Bridge) + " bytes); a frame with a collection adds none");
        Check(Framecost.CollectorFrames == 1 && Framecost.WorstCollected(true) && Framecost.WorstTicks(true) == 20000,
            "only a collection while the mod ran marks a frame (one between frames does not): " + Framecost.CollectorFrames);
        Check(Framecost.Report().Contains("session 600 bytes/frame, bridge 1000 bytes/frame"), "the table says the growth per frame");
        Framecost.Enabled = false; Framecost.AllocBegin(); heap += 99; Framecost.AllocEnd(Framecost.Session); Framecost.Enabled = true;
        Check(Framecost.AllocBytes(Framecost.Session) == 1800, "switched off: no heap reading");
        Framecost.Heap = null; Framecost.Collections = null;
    }

    sealed class Owner
    {
        readonly System.Collections.Generic.Dictionary<string, float> _fooSaidAt = new System.Collections.Generic.Dictionary<string, float>();
        readonly System.Collections.Generic.Dictionary<int, float> _barNoteAt = new System.Collections.Generic.Dictionary<int, float>();
        readonly System.Collections.Generic.Dictionary<string, float> _other = new System.Collections.Generic.Dictionary<string, float>();
        readonly System.Collections.Generic.HashSet<string> _set = new System.Collections.Generic.HashSet<string>();
        readonly System.Collections.Generic.List<int> _list = new System.Collections.Generic.List<int>();
        static readonly System.Collections.Generic.Queue<int> _queue = new System.Collections.Generic.Queue<int>();
        string _text = "not a table"; int[] _array = new int[100];
        public System.Collections.Generic.Dictionary<string, float> Foo { get { return _fooSaidAt; } }
        public System.Collections.Generic.Dictionary<int, float> Bar { get { return _barNoteAt; } }
        public System.Collections.Generic.Dictionary<string, float> Other { get { return _other; } }
        public void Fill() { _set.Add("a"); _set.Add("b"); _list.Add(1); _queue.Clear(); _queue.Enqueue(1); if (_text.Length + _array.Length < 0) _text = ""; }
    }

    // #156: the size of an object's tables and the bound on the "said at" tables.
    static void Tables()
    {
        var o = new Owner(); o.Fill();
        string big;
        Check(ModTables.Entries(o, out big) == 4 && big == "_set=2", "entries: the sum of Count over the collection fields, sets and static ones included, arrays and strings not (" + ModTables.Entries(o) + ", largest " + big + ")");
        for (int i = 0; i < 600; i++) { o.Foo["k" + i] = i * 10f; o.Bar[i] = 5000f + i; o.Other["k" + i] = i * 10f; }
        Check(ModTables.Entries(o) == 1804, "entries follow the tables (" + ModTables.Entries(o) + ")");
        // soak 2026-12-14: the joined copies' tables grew 473 -> 2000 and only the sum was in the samples
        var top = ModTables.Top(o, 2);
        Check(top.Count == 2 && top[0].Key == "_barNoteAt" && top[1].Key == "_fooSaidAt" && top[0].Value == 600 && ModTables.Top(o, 99).Count == 6 && ModTables.Top(o, 99).Last().Key == "_queue",
            "Top: the largest tables first, ties by name, empty ones left out (" + string.Join(", ", ModTables.Top(o, 99).Select(kv => kv.Key + "=" + kv.Value).ToArray()) + ")");
        Check(ModTables.Top(null, 3).Count == 0 && ModTables.Top(o, 0).Count == 0, "Top: nothing for no owner or n 0");
        int gone = ModTables.TrimNamed(o, new[] { "SaidAt", "NoteAt" }, 1800f);
        // _fooSaidAt: newest 5990, keeps 4190..5990 = 181 entries; _barNoteAt: all within 600 s of its newest; _other: not named.
        Check(gone == 419 && o.Foo.Count == 181 && o.Foo.ContainsKey("k599") && !o.Foo.ContainsKey("k418") && o.Bar.Count == 600 && o.Other.Count == 600,
            "over 512 entries a named table loses what is older than half an hour before its own newest entry (" + gone + " gone; " + o.Foo.Count + ", " + o.Bar.Count + ", " + o.Other.Count + " left)");
        // #74: Foo (181 entries) is under the bound and must keep every entry even with a 1 s limit; Bar (600) is over it and is trimmed
        int fooBefore = o.Foo.Count;
        int gone1 = ModTables.TrimNamed(o, new[] { "SaidAt", "NoteAt" }, 1f);
        Check(fooBefore == 181 && o.Foo.Count == 181 && gone1 == 600 - o.Bar.Count && o.Bar.Count < 600 && o.Other.Count == 600, "a table under the bound is left alone, even with a 1 s limit (" + o.Foo.Count + " left; " + gone1 + " gone from the one over it)");
        var small = new System.Collections.Generic.Dictionary<string, float> { { "a", 1f }, { "b", 99999f } };
        Check(ModTables.Trim(small, 10f) == 0 && small.Count == 2 && ModTables.Trim(small, 10f, 1) == 1 && small.ContainsKey("b"), "Trim: nothing under the bound; over it the old entries go");
        // #272: the per-unit "said once" keys and the spent tries
        var said = new System.Collections.Generic.HashSet<string> { "recover-tick", "attack-guid-x", "buff+x" };
        for (int i = 0; i < 150; i++) { said.Add("join-u" + i); said.Add("attack-u" + i + "-f1,f2"); said.Add("combat-u" + i); }
        Check(ModTables.TrimOnce(said, ModTables.UnitOnceKeyPrefixes) == 0 && said.Count == 453, "TrimOnce: nothing under the bound (" + said.Count + " keys)");
        for (int i = 0; i < 20; i++) { said.Add("unknown-unit-u" + i); said.Add("audit-stuck-u" + i + "|buff"); said.Add("attack-fail-u" + i); }
        int onceGone = ModTables.TrimOnce(said, ModTables.UnitOnceKeyPrefixes);
        Check(onceGone == 511 && said.Count == 2 && said.Contains("recover-tick") && said.Contains("buff+x"), "TrimOnce: over the bound the keys that name one unit go, the others stay (" + onceGone + " gone; left: " + string.Join(", ", said.ToArray()) + ")");
        var tries = new System.Collections.Generic.Dictionary<string, float[]>
        {
            { "old", new[] { 100f, -1f } },          // last tried long ago, never given up on: spent
            { "recent", new[] { 9000f, -1f } },      // tried a minute ago: kept
            { "gaveup-old", new[] { 200f, 200f } },  // gave up long ago, window over: spent
            { "gaveup-now", new[] { 100f, 9050f } }, // inside its give-up window: kept (whatever Last says)
        };
        int triesGone = ModTables.TrimSpent(tries, t => t[0], t => t[1], 9060f, 1800f, 120f);
        Check(triesGone == 2 && tries.ContainsKey("recent") && tries.ContainsKey("gaveup-now"), "TrimSpent: tries last made over half an hour ago go unless a give-up window is running (" + triesGone + " gone; left: " + string.Join(", ", tries.Keys.ToArray()) + ")");
        var session = new Session(new RecoverFakeGame("tables"));
        Check(session.TableEntries() > 0, "a session counts its own tables (" + session.TableEntries() + " entries when new)");
    }

    static void Cost()
    {
        Framecost.Clock = null; Framecost.TicksPerSecond = System.Diagnostics.Stopwatch.Frequency; Framecost.Reset(); Framecost.Enabled = true;
        int part = Framecost.Register("test.a");
        double pair = Framecost.Calibrate(20000);
        double pairNs = pair * 1e9 / Framecost.TicksPerSecond;
        var getBytes = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
        var data = new byte[64]; data[0] = (byte)MsgType.Snapshot;
        // 1000 frames of what the game does: 2 top slots (Begin/End pairs) and 27 laps for the parts, a few messages.
        for (int i = 0; i < 2; i++) { long b = Framecost.Begin(); Framecost.End(part, b); Framecost.FrameEnd(); }   // JIT
        // The 1000 frames take about 2 ms, so one time slice lost to another process (a busy machine) could alone pass the
        // 20 us bound: the frames are timed five times and the fastest counts (noise only adds time); bytes are the most.
        double usPerFrame = double.MaxValue; long allocated = 0;
        for (int round = 0; round < 5; round++)
        {
            long b0 = getBytes != null ? (long)getBytes.Invoke(null, null) : 0;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int f = 0; f < 1000; f++)
            {
                long top = Framecost.Begin();
                long s = Framecost.Begin(); Framecost.End(Framecost.Session, s);
                long mark = Framecost.Begin();
                for (int k = 0; k < 27; k++) Framecost.Lap(part, ref mark);
                Framecost.End(Framecost.Bridge, top);
                Framecost.Sent(data); Framecost.Received(data);
                Framecost.FrameEnd();
            }
            watch.Stop();
            long b1 = getBytes != null ? (long)getBytes.Invoke(null, null) : 0;
            usPerFrame = Math.Min(usPerFrame, watch.Elapsed.TotalMilliseconds * 1000.0 / 1000);
            allocated = Math.Max(allocated, b1 - b0);
        }
        Console.WriteLine("info [framecost] one Begin/End pair ~" + pairNs.ToString("0") + " ns; 3 pairs + 27 laps + FrameEnd + 2 byte counts (as Main.OnUpdate and Tick do): " + usPerFrame.ToString("0.00") + " us per frame (fastest of 5 x 1000)"
            + (getBytes != null ? ", " + allocated + " bytes allocated over 1000 frames" : ""));
        if (getBytes != null) Check(allocated < 1024, "nothing allocated per frame (" + allocated + " bytes over 1000 frames, the counter's own boxing included)");
        Check(usPerFrame < 20, "the meter costs a few microseconds a frame at most (" + usPerFrame.ToString("0.00") + " us; issue #28 asks ~1-2 us)");
        string report = Framecost.Report();
        Check(report.Contains("meter itself"), "the table says what the meter itself costs:\n" + report.Split('\n')[1]);
    }
}
