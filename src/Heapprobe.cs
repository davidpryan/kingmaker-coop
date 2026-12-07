using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Run D's joined copy loaded 10 saves in 90 minutes and its live heap crept up about 25 MB/hour while the host,
    /// which loaded none, stayed flat. Switch "loadprobe" (off unless asked for): a settled heap reading (a forced
    /// collection, so it costs a hitch of up to a second) when a load starts and again some seconds after it ends, and
    /// the difference per load. The loads that keep memory show as a positive step each time; a heap that comes back
    /// shows as about 0. Game-free; the session feeds it from the same moments as the load-memory watch.
    /// </summary>
    public sealed class HeapProbe
    {
        /// <summary>Seconds after a load ends before the second reading (the area's start-up work has run by then).</summary>
        public double AfterSeconds = 8;
        /// <summary>The settled heap in bytes (null: GC.GetTotalMemory(true), a full collection). Tests set it.</summary>
        public Func<long> Settle;

        long _before = -1;
        bool _open, _pending;
        double _dueAt;
        readonly List<double> _deltas = new List<double>();

        /// <summary>Loads whose before and after were both read.</summary>
        public int Loads { get { return _deltas.Count; } }
        /// <summary>Sum of the per-load differences, MB.</summary>
        public double TotalMb { get { return _deltas.Sum(); } }
        public IList<double> DeltasMb { get { return _deltas.AsReadOnly(); } }
        public string LastLine { get; private set; } = "";
        /// <summary>True between a load's start and its second reading.</summary>
        public bool Busy { get { return _open || _pending; } }

        long Read()
        {
            try { return Settle != null ? Settle() : GC.GetTotalMemory(true); } catch (Exception) { return -1; }
        }

        /// <summary>A load starts. When the last load's second reading has not been taken yet it is taken now and returned
        /// (so the next load's "before" is that same reading); otherwise null.</summary>
        public string Begin()
        {
            long now = Read();
            string line = null;
            if (_pending) line = Close(now);
            _before = now; _open = true; _pending = false;
            return line;
        }

        /// <summary>The load has ended (wall: seconds on any steady clock).</summary>
        public void Ended(double wall)
        {
            if (!_open) return;
            _open = false; _pending = true; _dueAt = wall + AfterSeconds;
        }

        /// <summary>Every frame: the line for a load whose second reading is due, else null.</summary>
        public string Tick(double wall)
        {
            if (!_pending || wall < _dueAt) return null;
            return Close(Read());
        }

        public void Cancel() { _open = false; _pending = false; _before = -1; }

        string Close(long after)
        {
            _pending = false;
            if (_before < 0 || after < 0) { LastLine = "heap probe: a reading failed, load not counted"; return LastLine; }
            double b = _before / 1048576.0, a = after / 1048576.0, d = a - b;
            _deltas.Add(d);
            LastLine = "heap after a collection, load " + _deltas.Count.ToString(CultureInfo.InvariantCulture) + ": before " + F(b) + " MB, after " + F(a)
                + " MB (" + Sign(d) + " MB); all " + _deltas.Count.ToString(CultureInfo.InvariantCulture) + " load(s): " + Sign(TotalMb) + " MB, median " + Sign(Median()) + " MB";
            return LastLine;
        }

        double Median()
        {
            var s = _deltas.OrderBy(x => x).ToList();
            int n = s.Count;
            return n == 0 ? 0 : n % 2 == 1 ? s[n / 2] : (s[n / 2 - 1] + s[n / 2]) / 2;
        }

        static string F(double v) { return v.ToString("0", CultureInfo.InvariantCulture); }
        static string Sign(double v) { return (v >= 0 ? "+" : "-") + Math.Abs(v).ToString("0.0", CultureInfo.InvariantCulture); }

        public string Describe()
        {
            return Loads == 0 ? "no load probed yet" : Loads + " load(s) probed, " + Sign(TotalMb) + " MB in all; last: " + LastLine;
        }
    }
}
