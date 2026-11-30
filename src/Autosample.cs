// Issue #2: lighter sampling for the client-autonomy log. Game-free (no game or Steam types), so the tests run it.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// Decides how much of what the autonomy hooks see is counted. For the first FullSeconds a copy spends in an area
    /// (added up over visits, per session) every call is counted, as before. After that only one call in Every, picked
    /// at random, is looked at and counted Every times, so the totals stay estimates of the real numbers while the hooks cost about
    /// 1/Every of what they did. A type that shows up only rarely after the full period can be missed.
    /// </summary>
    public sealed class AutonomySampler
    {
        /// <summary>Seconds in an area during which everything is counted (0 or less: always everything).</summary>
        public double FullSeconds = 600;
        /// <summary>After that: one call in this many is counted, with this weight (1 or less: always everything).</summary>
        public int Every = 8;

        readonly Dictionary<string, double> _spent = new Dictionary<string, double>(StringComparer.Ordinal);
        string _area;
        double _areaSpent;
        bool _light;
        uint _n = Seed;
        const uint Seed = 2463534242u;

        /// <summary>Calls the hooks asked about, and how many of them were counted.</summary>
        public long Seen { get; private set; }
        public long Counted { get; private set; }
        /// <summary>True once the area's full period is over.</summary>
        public bool Light { get { return _light; } }

        /// <summary>A new session: every area starts with its full period again.</summary>
        public void Reset() { _spent.Clear(); _area = null; _areaSpent = 0; _light = false; _n = Seed; Seen = 0; Counted = 0; }

        /// <summary>Once a frame: the area this copy is in (null or "" while there is none) and the frame's length.</summary>
        public void Frame(string area, double seconds)
        {
            area = area ?? "";
            if (!string.Equals(area, _area, StringComparison.Ordinal))
            {
                if (_area != null) _spent[_area] = _areaSpent;
                _area = area;
                if (!_spent.TryGetValue(area, out _areaSpent)) _areaSpent = 0;
            }
            if (seconds > 0) _areaSpent += seconds;
            _light = FullSeconds > 0 && Every > 1 && _areaSpent >= FullSeconds;
        }

        /// <summary>Seconds spent so far in an area (the current one included).</summary>
        public double Spent(string area)
        {
            area = area ?? "";
            if (string.Equals(area, _area, StringComparison.Ordinal)) return _areaSpent;
            double s; return _spent.TryGetValue(area, out s) ? s : 0;
        }

        /// <summary>From a hook: 0 = leave this call out; otherwise count it this many times.</summary>
        public int Weight()
        {
            Seen++;
            if (!_light) { Counted++; return 1; }
            // Picked at random (xorshift), not every Nth: calls come in a fixed order each frame, and every Nth could
            // land on the same kind of call again and again.
            uint x = _n; x ^= x << 13; x ^= x >> 17; x ^= x << 5; _n = x;
            if (x % (uint)Every != 0) return 0;
            Counted++;
            return Every;
        }

        /// <summary>One line for the log's header.</summary>
        public string Describe()
        {
            if (FullSeconds <= 0 || Every <= 1) return "Sampling: every call is counted.";
            return "Sampling: every call is counted for the first " + (FullSeconds / 60).ToString("0.#", CultureInfo.InvariantCulture) + " min in an area (per session); after that one call in " + Every
                + " (picked at random) is counted " + Every + " times, so later numbers are estimates and a type seen only rarely after that can be missing. Calls seen " + Seen + ", looked at " + Counted
                + " (" + (Seen == 0 ? 100 : Counted * 100.0 / Seen).ToString("0", CultureInfo.InvariantCulture) + "%). Controller ticks are always counted; the loop's time is measured on the ticks looked at.";
        }
    }
}
