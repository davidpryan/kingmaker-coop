using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    // Issue #472 ("click feel"): how quickly this player's own orders start on this copy, and whether the host later
    // had to correct them. Game-free, so the tests run without the game.
    //
    // Read from the code (0.9.0): an order for one of this player's own party members runs on this copy at once and is
    // sent to the host (Session.OnLocalCommand: "run and sent"); the host runs it and relays it to the others, not back
    // to the sender. So there is no wait for the host; what the player can feel is (a) frames between the click and the
    // start, and (b) the corrections after it. This tracker measures both:
    //   Begin      the game layer saw this copy run and send an order for one of its own characters;
    //   Poll       every frame, the game layer says for each waiting order whether it has started (or is gone);
    //   Refused    the host refused an order for that unit;   PositionCorrected  the host's position moved it here;
    //   Tick       an order whose window (WindowFor: 1 s + two round trips) passed without a correction is confirmed.
    // A new order for the same unit closes the older one as replaced. Delays of orders given while the game was
    // paused are not sampled (the start waits for the unpause). Main thread only.
    public sealed class Clickfeel
    {
        /// <summary>How many of the newest start delays are kept (the bot's N is at most this).</summary>
        public const int Keep = 64;
        /// <summary>An order that started within this many seconds of the click counts as "started at once".</summary>
        public const double AtOnceSeconds = 0.25;
        /// <summary>An order that has not started this long after the click is no longer waited for.</summary>
        public const double StartGiveUpSeconds = 5;

        /// <summary>The copy's tracker, for the frame-cost report and the network line (null: none yet).</summary>
        public static Clickfeel Current;

        /// <summary>Seconds; tests set a fake clock.</summary>
        public Func<double> Clock = DefaultClock;
        static readonly System.Diagnostics.Stopwatch _watch = System.Diagnostics.Stopwatch.StartNew();
        static double DefaultClock() { return _watch.Elapsed.TotalSeconds; }

        sealed class Entry
        {
            public string Kind; public object Tag; public double At, StartedAt = -1; public bool Paused, Corrected, Gone;
        }

        readonly Dictionary<string, Entry> _open = new Dictionary<string, Entry>();
        readonly List<string> _ids = new List<string>();   // reused by Poll and Tick
        readonly double[] _delays = new double[Keep];
        readonly string[] _delayKinds = new string[Keep];
        int _delayCount, _delayNext;
        readonly Dictionary<string, float[]> _hostPos = new Dictionary<string, float[]>();

        public int Orders, StartedAtOnce, StartedLate, NeverStarted, Confirmed, Corrected, CorrectedRefused, CorrectedPath, CorrectedGlided, Replaced, PausedOrders;

        /// <summary>Orders still waiting for their start or for the end of their window.</summary>
        public int Open { get { return _open.Count; } }
        /// <summary>Orders that have not started yet (the game layer polls only while this is above 0).</summary>
        public int Waiting { get { int n = 0; foreach (Entry e in _open.Values) if (e.StartedAt < 0 && !e.Gone) n++; return n; } }

        /// <summary>The window after an order in which a host correction counts against it: 1 s + two round trips, 1.5-5 s.</summary>
        /// <summary>
        /// One look at an own order: 0 not started, 1 started, 2 gone without starting. The game's IsStarted first; else a
        /// unit that stood when the order was given and walks now has started it. Run A on 0.9.4: every own move order
        /// on the joined copy ended "never started", and a walk counted only for orders that are not moves, so a move
        /// whose IsStarted the game never set was missed (GUESSED cause; the rerun will tell).
        /// </summary>
        public static int StateOf(bool isStarted, bool isFinished, bool wasMoving, bool movingNow)
        {
            if (isStarted) return 1;
            if (isFinished) return 2;
            return !wasMoving && movingNow ? 1 : 0;
        }

        public static double WindowFor(double roundTripSeconds)
        {
            double rtt = double.IsNaN(roundTripSeconds) || roundTripSeconds < 0 ? 0 : roundTripSeconds;
            return Math.Max(1.5, Math.Min(5.0, 1.0 + 2 * rtt));
        }

        /// <summary>This copy ran and sent an order for its own unit. tag: whatever the game layer needs to see it start.</summary>
        public void Begin(string unitId, string kind, object tag, bool paused)
        {
            if (string.IsNullOrEmpty(unitId)) return;
            Entry old;
            if (_open.TryGetValue(unitId, out old)) { Close(old); Replaced++; }
            Orders++;
            if (paused) PausedOrders++;
            _open[unitId] = new Entry { Kind = kind ?? "", Tag = tag, At = Clock(), Paused = paused };
        }

        /// <summary>The tag of the unit's open order (null: none).</summary>
        public object TagOf(string unitId)
        {
            Entry e;
            return unitId != null && _open.TryGetValue(unitId, out e) ? e.Tag : null;
        }

        /// <summary>True while the unit's newest order is inside its window and has not been corrected.</summary>
        public bool Watching(string unitId)
        {
            Entry e;
            return unitId != null && _open.TryGetValue(unitId, out e) && !e.Corrected;
        }

        /// <summary>
        /// Every frame: state(tag) says 0 = not started yet, 1 = started, 2 = gone without starting (finished, replaced
        /// by the game). Started orders give a delay sample.
        /// </summary>
        public void Poll(Func<object, int> state)
        {
            if (_open.Count == 0 || state == null) return;
            double now = Clock();
            _ids.Clear();
            foreach (KeyValuePair<string, Entry> kv in _open) if (kv.Value.StartedAt < 0 && !kv.Value.Gone) _ids.Add(kv.Key);
            for (int i = 0; i < _ids.Count; i++)
            {
                Entry e = _open[_ids[i]];
                int s;
                try { s = state(e.Tag); } catch (Exception) { s = 2; }
                if (s == 1)
                {
                    e.StartedAt = now;
                    double delay = now - e.At;
                    if (delay <= AtOnceSeconds) StartedAtOnce++; else StartedLate++;
                    if (!e.Paused) { _delays[_delayNext] = delay; _delayKinds[_delayNext] = e.Kind; _delayNext = (_delayNext + 1) % Keep; if (_delayCount < Keep) _delayCount++; }
                }
                else if (s == 2) e.Gone = true;
                else if (now - e.At > StartGiveUpSeconds) e.Gone = true;
            }
        }

        /// <summary>The host refused an order for this unit.</summary>
        public void Refused(string unitId)
        {
            Entry e;
            if (unitId == null || !_open.TryGetValue(unitId, out e) || e.Corrected) return;
            e.Corrected = true; Corrected++; CorrectedRefused++;
        }

        /// <summary>The host's position moved this unit here (glided: smoothly, else a jump).</summary>
        public void PositionCorrected(string unitId, bool glided)
        {
            Entry e;
            if (unitId == null || !_open.TryGetValue(unitId, out e) || e.Corrected) return;
            e.Corrected = true; Corrected++; CorrectedPath++;
            if (glided) CorrectedGlided++;
        }

        /// <summary>Every frame: orders whose window is over are closed (confirmed unless corrected).</summary>
        public void Tick(double windowSeconds)
        {
            if (_open.Count == 0) return;
            double now = Clock();
            _ids.Clear();
            foreach (KeyValuePair<string, Entry> kv in _open) if (now - kv.Value.At >= windowSeconds) _ids.Add(kv.Key);
            for (int i = 0; i < _ids.Count; i++) { Close(_open[_ids[i]]); _open.Remove(_ids[i]); }
        }

        void Close(Entry e)
        {
            if (e.StartedAt < 0) { NeverStarted++; return; }
            if (!e.Corrected) Confirmed++;
        }

        /// <summary>The host's newest position of one of this player's units (for the bot's position compare).</summary>
        public void NoteHost(string unitId, float x, float z)
        {
            if (unitId == null) return;
            float[] p;
            if (!_hostPos.TryGetValue(unitId, out p)) _hostPos[unitId] = p = new float[2];
            p[0] = x; p[1] = z;
        }

        public bool HostPosition(string unitId, out float x, out float z)
        {
            float[] p;
            x = z = 0;
            if (unitId == null || !_hostPos.TryGetValue(unitId, out p)) return false;
            x = p[0]; z = p[1];
            return true;
        }

        /// <summary>Median and worst of the newest n delays (kind null: all kinds). False when there is none.</summary>
        public bool Delays(int n, string kind, out double median, out double worst, out int used)
        {
            median = worst = 0; used = 0;
            if (n <= 0) n = Keep;
            var list = new List<double>();
            for (int k = 1; k <= _delayCount && list.Count < n; k++)
            {
                int i = (_delayNext - k + Keep) % Keep;
                if (kind == null || _delayKinds[i] == kind) list.Add(_delays[i]);
            }
            if (list.Count == 0) return false;
            list.Sort();
            used = list.Count;
            median = used % 2 == 1 ? list[used / 2] : (list[used / 2 - 1] + list[used / 2]) / 2;
            worst = list[used - 1];
            return true;
        }

        static string Ms(double s) { return ((int)Math.Round(s * 1000)).ToString(CultureInfo.InvariantCulture); }

        /// <summary>"median 17 ms, worst 34 ms of 12" (or "no orders started yet").</summary>
        public string DelayText(int n, string kind = null)
        {
            double median, worst; int used;
            if (!Delays(n, kind, out median, out worst, out used)) return "no " + (kind == null ? "" : kind + " ") + "orders started yet";
            return "median " + Ms(median) + " ms, worst " + Ms(worst) + " ms of " + used;
        }

        /// <summary>The counters in one piece: "orders 25, at once 24, late 0, never started 1, confirmed 20, corrected 2 (refused 1, position 1, glided 1), replaced 3, paused 0".</summary>
        public string Counters()
        {
            return "orders " + Orders + ", at once " + StartedAtOnce + ", late " + StartedLate + ", never started " + NeverStarted
                + ", confirmed " + Confirmed + ", corrected " + Corrected + " (refused " + CorrectedRefused + ", position " + CorrectedPath + ", glided " + CorrectedGlided + ")"
                + ", replaced " + Replaced + ", paused " + PausedOrders;
        }

        /// <summary>One line for the frame-cost report and the network line ("" before the first order).</summary>
        public string Line(int n = 20)
        {
            if (Orders == 0) return "";
            return "click-to-start (own orders, last " + n + "): " + DelayText(n) + "; move " + DelayText(n, "Move") + "; " + Counters();
        }

        /// <summary>Bot "click-delay [n]": "ok: ..." with the numbers.</summary>
        public string BotAnswer(int n)
        {
            if (n <= 0 || n > Keep) n = 20;
            return "ok: last " + n + ": " + DelayText(n) + "; move " + DelayText(n, "Move") + "; " + Counters() + "; open " + Open;
        }
    }
}
