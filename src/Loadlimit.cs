// Issue #397: the limits for "still loading, keep waiting" scale with the loads measured on the slower copy.
//
// Before, every limit was a fixed number chosen from the early test save (the host waits 300 s for a silent player who
// said it is loading, a client 240 s for a loading host, the loading pause is let go after 240 s, the host waits 120 s
// for a player still loading the last save, the test bot holds its steps 240-300 s). Game runs on 2026-12-02 saw loads
// of 28 s to 927 s on the same two computers, so a fixed number was either far too long or too short.
//
// Each copy keeps the most recent loads it measured itself (wall clock: its own loading screens, which are one long
// frame on that copy), sends the longest in its keep-alive, and takes the other side's number too. A limit is then
//   max(floor, min(Ceiling, Factor x longest load))
// where the floor is the old fixed number: a limit never gets shorter than before, and a load that hangs for ever is
// still given up at the ceiling. Only the last few loads count (and are remembered across sessions in a small file),
// so one slow load under memory pressure does not make every later wait half an hour long. Game-free.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    public sealed class Loadlimit
    {
        /// <summary>A limit is this many times the longest load measured.</summary>
        public const double Factor = 2;
        /// <summary>No limit is raised past this (seconds); a limit whose floor is higher keeps its floor.</summary>
        public const double Ceiling = 1800;
        /// <summary>How many of this copy's own most recent loads count (and are remembered).</summary>
        public const int Keep = 6;
        /// <summary>A measured load shorter than this is not a loading screen worth counting (seconds).</summary>
        public const double MinLoad = 1;

        readonly List<double> _own = new List<double>();
        readonly Dictionary<int, double> _peers = new Dictionary<int, double>();   // the other copies' longest loads, by player id (the host's: HostId)

        /// <summary>Whether the limits scale at all (the feature switch; false: every limit is its floor).</summary>
        public Func<bool> Enabled = () => true;

        /// <summary>This copy's longest load among the last Keep (0 when none was measured).</summary>
        public double OwnLongest { get { double m = 0; for (int i = 0; i < _own.Count; i++) if (_own[i] > m) m = _own[i]; return m; } }   // audit P12: read every frame, no LINQ
        /// <summary>The other side's longest load as it last said (the host: the slowest player's).</summary>
        public double PeerLongest { get { double m = 0; foreach (KeyValuePair<int, double> kv in _peers) if (kv.Value > m) m = kv.Value; return m; } }
        /// <summary>The longest load either side measured: the slower copy's.</summary>
        public double Longest { get { return Math.Max(OwnLongest, PeerLongest); } }
        /// <summary>This copy's own loads, oldest first (for the file and the tests).</summary>
        public IList<double> Own { get { return _own.AsReadOnly(); } }

        /// <summary>A load this copy measured itself (seconds of wall clock). Bad numbers and short blips are ignored;
        /// one longer than the ceiling (a computer that slept) counts as the ceiling.</summary>
        public bool NoteOwn(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < MinLoad) return false;
            _own.Add(Math.Min(seconds, Ceiling));
#if COOP_MUT
            if (!Mut.On("loadlimit_keeps_all"))
#endif
            while (_own.Count > Keep) _own.RemoveAt(0);
            return true;
        }

        /// <summary>Another copy's longest load (its keep-alive, or what the host saw). Kept per copy
        /// (<paramref name="who"/>, a player id), the largest each said since it was forgotten; a bad number is ignored.</summary>
        public void NotePeer(double seconds, int who = 0)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) return;
            double v = Math.Min(seconds, Ceiling), had;
#if COOP_MUT
            if (Mut.On("loadlimit_peer_latest")) { _peers[who] = v; return; }
#endif
            _peers[who] = _peers.TryGetValue(who, out had) ? Math.Max(had, v) : v;
        }

        /// <summary>Forget every other copy's number (a new session).</summary>
        public void ForgetPeer() { _peers.Clear(); }

        /// <summary>Forget one copy's number (that player left; docs/design/N-PLAYER.md section 6).</summary>
        public void ForgetPeer(int who) { _peers.Remove(who); }

        /// <summary>The limit for a wait whose fixed value was <paramref name="floor"/> seconds.</summary>
        public double Scale(double floor)
        {
            if (!Enabled()) return floor;
            return Of(floor, Longest);
        }

        /// <summary>The limit for a wait on one other copy (<paramref name="who"/>, a player id): scaled by the longer of
        /// this copy's own loads and that copy's, not by the slowest copy at the table, so one slow loader does not
        /// lengthen every other player's wait (n-player edge case C5).</summary>
        public double ScaleFor(double floor, int who)
        {
            if (!Enabled()) return floor;
            double theirs;
            if (!_peers.TryGetValue(who, out theirs)) theirs = 0;
#if COOP_MUT
            if (Mut.On("loadlimit_for_all")) theirs = PeerLongest;
#endif
            return Of(floor, Math.Max(OwnLongest, theirs));
        }

        /// <summary>The rule itself: max(floor, min(Ceiling, Factor x longest)).</summary>
        public static double Of(double floor, double longest)
        {
            if (double.IsNaN(longest) || longest <= 0) return floor;
#if COOP_MUT
            if (Mut.On("loadlimit_below_floor")) return Math.Min(Ceiling, Factor * longest);
            if (Mut.On("loadlimit_no_ceiling")) return Math.Max(floor, Factor * longest);
#endif
            return Math.Max(floor, Math.Min(Ceiling, Factor * longest));
        }

        /// <summary>The file text: this copy's own loads, one number per line, oldest first.</summary>
        public string Write() { return string.Join("\n", _own.Select(s => s.ToString("0.#", CultureInfo.InvariantCulture)).ToArray()) + "\n"; }

        /// <summary>Takes the loads from a file text written by Write (bad lines are skipped); null or empty: none.</summary>
        public void Read(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            foreach (string line in text.Split('\n'))
            {
                double s;
                if (double.TryParse(line.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out s)) NoteOwn(s);
            }
        }

        /// <summary>"about 3 min" / "about 45 s" for a line in the mod window.</summary>
        public static string Say(double seconds)
        {
            if (seconds >= 90) return "about " + Math.Round(seconds / 60).ToString(CultureInfo.InvariantCulture) + " min";
            return "about " + ((int)Math.Round(seconds)).ToString(CultureInfo.InvariantCulture) + " s";
        }
    }
}
