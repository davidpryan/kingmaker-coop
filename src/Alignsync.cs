using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The alignment lookup (src/Game/GameBridge.Alignsync.cs) belongs to the switch "alignsync" (see OwnerPart).</summary>
        static readonly OwnerPart AlignsyncOwners = new OwnerPart(FeatureSwitches.AlignSync, "src/Alignsync.cs")
            .Files("GameBridge.Alignsync.cs");
    }

    /// <summary>
    /// Thread "alignsync" (switch "alignsync", both copies), free of game types. Game run 2026-12-08 (scenario
    /// align-shift): the host's main character was shifted to ChaoticEvil and the joined copy stayed TrueNeutral for the
    /// whole wait, so the party's alignment was never carried over. Alignment decides which conversation answers exist
    /// and some story gates, so a joined copy with another alignment sees other answers.
    ///
    /// The host's game is the truth: the host sends its main character's alignment vector (UnitAlignment.Vector, a point
    /// inside the unit circle; the named alignment is worked out from it) when it changes and again every
    /// ResendSeconds (which also reaches a late joiner); a joined copy writes the host's vector when its own differs by
    /// more than Epsilon. Nothing is written before the host's first message.
    /// </summary>
    public sealed class Alignsync
    {
        public const string Topic = "alignsync";
        /// <summary>The host looks at its alignment this often (seconds).</summary>
        public const double TickSeconds = 1;
        public const double ResendSeconds = 20;
        /// <summary>The game keeps the vector inside the unit circle; a little room for rounding.</summary>
        public const double MaxLength = 1.001;
        /// <summary>Two vectors closer than this on both axes are the same (the line keeps 5 decimals).</summary>
        public const double Epsilon = 0.0001;

        /// <summary>The vector as sent: invariant, 5 decimals.</summary>
        public static string Number(double v) { return v.ToString("0.#####", CultureInfo.InvariantCulture); }

        /// <summary>One number of the host's line: finite and within the circle's box.</summary>
        public static bool TryNumber(string text, out double v)
        {
            v = 0;
            if (string.IsNullOrEmpty(text) || text.Length > 16) return false;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return false;
            return !double.IsNaN(v) && !double.IsInfinity(v) && Math.Abs(v) <= MaxLength;
        }

        /// <summary>Do two vectors differ (more than rounding)?</summary>
        public static bool Differs(double ax, double ay, double bx, double by)
        {
#if COOP_MUT
            if (Mut.On("alignsync_never_differs")) return false;
#endif
            return Math.Abs(ax - bx) > Epsilon || Math.Abs(ay - by) > Epsilon;
        }

        // ---- host
        string _sentLine; int _sentPlayers = -1, _sentArrivals; double _sentAt = -1000;
        public int Sent { get; private set; }

        /// <summary>Host, once a second: the message to send now, or null. Sent on a change, when the players changed, and every ResendSeconds.</summary>
        public Dictionary<string, string> HostTick(double now, double x, double y, int players, int arrivals = 0)
        {
            string line = Number(x) + ";" + Number(y);
            if (line == _sentLine && players == _sentPlayers && arrivals == _sentArrivals && now - _sentAt < ResendSeconds) return null;
            _sentLine = line; _sentPlayers = players; _sentArrivals = arrivals; _sentAt = now; Sent++;
            return new Dictionary<string, string> { { "x", Number(x) }, { "y", Number(y) } };
        }

        // ---- joined copy
        /// <summary>The host's vector has arrived in this session.</summary>
        public bool Known { get; private set; }
        public double HostX { get; private set; }
        public double HostY { get; private set; }
        public int Received { get; private set; }
        /// <summary>Times this copy's vector was written.</summary>
        public int Writes { get; private set; }

        /// <summary>Joined copy: the host's message. False when it cannot be read (then nothing changes).</summary>
        public bool OnMessage(Dictionary<string, string> v)
        {
            string xs, ys; double x, y;
            if (v == null || !v.TryGetValue("x", out xs) || !v.TryGetValue("y", out ys)) return false;
            if (!TryNumber(xs, out x) || !TryNumber(ys, out y)) return false;
            if (x * x + y * y > MaxLength * MaxLength) return false;
            HostX = x; HostY = y; Known = true; Received++;
            return true;
        }

        /// <summary>
        /// Joined copy, once a second: true when this copy's vector (hereX, hereY) must be written; then (x, y) is the
        /// host's. Before the host's first message, and while the two agree, nothing is written.
        /// </summary>
        public bool ClientTick(double hereX, double hereY, out double x, out double y)
        {
            x = hereX; y = hereY;
            if (!Known) return false;
            if (!Differs(hereX, hereY, HostX, HostY)) return false;
            x = HostX; y = HostY; Writes++;
            return true;
        }

        /// <summary>A new session, or none.</summary>
        public void Reset()
        {
            _sentLine = null; _sentPlayers = -1; _sentArrivals = 0; _sentAt = -1000; Sent = 0;
            Known = false; HostX = 0; HostY = 0; Received = 0; Writes = 0;
        }
    }
}
