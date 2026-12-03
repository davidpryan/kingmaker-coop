using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// #452 follow-up (switch "snapage", opt-in): how old each snapshot from the host is when it arrives on the joined
    /// copy. Every snapshot and every delta carries the host's session clock when it was made (Message.HostTime,
    /// optional trailing field since the "time" thread; deltas carry it too, #26). The two copies' session clocks are
    /// not the same, so the joined copy keeps the recent gaps "arrival here minus HostTime" (= clock difference + time
    /// on the way): their median is the clock difference plus the usual trip, taken as half the measured round trip
    /// (the median, not the smallest: the smallest gap is the quickest trip, and half the round trip is not that, so
    /// the age would come out too high by about the jitter). A snapshot's age is then its gap minus the median gap
    /// plus half the round trip: a snapshot held up on the way is older by the time it was held.
    /// Clamped to 0..MaxAge; 0 whenever the estimate is not trustworthy (too few readings, no round trip measured yet,
    /// a reading that does not make sense). Game-free.
    /// </summary>
    public sealed class Snapage
    {
        public const double MaxAge = 1.0;
        /// <summary>A gap this far from the smallest kept one is a clock that started again (host restart, load): start over.</summary>
        public const double JumpSeconds = 5.0;
        public int Window = 40, MinSamples = 3;
        /// <summary>This many readings in a row more than StepSeconds (plus the round trip) away from the median: one of
        /// the clocks lost time (a frame over a second, a load, which the session clock does not count in full); the
        /// older readings are dropped.</summary>
        public int StepReadings = 6;
        public const double StepSeconds = 0.5;
        int _high;

        readonly List<double> _gaps = new List<double>();
        double _sum;

        /// <summary>Ages handed out from a good estimate, readings judged bad (age 0), and the newest age.</summary>
        public int Good { get; private set; }
        public int Bad { get; private set; }
        public int Restarts { get; private set; }
        public double Last { get; private set; }
        public double Average { get { return Good == 0 ? 0 : _sum / Good; } }

        public void Reset() { _gaps.Clear(); _high = 0; Last = 0; }
        public void ResetCounters() { Good = 0; Bad = 0; Restarts = 0; _sum = 0; }

        readonly List<double> _sorted = new List<double>();
        double Median()
        {
            _sorted.Clear(); _sorted.AddRange(_gaps); _sorted.Sort();
            int n = _sorted.Count;
            return n == 0 ? 0 : n % 2 == 1 ? _sorted[n / 2] : (_sorted[n / 2 - 1] + _sorted[n / 2]) / 2;
        }

        /// <summary>
        /// One snapshot arrived. Returns its age in seconds (0..MaxAge; 0 when the estimate is bad).
        /// </summary>
        /// <param name="hostTime">The host's session clock when it made the snapshot (s).</param>
        /// <param name="localNow">This copy's session clock on arrival (s).</param>
        /// <param name="roundTrip">The measured round trip to the host (s); negative when not measured yet.</param>
        public double Note(double hostTime, double localNow, double roundTrip)
        {
            Last = 0;
            if (double.IsNaN(hostTime) || double.IsInfinity(hostTime) || double.IsNaN(localNow) || double.IsInfinity(localNow)) { Bad++; return 0; }
            double gap = localNow - hostTime;
            if (_gaps.Count > 0 && Math.Abs(gap - Median()) > JumpSeconds) { _gaps.Clear(); _high = 0; Restarts++; }
            if (_gaps.Count > 0 && Math.Abs(gap - Median()) > StepSeconds + Math.Max(0, roundTrip)) _high++; else _high = 0;
            if (_high >= StepReadings) { _gaps.RemoveRange(0, _gaps.Count - (StepReadings - 1)); _high = 0; Restarts++; }
            _gaps.Add(gap);
            while (_gaps.Count > Window) _gaps.RemoveAt(0);
            if (_gaps.Count < MinSamples || double.IsNaN(roundTrip) || roundTrip < 0 || roundTrip > 2 * JumpSeconds) { Bad++; return 0; }
            double age = gap - Median() + roundTrip / 2;
            if (double.IsNaN(age)) { Bad++; return 0; }
            if (age < 0) age = 0;   // quicker than usual
            if (age > MaxAge) age = MaxAge;
            Last = age; Good++; _sum += age;
            return age;
        }

        public string Counters()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return "snapshot age avg " + Math.Round(Average * 1000).ToString(inv) + " ms, last " + Math.Round(Last * 1000).ToString(inv) + " ms (" + Good + " measured, " + Bad + " unknown, " + Restarts + " clock restarts)";
        }

        /// <summary>
        /// Where the glide aims: the host's position moved on by its velocity for the snapshot's age plus the time since
        /// it arrived, at most <paramref name="maxSeconds"/> in all. Returns the lead time used.
        /// </summary>
        public static float LeadSeconds(float age, float sinceArrival, float maxSeconds)
        {
            if (float.IsNaN(age) || age < 0) age = 0;
            if (float.IsNaN(sinceArrival) || sinceArrival < 0) sinceArrival = 0;
            return Math.Min(age + sinceArrival, maxSeconds);
        }

        /// <summary>The glide's aim on one axis: the host's coordinate moved on by its velocity for the lead time.</summary>
        public static float Aim(float hostCoord, float velocity, float age, float sinceArrival, float maxSeconds)
        {
            return hostCoord + velocity * LeadSeconds(age, sinceArrival, maxSeconds);
        }
    }
}
