using System;
using System.Globalization;
using System.Threading;

namespace KingmakerCoop
{
    // Thread "stallwatch" (PC run 2026-12-08, reload-state on a table of 3): the host's game stopped finishing frames for
    // 24 minutes with the process alive, and its log ended at a zone line. Nothing said whether the main thread was
    // stuck in the mod's own frame, somewhere else (the game, or one of the mod's hooks inside it), or whether lines
    // were still waiting in the log's buffer (Logfile flushes within a second). This watch runs on a thread of its own:
    // the main thread beats once a frame and names the mod's part it is in; when no beat comes for StallSeconds, the
    // watch writes one line (how long, the part, the last bot step) and flushes the log, and one more when frames come
    // back. Game-free; the game side (GameBridge.Stallwatch.cs) owns the thread and the writer.
    public sealed class Stallwatch
    {
        public const double StallSeconds = 10;

        long _beatTicks;             // Interlocked: the time of the last beat, in clock ticks
        volatile string _part = "";  // the mod's part the main thread is in now ("" outside the mod's frame)
        volatile string _step = "";  // the last bot step begun on this copy
        bool _stalled;
        double _stallFrom;
        public int Stalls;

        /// <summary>The clock, in seconds (tests: a fake one).</summary>
        public Func<double> Seconds = () => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;

        long Now() { return BitConverter.DoubleToInt64Bits(Seconds()); }

        /// <summary>Main thread, once a frame.</summary>
        public void Beat() { Interlocked.Exchange(ref _beatTicks, Now()); }

        /// <summary>Main thread: which part of the mod's frame runs now (null or "": none).</summary>
        public void Part(string name) { _part = name ?? ""; }

        /// <summary>Main thread: the bot step that starts now.</summary>
        public void Step(string text) { _step = text ?? ""; }

        /// <summary>
        /// The watch's thread, about once a second: a line to write and flush when a stall begins or ends, else null.
        /// Before the first beat nothing is watched (the game is starting).
        /// </summary>
        public string Check()
        {
            long bits = Interlocked.Read(ref _beatTicks);
            if (bits == 0) return null;
            double beat = BitConverter.Int64BitsToDouble(bits), now = Seconds();
            double silent = now - beat;
            var inv = CultureInfo.InvariantCulture;
            if (!_stalled && silent >= StallSeconds)
            {
                _stalled = true; _stallFrom = beat; Stalls++;
                string part = _part;
                return "Co-op: stall watch: no frame finished for " + silent.ToString("0", inv) + " s; the main thread is "
                    + (part.Length > 0 ? "inside the mod's frame part \"" + part + "\"" : "outside the mod's frame part (the game's own code, or a mod hook called from it)")
                    + (_step.Length > 0 ? "; last bot step: " + _step : "") + " (log flushed; one more line when frames come back)";
            }
            if (_stalled && silent < StallSeconds)
            {
                _stalled = false;
                return "Co-op: stall watch: frames again after a stall of " + (beat - _stallFrom).ToString("0", inv) + " s";
            }
            return null;
        }
    }
}
