using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Part "triggerhold" (random-encounter thread; switch "scriptrolls"; game part src/Game/GameBridge.Triggerhold.cs), free
    /// of game types: when a joined copy runs an area script it held back until the host's picks for its RandomActions came.
    /// <para>
    /// Second review pass (2026-12-08, M8 and the uncertain InGame item): the old rule released after 3 s counted from this
    /// copy's own load, but the host sends its picks only after its own Game.OnAreaLoaded, so a host more than 3 s slower
    /// brought the old bug back; and it released when any one name was ready, while trader areas have several RandomActions.
    /// Now a held script runs when:
    /// </para>
    /// <list type="bullet">
    /// <item>every RandomAction name it holds has the host's pick here (<see cref="Release.AllPicked"/>);</item>
    /// <item>the host has been seen in this area for <see cref="HostGraceSeconds"/> (its OnAreaLoaded has run, so every pick
    /// it made has been sent; names in a branch the host did not take never come) (<see cref="Release.HostHere"/>);</item>
    /// <item>the host is gone (the session ended or the switch went off) and this copy is still in that area: it runs with
    /// this copy's own picks rather than never (<see cref="Release.HostGone"/>, review L1);</item>
    /// <item>or <see cref="CapSeconds"/> passed (<see cref="Release.Late"/>).</item>
    /// </list>
    /// It is dropped (never run) only when this copy left the area. A load in progress (the game's InGame false) neither
    /// drops nor releases it early.
    /// </summary>
    public static class Triggerhold
    {
        /// <summary>The longest a joined copy waits (grown with the round trip by the bridge: LagAllowance(CapSeconds, 2, CapMaxSeconds)).</summary>
        public const double CapSeconds = 15, CapMaxSeconds = 24;
        /// <summary>How long after the host is first seen in this area its picks are still allowed to arrive (LagAllowance(HostGraceSeconds, 2, 6)).</summary>
        public const double HostGraceSeconds = 2, HostGraceMaxSeconds = 6;

        public enum Release { Wait, AllPicked, HostHere, HostGone, Late, Drop }

        public sealed class Held
        {
            public HashSet<string> Names = new HashSet<string>(StringComparer.Ordinal);
            public double Since;
            public string Area;
            /// <summary>When the host was first seen in <see cref="Area"/> during this hold (below 0: not yet).</summary>
            public double HostSeenAt = -1;
        }

        /// <summary>
        /// What to do with one held script now. here: this copy's area (null when none is loaded); hostConnected: still a
        /// joined copy of a session with the switch on; hostArea: the area the host last said it is in ("" while it loads).
        /// </summary>
        public static Release Check(Held h, double now, ICollection<string> ready, string here, bool hostConnected, string hostArea,
            double cap = CapSeconds, double grace = HostGraceSeconds)
        {
            if (h == null) return Release.Drop;
            if (string.IsNullOrEmpty(here) || here != h.Area) return Release.Drop;
            if (!hostConnected) return Release.HostGone;
            bool all = h.Names.Count > 0;
            foreach (string n in h.Names) if (ready == null || !ready.Contains(n)) { all = false; break; }
#if COOP_MUT
            if (Mut.On("triggerhold_any_name")) { all = false; foreach (string n in h.Names) if (ready != null && ready.Contains(n)) all = true; }
#endif
            if (all) return Release.AllPicked;
            if (!string.IsNullOrEmpty(hostArea) && hostArea == h.Area)
            {
                if (h.HostSeenAt < 0) h.HostSeenAt = now;
                if (now - h.HostSeenAt >= grace) return Release.HostHere;
            }
            else h.HostSeenAt = -1;
            if (now - h.Since >= cap) return Release.Late;
            return Release.Wait;
        }
    }
}
