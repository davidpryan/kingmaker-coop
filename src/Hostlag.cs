using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// How far behind this copy the host's results come, measured per decision domain, so the waits of "attackwait",
    /// "srwait" and "castwait" last as long as the host actually needs. Game-free.
    ///
    /// Why (PC runs of sr-wait and ray-wait on a table of 4, 2026-12-09): the host sent every result (44 sent, 44
    /// received), but a third of them arrived after the joined copy's fixed 1.5 s wait, so the copy rolled its own and the
    /// host's came "late" and was dropped, usually with another outcome ("host 20=5|miss, here 20=14|hit"). The round trip
    /// on one machine is a few milliseconds, so the link is not what is slow: the host's game runs the same swing or cast
    /// later than a joined copy does, by up to seconds (four copies on one PC share its frames, and the game slows its clock
    /// when the frame rate drops; a unit that is still finishing another action on the host starts the new one later).
    /// A fixed wait cannot fit that; the measured delay can.
    ///
    /// The delay of one event is the time from this copy's first ask for an occurrence (DecisionStore.Ready or Ask) to the
    /// arrival of the host's result for it; a result that was already here counts 0. A result that never comes is never
    /// counted (an event the host did not have must not make every wait longer). The wait is the 90th percentile of the
    /// last <see cref="Window"/> delays plus <see cref="Margin"/>, never below the caller's base wait, never above
    /// <see cref="MaxWaitSeconds"/>. A domain with fewer than <see cref="MinSamples"/> delays of its own uses all domains'
    /// together (PC run after PR 878: sr-wait casts 3 times, so "sr" never had enough of its own while "attack" had dozens).
    /// </summary>
    public sealed class HostLag
    {
        public const int Window = 40;
        /// <summary>Fewer samples than this: the base wait.</summary>
        public const int MinSamples = 4;
        public const double Quantile = 0.9, Margin = 0.3;
        /// <summary>The longest any wait grows to.</summary>
        public const double MaxWaitSeconds = 5.0;

        readonly Dictionary<string, List<double>> _d = new Dictionary<string, List<double>>();
        readonly Dictionary<string, int> _next = new Dictionary<string, int>();

        /// <summary>One event's delay (seconds; below 0 counts 0).</summary>
        public void Record(string domain, double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds)) return;
            if (seconds < 0) seconds = 0;
            string k = domain ?? "";
            List<double> l;
            if (!_d.TryGetValue(k, out l)) _d[k] = l = new List<double>();
            if (l.Count < Window) { l.Add(seconds); return; }
            int n; _next.TryGetValue(k, out n);
            l[n] = seconds;
            _next[k] = (n + 1) % Window;
        }

        public int Samples(string domain) { List<double> l; return _d.TryGetValue(domain ?? "", out l) ? l.Count : 0; }

        /// <summary>The <see cref="Quantile"/> of the recorded delays, or -1 with fewer than <see cref="MinSamples"/>.</summary>
        public double Delay(string domain)
        {
            List<double> l;
            if (!_d.TryGetValue(domain ?? "", out l) || l.Count < MinSamples) return -1;
            var v = new List<double>(l);
            v.Sort();
            int i = (int)Math.Ceiling(Quantile * v.Count) - 1;
            if (i < 0) i = 0;
            if (i >= v.Count) i = v.Count - 1;
            return v[i];
        }

        /// <summary>The <see cref="Quantile"/> of every domain's delays together (the host's game is late for all of them alike), or -1 with fewer than <see cref="MinSamples"/>.</summary>
        public double DelayAll()
        {
            var v = new List<double>();
            foreach (var l in _d.Values) v.AddRange(l);
            if (v.Count < MinSamples) return -1;
            v.Sort();
            int i = (int)Math.Ceiling(Quantile * v.Count) - 1;
            if (i < 0) i = 0;
            if (i >= v.Count) i = v.Count - 1;
            return v[i];
        }

        /// <summary>How long an event of the domain should wait for the host's result: at least <paramref name="baseSeconds"/>, at most <paramref name="cap"/>.</summary>
        public double WaitFor(string domain, double baseSeconds, double cap = MaxWaitSeconds)
        {
            double d = Delay(domain);
            if (d < 0) d = DelayAll();   // a domain with few events (3 casts) borrows the host's delay seen in the others
            if (d < 0) return baseSeconds;
            double w = d + Margin;
            if (w < baseSeconds) w = baseSeconds;
            if (w > cap) w = Math.Max(cap, baseSeconds);
            return w;
        }

        /// <summary>
        /// The <see cref="Quantile"/> of the delays of results this copy had to wait for (above 0: it asked before the result
        /// came), or -1 with fewer than <see cref="MinLateSamples"/>. Results already here count 0 in <see cref="Delay"/>; a
        /// domain where most results come early (a joined copy runs the host's own orders one trip later) keeps that
        /// quantile at 0 even when one kind of event is always seconds late (PC run q930005, attack-wait 2026-12-10: 40 of
        /// 47 swing results were early, the joined player's own character's swings came 3.1-3.6 s after it swung, and the
        /// 90th percentile of all of them stayed under the 1.5 s wait, so every one of those swings timed out).
        /// </summary>
        public double DelayLate(string domain)
        {
            List<double> l;
            if (!_d.TryGetValue(domain ?? "", out l)) return -1;
            var v = new List<double>();
            foreach (double x in l) if (x > 0) v.Add(x);
            if (v.Count < MinLateSamples) return -1;
            v.Sort();
            int i = (int)Math.Ceiling(Quantile * v.Count) - 1;
            if (i < 0) i = 0;
            if (i >= v.Count) i = v.Count - 1;
            return v[i];
        }

        /// <summary>Waited-for delays needed before <see cref="DelayLate"/> answers.</summary>
        public const int MinLateSamples = 2;

        /// <summary>
        /// Like <see cref="WaitFor"/>, but from <see cref="DelayLate"/>: how long to wait when the result is not here yet,
        /// judged only by the results that were not here either. At least <paramref name="baseSeconds"/>, at most <paramref name="cap"/>.
        /// </summary>
        public double WaitForLate(string domain, double baseSeconds, double cap = MaxWaitSeconds)
        {
            double d = DelayLate(domain);
            if (d < 0) return baseSeconds;
            double w = d + Margin;
            if (w < baseSeconds) w = baseSeconds;
            if (w > cap) w = Math.Max(cap, baseSeconds);
            return w;
        }

        public void Clear() { _d.Clear(); _next.Clear(); }

        /// <summary>"attack p90 2.10 s of 40" per domain, for the bot's answers and the log.</summary>
        public string Report()
        {
            if (_d.Count == 0) return "host delay: none measured";
            var parts = new List<string>();
            foreach (var kv in _d) { double d = Delay(kv.Key); parts.Add(kv.Key + (d < 0 ? " p90 -" : " p90 " + d.ToString("0.00", CultureInfo.InvariantCulture) + " s") + " of " + kv.Value.Count); }
            parts.Sort(StringComparer.Ordinal);
            return "host delay: " + string.Join(", ", parts.ToArray());
        }
    }
}
