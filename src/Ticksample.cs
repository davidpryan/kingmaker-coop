using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace KingmakerCoop
{
    // Design docs/design/efficiency.md stage 4, first step: which of the bridge's many small ticks costs what.
    //
    // The frame-cost meter has one slot for the ~35 "notice" ticks together (bridge.notices, 0.5-1.3 ms a frame on the
    // host in game run C) and 64 slots in all, so it cannot name the tick that costs. This sampler times each of them
    // individually, but only in one frame of Every (16): two clock reads per tick in that frame, one compare per tick in
    // the others. The five-minute frame-cost line gets the top few ("ticks sampled: activity 41 us, clog 12 us, ...",
    // average per frame they ran in, and the worst). Main thread only; allocates nothing except Register and Line.
    public sealed class TickSampler
    {
        public const int MaxTicks = 96;
        public int Every = 16;

        readonly string[] _names = new string[MaxTicks];
        readonly long[] _ticks = new long[MaxTicks], _max = new long[MaxTicks], _calls = new long[MaxTicks];
        int _used, _frame;
        bool _on;
        long _frames;

        /// <summary>Tests: a fake clock (null: Stopwatch).</summary>
        public Func<long> Clock;
        public long TicksPerSecond = Stopwatch.Frequency;

        /// <summary>A tick's number for its name (the same number for the same name). Call once (a static field).</summary>
        public int Register(string name)
        {
            for (int i = 0; i < _used; i++) if (_names[i] == name) return i;
            if (_used >= MaxTicks) return MaxTicks - 1;
            _names[_used] = name;
            return _used++;
        }

        /// <summary>Once per frame before the ticks: whether this frame is sampled.</summary>
        public bool FrameStart(bool enabled)
        {
            _on = enabled && Every > 0 && (++_frame % Every) == 0;
            if (_on) _frames++;
            return _on;
        }

        long Now() { return Clock != null ? Clock() : Stopwatch.GetTimestamp(); }

        public long Begin() { return _on ? Now() : 0; }

        public void End(int id, long start)
        {
            if (!_on || id < 0 || id >= MaxTicks) return;
            long d = Now() - start;
            if (d < 0) d = 0;
            _ticks[id] += d; _calls[id]++;
            if (d > _max[id]) _max[id] = d;
        }

        public long SampledFrames { get { return _frames; } }

        double Us(long ticks) { return ticks * 1e6 / TicksPerSecond; }

        /// <summary>The top n ticks by time over the sampled frames, as "name avg us (worst us)"; "" with nothing sampled.</summary>
        public string Line(int n)
        {
            if (_frames == 0) return "";
            var order = new List<int>();
            for (int i = 0; i < _used; i++) if (_calls[i] > 0) order.Add(i);
            order.Sort((a, b) => _ticks[b].CompareTo(_ticks[a]));
            var inv = CultureInfo.InvariantCulture;
            var t = new StringBuilder();
            for (int k = 0; k < order.Count && k < n; k++)
            {
                int i = order[k];
                if (t.Length > 0) t.Append(", ");
                t.Append(_names[i]).Append(' ').Append(Us(_ticks[i] / _frames).ToString("0", inv)).Append(" us (worst ").Append(Us(_max[i]).ToString("0", inv)).Append(')');
            }
            return t.Length == 0 ? "" : "ticks sampled in " + _frames + " frames, per frame: " + t;
        }

        /// <summary>Starts a new window (after the five-minute line).</summary>
        public void Reset()
        {
            Array.Clear(_ticks, 0, MaxTicks); Array.Clear(_max, 0, MaxTicks); Array.Clear(_calls, 0, MaxTicks);
            _frames = 0;
        }
    }
}
