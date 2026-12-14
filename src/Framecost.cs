using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    // Thread "framecost" (issue #28): what the mod costs per frame, and what it sends (game-free).
    //
    // Begin/End pairs (or Lap: one clock read per part for a run of parts) around each part of the mod's frame (the session's update and its snapshot, apply, digest and
    // belongings steps; each part tick of GameBridge.Tick) add the time to a slot: calls, total, worst call, and
    // calls over 1 / 4 / 16 ms. FrameEnd (once per frame, after the mod's update) adds up the frame's "top" slots
    // (the containers: session, bridge) and keeps the worst frame and which part was the largest in it. Sent and
    // Received count bytes and messages per message type (the first byte of every encoded message).
    // Everything sits in fixed arrays: Begin, End, FrameEnd, Sent and Received allocate nothing. Text is only made by
    // WindowLine (one log line every five minutes) and Report (the table for "Save my logs" and the bot's "perf").
    // Main thread only. No game, Unity or Steam types here, so the tests run without the game.
    public static class Framecost
    {
        public const int MaxSlots = 64;
        /// <summary>A Begin while switched off: End ignores it.</summary>
        public const long Off = long.MinValue;

        static readonly string[] _names = new string[MaxSlots];
        static readonly bool[] _top = new bool[MaxSlots];
        static readonly bool[] _outside = new bool[MaxSlots];   // #156: hook entry points, timed outside the mod's own frame
        static int _used;

        // Since start or Reset ("perf-reset").
        static readonly long[] _calls = new long[MaxSlots], _ticks = new long[MaxSlots], _max = new long[MaxSlots];
        static readonly long[] _over1 = new long[MaxSlots], _over4 = new long[MaxSlots], _over16 = new long[MaxSlots];
        // Since the last WindowLine.
        static readonly long[] _wCalls = new long[MaxSlots], _wTicks = new long[MaxSlots], _wMax = new long[MaxSlots];
        // This frame.
        static readonly long[] _fTicks = new long[MaxSlots];
        static int _fPairs;

        static long _frames, _frameTicks, _worstFrame, _framesOver1, _framesOver4, _framesOver16, _pairs;   // _pairs: timings (End or Lap calls)
        static int _worstFramePart = -1;
        static long _wFrames, _wFrameTicks, _wWorstFrame;
        static int _wWorstFramePart = -1;

        // #156: the worst frame in play and the worst around a load (or outside a game), each with its largest part and
        // whether the collector ran while the mod did. Index 0 = in play, 1 = around loads. Three spans: since start or
        // Reset, since the last WindowLine, since the last TakeMinute (the soak's sample).
        static readonly long[] _worst2 = new long[2], _wWorst2 = new long[2], _mWorst2 = new long[2];
        static readonly int[] _worst2Part = { -1, -1 }, _wWorst2Part = { -1, -1 }, _mWorst2Part = { -1, -1 };
        static readonly bool[] _worst2Gc = new bool[2], _wWorst2Gc = new bool[2], _mWorst2Gc = new bool[2];
        static long _gcFrames, _gcFrameTicks, _wGcFrames, _wGcFrameTicks, _mGcFrames;
        static long _mFrames, _mFrameTicks;
        // Soak 2026-12-14: the minute's worst in-play frame also keeps the largest part inside its largest part
        // ("session.messages" -> "session.messages.game"), when it ended on the wall clock (so the copies of one machine
        // can be laid side by side: a stall on every copy at once is the machine, not the mod), and how many in-play
        // frames took a second or more.
        static int _mWorstSub = -1;
        static double _mWorstUtc;
        static long _mLongFrames;
        /// <summary>Tests: the wall clock in seconds since 1970 (null: DateTime.UtcNow). Read only when a frame is the minute's worst in play.</summary>
        public static Func<double> WallClock;
        static readonly long Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks;
        static double WallNow() { return WallClock != null ? WallClock() : (DateTime.UtcNow.Ticks - Epoch) / (double)TimeSpan.TicksPerSecond; }
        static int _lastCollections = -1;
        // Heap growth while a top slot ran (AllocBegin/AllocEnd), summed when no collection happened in between.
        static readonly long[] _allocBytes = new long[MaxSlots];
        static long _mAllocBytes, _aHeap = -1;
        static int _aCollections;
        static bool _fCollected, _fAllocUsed;

        static readonly long[] _sentBytes = new long[256], _sentMsgs = new long[256], _recvBytes = new long[256], _recvMsgs = new long[256];
        static readonly long[] _wSentBytes = new long[256], _wRecvBytes = new long[256];

        /// <summary>Switched off: Begin returns Off and nothing is counted (FrameEnd, Sent, Received do nothing).</summary>
        public static bool Enabled = true;

        /// <summary>Tests: a fake clock in ticks (null: Stopwatch.GetTimestamp).</summary>
        public static Func<long> Clock;
        /// <summary>Ticks per second of the clock (tests set it with Clock).</summary>
        public static long TicksPerSecond = Stopwatch.Frequency;
        /// <summary>What one Begin/End pair costs on this machine, in ticks (Calibrate); for the report's "meter" line.</summary>
        public static double PairTicks;
        /// <summary>Tests: the managed heap in use (null: GC.GetTotalMemory(false)) and the collections so far (null: GC.CollectionCount(0)).</summary>
        public static Func<long> Heap;
        public static Func<int> Collections;
        /// <summary>Off: AllocBegin/AllocEnd read nothing (the "alloc" figures stay 0 and a collector frame is told from FrameEnd's count alone).</summary>
        public static bool MeasureAlloc = true;

        // The session's own slots (Session.cs is game-free, like this file). The game layer registers its parts.
        public static readonly int Session = Register("session", true);
        public static readonly int Bridge = Register("bridge", true);
        public static readonly int Snapshot = Register("session.snapshot");
        public static readonly int Apply = Register("session.apply");
        public static readonly int Belongings = Register("session.belongings");
        public static readonly int Digest = Register("session.digest");
        public static readonly int Handle = Register("session.messages");

        /// <summary>A slot's number for a name (the same number for the same name). Top slots are the ones a frame's
        /// total is made of; the others are parts inside them. Call once (a static field), not per frame.</summary>
        public static int Register(string name, bool top = false, bool outside = false)
        {
            for (int i = 0; i < _used; i++) if (_names[i] == name) return i;
            if (_used >= MaxSlots) return MaxSlots - 1;   // the last slot takes the overflow
            _names[_used] = name;
            _top[_used] = top;
            _outside[_used] = outside && !top;
            return _used++;
        }

        /// <summary>A slot for a hook's entry point (#156): timed and listed, but not part of the mod's frame (the game
        /// calls hooks inside its own frame), so it is neither in a frame's total nor its "largest part".</summary>
        public static int RegisterHook(string name) { return Register(name, false, true); }

        static long HeapNow() { return Heap != null ? Heap() : GC.GetTotalMemory(false); }
        static int CollectionsNow() { return Collections != null ? Collections() : GC.CollectionCount(0); }

        /// <summary>Before a top slot's work (session, bridge): notes the heap in use and the collection count.</summary>
        public static void AllocBegin()
        {
            if (!Enabled || !MeasureAlloc) { _aHeap = -1; return; }
            _aCollections = CollectionsNow();
            _aHeap = HeapNow();
        }

        /// <summary>After the top slot's work: the heap's growth is added to the slot when no collection ran in
        /// between; when one did, the frame is marked "collector ran".</summary>
        public static void AllocEnd(int topSlot)
        {
            if (_aHeap < 0 || !Enabled || topSlot < 0 || topSlot >= MaxSlots) { _aHeap = -1; return; }
            _fAllocUsed = true;
            if (CollectionsNow() != _aCollections) _fCollected = true;
            else
            {
                long grown = HeapNow() - _aHeap;
                if (grown > 0) { _allocBytes[topSlot] += grown; _mAllocBytes += grown; }
            }
            _aHeap = -1;
        }

        static long Now() { return Clock != null ? Clock() : Stopwatch.GetTimestamp(); }

        public static long Begin() { return Enabled ? Now() : Off; }

        public static void End(int slot, long start)
        {
            if (start == Off || !Enabled || slot < 0 || slot >= MaxSlots) return;
            long d = Now() - start;
            Add(slot, d < 0 ? 0 : d);
        }

        /// <summary>One clock read for a run of parts: adds the time since `mark` to the slot and moves `mark` to now
        /// (half the cost of a Begin/End pair per part). Start the run with mark = Begin().</summary>
        public static void Lap(int slot, ref long mark)
        {
            if (mark == Off || !Enabled || slot < 0 || slot >= MaxSlots) return;
            long now = Now();
            long d = now - mark;
            mark = now;
            Add(slot, d < 0 ? 0 : d);
        }

        static void Add(int slot, long d)
        {
            _calls[slot]++; _ticks[slot] += d; if (d > _max[slot]) _max[slot] = d;
            _wCalls[slot]++; _wTicks[slot] += d; if (d > _wMax[slot]) _wMax[slot] = d;
            long ms = TicksPerSecond / 1000;
            if (d > ms) { _over1[slot]++; if (d > 4 * ms) { _over4[slot]++; if (d > 16 * ms) _over16[slot]++; } }
            _fTicks[slot] += d;
            _fPairs++;
        }

        /// <summary>Once per frame, after the mod's own update: closes the frame (counted as a frame in play, collector unknown).</summary>
        public static void FrameEnd() { FrameEnd(true, -1); }

        /// <summary>Once per frame, after the mod's own update: closes the frame. inPlay: in a game and no loading
        /// screen in the last few seconds (the caller decides); collections: the runtime's collection count now
        /// (-1: unknown). A frame counts as "collector ran" when a collection happened inside a top slot
        /// (AllocBegin/AllocEnd), or, where those are not used, when the count rose since the last frame.</summary>
        public static void FrameEnd(bool inPlay, int collections)
        {
            if (!Enabled) { _fCollected = _fAllocUsed = false; return; }
            long total = 0, biggest = -1;
            int part = -1;
            for (int i = 0; i < _used; i++)
            {
                long t = _fTicks[i];
                if (t == 0) continue;
                if (_top[i]) total += t;
                else if (!_outside[i] && t > biggest) { biggest = t; part = i; }
            }
            if (inPlay && total > _mWorst2[0])
            {
                _mWorstSub = SubPart(part);
                try { _mWorstUtc = WallNow(); } catch (Exception) { _mWorstUtc = 0; }
            }
            if (inPlay && total >= TicksPerSecond) _mLongFrames++;
            Array.Clear(_fTicks, 0, _used);
            bool collected = _fCollected;
            if (collections >= 0)
            {
                if (!_fAllocUsed && _lastCollections >= 0 && collections > _lastCollections) collected = true;
                _lastCollections = collections;
            }
            _fCollected = _fAllocUsed = false;
            if (collected) { _gcFrames++; _gcFrameTicks += total; _wGcFrames++; _wGcFrameTicks += total; _mGcFrames++; }
            _mFrames++; _mFrameTicks += total;
            int w = inPlay ? 0 : 1;
            if (total > _worst2[w]) { _worst2[w] = total; _worst2Part[w] = part; _worst2Gc[w] = collected; }
            if (total > _wWorst2[w]) { _wWorst2[w] = total; _wWorst2Part[w] = part; _wWorst2Gc[w] = collected; }
            if (total > _mWorst2[w]) { _mWorst2[w] = total; _mWorst2Part[w] = part; _mWorst2Gc[w] = collected; }
            _frames++; _frameTicks += total; _pairs += _fPairs;
            _wFrames++; _wFrameTicks += total;
            _fPairs = 0;
            long ms = TicksPerSecond / 1000;
            if (total > ms) { _framesOver1++; if (total > 4 * ms) { _framesOver4++; if (total > 16 * ms) _framesOver16++; } }
            if (total > _worstFrame) { _worstFrame = total; _worstFramePart = part; }
            if (total > _wWorstFrame) { _wWorstFrame = total; _wWorstFramePart = part; }
        }

        /// <summary>The largest part timed inside `part` this frame (a slot named "&lt;part&gt;.something"), or -1. The
        /// parent's time holds its parts' time, so the "largest part" of a frame is always the parent; this names the one
        /// inside it. Called only for a frame that is the minute's worst in play, before the frame's times are cleared.</summary>
        static int SubPart(int part)
        {
            if (part < 0) return -1;
            string prefix = _names[part] + ".";
            long best = 0; int sub = -1;
            for (int i = 0; i < _used; i++)
                if (i != part && _fTicks[i] > best && !_top[i] && !_outside[i] && _names[i].StartsWith(prefix, StringComparison.Ordinal)) { best = _fTicks[i]; sub = i; }
            return sub;
        }

        /// <summary>An encoded message this copy sent (once per connection it went to).</summary>
        public static void Sent(byte[] data)
        {
            if (!Enabled || data == null || data.Length == 0) return;
            int t = data[0];
            _sentBytes[t] += data.Length; _sentMsgs[t]++; _wSentBytes[t] += data.Length;
        }

        /// <summary>An encoded message this copy received.</summary>
        public static void Received(byte[] data)
        {
            if (!Enabled || data == null || data.Length == 0) return;
            int t = data[0];
            _recvBytes[t] += data.Length; _recvMsgs[t]++; _wRecvBytes[t] += data.Length;
        }

        /// <summary>Clears everything counted (bot "perf-reset"). The slots stay registered.</summary>
        public static void Reset()
        {
            Array.Clear(_calls, 0, MaxSlots); Array.Clear(_ticks, 0, MaxSlots); Array.Clear(_max, 0, MaxSlots);
            Array.Clear(_over1, 0, MaxSlots); Array.Clear(_over4, 0, MaxSlots); Array.Clear(_over16, 0, MaxSlots);
            Array.Clear(_fTicks, 0, MaxSlots);
            _frames = _frameTicks = _worstFrame = _framesOver1 = _framesOver4 = _framesOver16 = _pairs = 0;
            _worstFramePart = -1; _fPairs = 0;
            for (int w = 0; w < 2; w++) { _worst2[w] = _mWorst2[w] = 0; _worst2Part[w] = _mWorst2Part[w] = -1; _worst2Gc[w] = _mWorst2Gc[w] = false; }
            _gcFrames = _gcFrameTicks = _mGcFrames = _mFrames = _mFrameTicks = _mAllocBytes = 0;
            _mWorstSub = -1; _mWorstUtc = 0; _mLongFrames = 0;
            _lastCollections = -1; _aHeap = -1; _fCollected = _fAllocUsed = false;
            Array.Clear(_allocBytes, 0, MaxSlots);
            Array.Clear(_sentBytes, 0, 256); Array.Clear(_sentMsgs, 0, 256); Array.Clear(_recvBytes, 0, 256); Array.Clear(_recvMsgs, 0, 256);
            ResetWindow();
        }

        static void ResetWindow()
        {
            Array.Clear(_wCalls, 0, MaxSlots); Array.Clear(_wTicks, 0, MaxSlots); Array.Clear(_wMax, 0, MaxSlots);
            _wFrames = _wFrameTicks = _wWorstFrame = 0; _wWorstFramePart = -1;
            for (int w = 0; w < 2; w++) { _wWorst2[w] = 0; _wWorst2Part[w] = -1; _wWorst2Gc[w] = false; }
            _wGcFrames = _wGcFrameTicks = 0;
            Array.Clear(_wSentBytes, 0, 256); Array.Clear(_wRecvBytes, 0, 256);
        }

        /// <summary>Times `pairs` real Begin/End pairs (into the last slot, cleared again) and keeps the cost of one
        /// in PairTicks. Call outside a frame's timings (it clears the frame's counts of that slot).</summary>
        public static double Calibrate(int pairs = 2000)
        {
            if (pairs <= 0) return PairTicks;
            bool was = Enabled; Enabled = true;
            int s = MaxSlots - 1;
            long c = _calls[s], t = _ticks[s], m = _max[s], o1 = _over1[s], o4 = _over4[s], o16 = _over16[s], wc = _wCalls[s], wt = _wTicks[s], wm = _wMax[s], ft = _fTicks[s];
            int fp = _fPairs;
            long start = Now();
            for (int i = 0; i < pairs; i++) End(s, Begin());
            long spent = Now() - start;
            _calls[s] = c; _ticks[s] = t; _max[s] = m; _over1[s] = o1; _over4[s] = o4; _over16[s] = o16; _wCalls[s] = wc; _wTicks[s] = wt; _wMax[s] = wm; _fTicks[s] = ft;
            _fPairs = fp;
            Enabled = was;
            PairTicks = (double)spent / pairs;
            return PairTicks;
        }

        // ---------------------------------------------------------------- text (allocates; every few minutes only)

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string Ms(double ticks) { return (ticks * 1000.0 / TicksPerSecond).ToString("0.000", Inv); }
        static string Us(double ticks) { return (ticks * 1e6 / TicksPerSecond).ToString("0.0", Inv); }
        static string Name(int slot) { return slot >= 0 && slot < _used ? _names[slot] : "-"; }
        static string TypeName(int t) { return Enum.IsDefined(typeof(MsgType), (byte)t) ? ((MsgType)t).ToString() : "type" + t; }
        static string Kb(long bytes) { return (bytes / 1024.0).ToString("0.0", Inv); }

        /// <summary>"worst in play 38.000 ms (session.digest, collector ran), worst around loads 610.000 ms (session.messages)".</summary>
        static string Worst2(long[] worst, int[] part, bool[] gc)
        {
            var sb = new StringBuilder();
            for (int w = 0; w < 2; w++)
            {
                sb.Append(w == 0 ? "worst in play " : ", worst around loads ");
                if (worst[w] <= 0) { sb.Append('-'); continue; }
                sb.Append(Ms(worst[w])).Append(" ms");
                string why = (part[w] >= 0 ? Name(part[w]) : "") + (gc[w] ? (part[w] >= 0 ? ", " : "") + "collector ran" : "");
                if (why != "") sb.Append(" (").Append(why).Append(')');
            }
            return sb.ToString();
        }

        /// <summary>The soak's sample (#156): the mod's frame cost since the last call, as levels
        /// (mod.avg_ms, mod.worst_play_ms, mod.worst_play_gc, mod.worst_load_ms, mod.frames, mod.gc_frames,
        /// mod.alloc_kb; the worst in-play frame's largest part as the key "mod.worst_play_part.&lt;name&gt;" = 1), and
        /// the bytes sent and received so far as counters (net.sent_kb, net.recv_kb). Then starts a new span.
        /// Nothing is added while the meter is switched off.</summary>
        public static void TakeMinute(Dictionary<string, double> sample)
        {
            if (sample == null || !Enabled) return;
            sample["mod.frames"] = _mFrames;
            sample["mod.avg_ms"] = _mFrames > 0 ? Math.Round(_mFrameTicks * 1000.0 / TicksPerSecond / _mFrames, 4) : 0;
            sample["mod.worst_play_ms"] = Math.Round(_mWorst2[0] * 1000.0 / TicksPerSecond, 2);
            sample["mod.worst_play_gc"] = _mWorst2Gc[0] ? 1 : 0;
            if (_mWorst2[0] > 0 && _mWorst2Part[0] >= 0) sample["mod.worst_play_part." + Name(_mWorst2Part[0])] = 1;
            if (_mWorst2[0] > 0 && _mWorstSub >= 0) sample["mod.worst_play_sub." + Name(_mWorstSub)] = 1;
            if (_mWorst2[0] > 0 && _mWorstUtc > 0) sample["mod.worst_play_utc"] = Math.Round(_mWorstUtc, 3);
            sample["mod.play_frames_over_1s"] = _mLongFrames;
            sample["mod.worst_load_ms"] = Math.Round(_mWorst2[1] * 1000.0 / TicksPerSecond, 2);
            sample["mod.gc_frames"] = _mGcFrames;
            sample["mod.alloc_kb"] = Math.Round(_mAllocBytes / 1024.0, 1);
            long sent = 0, recv = 0;
            for (int t = 0; t < 256; t++) { sent += _sentBytes[t]; recv += _recvBytes[t]; }
            sample["net.sent_kb"] = Math.Round(sent / 1024.0, 1);
            sample["net.recv_kb"] = Math.Round(recv / 1024.0, 1);
            for (int w = 0; w < 2; w++) { _mWorst2[w] = 0; _mWorst2Part[w] = -1; _mWorst2Gc[w] = false; }
            _mFrames = _mFrameTicks = _mGcFrames = _mAllocBytes = 0;
            _mWorstSub = -1; _mWorstUtc = 0; _mLongFrames = 0;
        }

        /// <summary>Frames counted since the last WindowLine (0: nothing to say).</summary>
        public static long WindowFrames { get { return _wFrames; } }

        /// <summary>One line for the last `seconds`, then starts a new window:
        /// "mod frame cost last 5 min: avg X ms, worst Y ms (part Z); top: a 0.12, b 0.05, c 0.01 ms/frame; net ...".</summary>
        public static string WindowLine(double seconds)
        {
            var sb = new StringBuilder();
            double minutes = seconds / 60.0;
            sb.Append("mod frame cost last ").Append(minutes >= 1 ? minutes.ToString("0.#", Inv) + " min" : seconds.ToString("0", Inv) + " s").Append(": ");
            if (_wFrames == 0) sb.Append("no frames counted");
            else
            {
                sb.Append("avg ").Append(Ms((double)_wFrameTicks / _wFrames)).Append(" ms, ").Append(Worst2(_wWorst2, _wWorst2Part, _wWorst2Gc));
                sb.Append(", ").Append(_wFrames).Append(" frames");
                if (_wGcFrames > 0) sb.Append(", collector ran in ").Append(_wGcFrames).Append(" (").Append(Ms(_wGcFrameTicks)).Append(" ms of mod time in them)");
                sb.Append("; top:");
                var parts = Enumerable.Range(0, _used).Where(i => !_top[i] && !_outside[i] && _wTicks[i] > 0).OrderByDescending(i => _wTicks[i]).Take(5).ToList();
                if (parts.Count == 0) sb.Append(" -");
                for (int k = 0; k < parts.Count; k++)
                    sb.Append(k == 0 ? " " : ", ").Append(Name(parts[k])).Append(' ').Append(Ms((double)_wTicks[parts[k]] / _wFrames));
                sb.Append(" ms/frame");
            }
            long sent = _wSentBytes.Sum(), recv = _wRecvBytes.Sum();
            if (sent + recv > 0 && minutes > 0)
            {
                int topType = Enumerable.Range(0, 256).OrderByDescending(t => _wSentBytes[t] + _wRecvBytes[t]).First();
                sb.Append("; net ").Append(Kb((long)(sent / minutes))).Append(" KB/min sent, ").Append(Kb((long)(recv / minutes))).Append(" KB/min received, most ")
                    .Append(TypeName(topType)).Append(' ').Append(((_wSentBytes[topType] + _wRecvBytes[topType]) * 100 / (sent + recv)).ToString(Inv)).Append('%');
            }
            Clickfeel clicks = Clickfeel.Current;   // #472
            if (clicks != null && clicks.Orders > 0) sb.Append("; ").Append(clicks.Line());
            ResetWindow();
            return sb.ToString();
        }

        /// <summary>The full table since start or Reset, one row per slot and per message type.</summary>
        public static string Report()
        {
            var sb = new StringBuilder();
            string nl = Environment.NewLine;
            sb.Append("Mod frame cost (").Append(Enabled ? "on" : "off").Append("): ").Append(_frames).Append(" frames");
            if (_frames > 0)
                sb.Append(", avg ").Append(Ms((double)_frameTicks / _frames)).Append(" ms, ").Append(Worst2(_worst2, _worst2Part, _worst2Gc))
                    .Append(", frames over 1/4/16 ms: ").Append(_framesOver1).Append('/').Append(_framesOver4).Append('/').Append(_framesOver16);
            sb.Append(nl);
            if (_frames > 0)
            {
                sb.Append("  collector ran while the mod did in ").Append(_gcFrames).Append(" frame(s), ").Append(Ms(_gcFrameTicks)).Append(" ms of mod time in them (a pause is charged to whichever part allocated last)").Append(nl);
                long sa = _allocBytes[Session], ba = _allocBytes[Bridge];
                if (sa + ba > 0)
                    sb.Append("  heap growth while the mod ran (frames without a collection): session ").Append((sa / _frames).ToString(Inv)).Append(" bytes/frame, bridge ")
                        .Append((ba / _frames).ToString(Inv)).Append(" bytes/frame").Append(nl);
                long hc = 0, ht = 0;
                for (int i = 0; i < _used; i++) if (_outside[i]) { hc += _calls[i]; ht += _ticks[i]; }
                if (hc > 0)
                    sb.Append("  timed hooks (inside the game's frame, not in the mod's frame total): ").Append(((double)hc / _frames).ToString("0.0", Inv)).Append(" calls/frame, ")
                        .Append(Ms((double)ht / _frames)).Append(" ms/frame").Append(nl);
            }
            if (_frames > 0 && PairTicks > 0)
                sb.Append("  meter itself: at most ~").Append(Us(PairTicks * _pairs / _frames)).Append(" us/frame (")
                    .Append(((double)_pairs / _frames).ToString("0.0", Inv)).Append(" timings, a Begin/End pair ~").Append(Us(PairTicks * 1000)).Append(" ns, a lap about half)").Append(nl);
            sb.Append("  part                          calls      avg us    max ms  ms/frame  >1ms >4ms >16ms").Append(nl);
            foreach (int i in Enumerable.Range(0, _used).Where(i => _calls[i] > 0).OrderBy(i => _top[i] ? 0 : 1).ThenByDescending(i => _ticks[i]))
                sb.Append("  ").Append((_top[i] ? "" : "  ") + _names[i]).Append(' ', Math.Max(1, 30 - _names[i].Length - (_top[i] ? 0 : 2)))
                    .Append(_calls[i].ToString(Inv).PadLeft(7)).Append(Us((double)_ticks[i] / _calls[i]).PadLeft(12)).Append(Ms(_max[i]).PadLeft(10))
                    .Append((_frames > 0 ? Ms((double)_ticks[i] / _frames) : "-").PadLeft(10))
                    .Append(_over1[i].ToString(Inv).PadLeft(6)).Append(_over4[i].ToString(Inv).PadLeft(5)).Append(_over16[i].ToString(Inv).PadLeft(6)).Append(nl);
            long sent = _sentBytes.Sum(), recv = _recvBytes.Sum();
            if (sent + recv > 0)
            {
                sb.Append("  message type        sent msgs   sent KB  recv msgs   recv KB  share").Append(nl);
                foreach (int t in Enumerable.Range(0, 256).Where(t => _sentMsgs[t] + _recvMsgs[t] > 0).OrderByDescending(t => _sentBytes[t] + _recvBytes[t]))
                    sb.Append("  ").Append(TypeName(t).PadRight(18)).Append(_sentMsgs[t].ToString(Inv).PadLeft(10)).Append(Kb(_sentBytes[t]).PadLeft(10))
                        .Append(_recvMsgs[t].ToString(Inv).PadLeft(11)).Append(Kb(_recvBytes[t]).PadLeft(10))
                        .Append(((_sentBytes[t] + _recvBytes[t]) * 100 / (sent + recv)).ToString(Inv).PadLeft(6)).Append('%').Append(nl);
            }
            Clickfeel clicks = Clickfeel.Current;   // #472: from this player's order to its start on this copy
            if (clicks != null && clicks.Orders > 0) sb.Append("  ").Append(clicks.Line()).Append(nl);
            return sb.ToString();
        }

        /// <summary>Bot "perf": the frame numbers in one line (avg/worst ms, frames, the meter's own cost).</summary>
        public static string Brief()
        {
            if (_frames == 0) return "no frames counted" + (Enabled ? "" : " (switched off)");
            return "frames=" + _frames + " avg=" + Ms((double)_frameTicks / _frames) + "ms worst=" + Ms(_worstFrame) + "ms (" + Name(_worstFramePart) + ")"
                + " worst-in-play=" + Ms(_worst2[0]) + "ms" + (_worst2Gc[0] ? "(gc)" : "") + " worst-around-loads=" + Ms(_worst2[1]) + "ms gc-frames=" + _gcFrames
                + " over1ms=" + _framesOver1 + " over4ms=" + _framesOver4 + " over16ms=" + _framesOver16
                + (PairTicks > 0 ? " meter=" + Us(PairTicks * _pairs / _frames) + "us/frame" : "");
        }

        /// <summary>Tests and the bot: average cost of the top slots per frame, in milliseconds.</summary>
        public static double AverageFrameMs { get { return _frames == 0 ? 0 : _frameTicks * 1000.0 / TicksPerSecond / _frames; } }
        public static long Frames { get { return _frames; } }
        public static long Calls(int slot) { return slot >= 0 && slot < MaxSlots ? _calls[slot] : 0; }
        public static long TotalTicks(int slot) { return slot >= 0 && slot < MaxSlots ? _ticks[slot] : 0; }
        public static long MaxTicks(int slot) { return slot >= 0 && slot < MaxSlots ? _max[slot] : 0; }
        public static long Over(int slot, int ms) { return slot < 0 || slot >= MaxSlots ? 0 : ms >= 16 ? _over16[slot] : ms >= 4 ? _over4[slot] : _over1[slot]; }
        public static long WorstFrameTicks { get { return _worstFrame; } }
        /// <summary>Frames since start or Reset whose mod time was over 1, 4 or 16 ms (the same counts as the report's "frames over 1/4/16 ms").</summary>
        public static long FramesOver(int ms) { return ms >= 16 ? _framesOver16 : ms >= 4 ? _framesOver4 : _framesOver1; }
        public static string WorstFramePart { get { return Name(_worstFramePart); } }
        /// <summary>#156: the worst frame in play (true) or around loads (false) since start or Reset, its largest part, and whether the collector ran in it.</summary>
        public static long WorstTicks(bool inPlay) { return _worst2[inPlay ? 0 : 1]; }
        public static string WorstPart(bool inPlay) { return Name(_worst2Part[inPlay ? 0 : 1]); }
        public static bool WorstCollected(bool inPlay) { return _worst2Gc[inPlay ? 0 : 1]; }
        public static long CollectorFrames { get { return _gcFrames; } }
        public static long AllocBytes(int topSlot) { return topSlot >= 0 && topSlot < MaxSlots ? _allocBytes[topSlot] : 0; }
        public static long SentBytes(MsgType t) { return _sentBytes[(int)t]; }
        public static long ReceivedBytes(MsgType t) { return _recvBytes[(int)t]; }
    }

    /// <summary>
    /// #156: how big an object's own tables are, and a bound for the rate-limit tables that were never trimmed.
    /// Entries: the sum of Count over every collection field (lists, dictionaries, sets, queues; not arrays) of the
    /// object's class, instance and static, read by reflection (once a minute in a soak, on demand for the bot).
    /// Trim: drops what is older than keepSeconds, measured from the table's own newest entry (the tables use
    /// different clocks), once the table has more than `over` entries. Game-free.
    /// </summary>
    public static class ModTables
    {
        sealed class Counted { public System.Reflection.FieldInfo Field; public System.Reflection.PropertyInfo Count; }
        static readonly Dictionary<Type, List<Counted>> _byType = new Dictionary<Type, List<Counted>>();

        static List<Counted> Fields(Type type)
        {
            List<Counted> list;
            if (_byType.TryGetValue(type, out list)) return list;
            list = new List<Counted>();
            const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
            foreach (System.Reflection.FieldInfo f in type.GetFields(all))
            {
                Type ft = f.FieldType;
                if (ft.IsArray || ft == typeof(string) || !typeof(System.Collections.IEnumerable).IsAssignableFrom(ft)) continue;
                System.Reflection.PropertyInfo count = ft.GetProperty("Count", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
                if (count == null || count.PropertyType != typeof(int) || count.GetIndexParameters().Length != 0) continue;
                list.Add(new Counted { Field = f, Count = count });
            }
            _byType[type] = list;
            return list;
        }

        /// <summary>Sum of Count over the owner's collection fields; `largest` names the biggest ("_name=123").</summary>
        public static int Entries(object owner, out string largest)
        {
            largest = "";
            if (owner == null) return 0;
            int total = 0, best = -1;
            foreach (Counted c in Fields(owner.GetType()))
            {
                int n;
                try
                {
                    object table = c.Field.GetValue(c.Field.IsStatic ? null : owner);
                    if (table == null) continue;
                    n = (int)c.Count.GetValue(table, null);
                }
                catch (Exception) { continue; }
                total += n;
                if (n > best) { best = n; largest = c.Field.Name + "=" + n; }
            }
            return total;
        }

        public static int Entries(object owner) { string largest; return Entries(owner, out largest); }

        /// <summary>Soak 2026-12-14: how many of an owner's largest tables a soak sample names.</summary>
        public const int TopShown = 4;

        /// <summary>The owner's `n` largest collection fields (name, Count), largest first, then by name; empty tables left out.</summary>
        public static List<KeyValuePair<string, int>> Top(object owner, int n)
        {
            var all = new List<KeyValuePair<string, int>>();
            if (owner == null || n <= 0) return all;
            foreach (Counted c in Fields(owner.GetType()))
            {
                int count;
                try
                {
                    object table = c.Field.GetValue(c.Field.IsStatic ? null : owner);
                    if (table == null) continue;
                    count = (int)c.Count.GetValue(table, null);
                }
                catch (Exception) { continue; }
                if (count > 0) all.Add(new KeyValuePair<string, int>(c.Field.Name, count));
            }
            all.Sort((a, b) => a.Value != b.Value ? b.Value.CompareTo(a.Value) : string.CompareOrdinal(a.Key, b.Key));
            return all.Count > n ? all.GetRange(0, n) : all;
        }

        /// <summary>The default bound: a "said at" table is trimmed once it passes this many entries.</summary>
        public const int Over = 512;

        /// <summary>Drops the entries older than keepSeconds before the table's newest one, once the table has more
        /// than `over` entries. Returns how many went.</summary>
        public static int Trim<TKey>(Dictionary<TKey, float> table, float keepSeconds, int over = Over)
        {
            if (table == null || table.Count <= over) return 0;
            float newest = float.MinValue;
            foreach (var kv in table) if (kv.Value > newest) newest = kv.Value;
            List<TKey> old = null;
            foreach (var kv in table) if (kv.Value < newest - keepSeconds) (old ?? (old = new List<TKey>())).Add(kv.Key);
            if (old == null) return 0;
            foreach (TKey k in old) table.Remove(k);
            return old.Count;
        }

        /// <summary>
        /// #272: keys of the bridge's "said once" set that name one unit (an enemy put into combat, its attack factions,
        /// an order for a unit this copy does not have, a buff correction given up on). One line per unit for the whole
        /// process; once the set is past `over`, these may go: a line said again after a trim is harmless.
        /// </summary>
        public static readonly string[] UnitOnceKeyPrefixes = { "join-", "attack-", "combat-", "unknown-unit-", "audit-stuck-", "snap-unit-", "apply-unit-" };   // the last two: audit 2026-12-08 R4

        /// <summary>#272: once the set has more than `over` keys, removes those that start with one of `prefixes`. Returns how many went.</summary>
        public static int TrimOnce(HashSet<string> said, string[] prefixes, int over = Over)
        {
            if (said == null || prefixes == null || said.Count <= over) return 0;
            return said.RemoveWhere(k => k != null && prefixes.Any(p => k.StartsWith(p, StringComparison.Ordinal)));
        }

        /// <summary>
        /// #272: drops the entries of a table of tries that are spent: last tried more than keepSeconds before `now`, and
        /// not inside a give-up window (gaveUpAt negative, or at least giveUpSeconds before `now`). Such an entry would
        /// start a fresh count on its next try anyway. Returns how many went.
        /// </summary>
        public static int TrimSpent<TKey, TValue>(Dictionary<TKey, TValue> table, Func<TValue, float> last, Func<TValue, float> gaveUpAt, float now, float keepSeconds, float giveUpSeconds)
        {
            if (table == null || table.Count == 0) return 0;
            List<TKey> spent = null;
            foreach (var kv in table)
            {
                if (kv.Value == null) { (spent ?? (spent = new List<TKey>())).Add(kv.Key); continue; }
                float gave = gaveUpAt(kv.Value);
                if (now - last(kv.Value) > keepSeconds && (gave < 0f || now - gave >= giveUpSeconds)) (spent ?? (spent = new List<TKey>())).Add(kv.Key);
            }
            if (spent == null) return 0;
            foreach (TKey k in spent) table.Remove(k);
            return spent.Count;
        }

        /// <summary>Trims (as Trim) every Dictionary&lt;string, float&gt; and Dictionary&lt;int, float&gt; field of the owner whose
        /// name ends with one of `endings` ("SaidAt", "NoteAt", ...). Returns how many entries went.</summary>
        public static int TrimNamed(object owner, string[] endings, float keepSeconds, int over = Over)
        {
            if (owner == null || endings == null) return 0;
            int gone = 0;
            foreach (Counted c in Fields(owner.GetType()))
            {
                if (c.Field.IsStatic || !endings.Any(e => c.Field.Name.EndsWith(e, StringComparison.Ordinal))) continue;
                object table;
                try { table = c.Field.GetValue(owner); } catch (Exception) { continue; }
                var byText = table as Dictionary<string, float>;
                var byNumber = table as Dictionary<int, float>;
                if (byText != null) gone += Trim(byText, keepSeconds, over);
                else if (byNumber != null) gone += Trim(byNumber, keepSeconds, over);
            }
            return gone;
        }
    }
}
