using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Who the mod window offers to hand the open conversation to (switch "dlgspeaker", finding D10 in
    /// docs/risks/n-player-edge-cases.md), free of game types. The window used to show one "Hand it to" button for the
    /// next player in the list, so reaching the fourth player from the second took real hand-overs through the third.
    /// Now it shows one button per player this returns: every player in the session's order except the speaker, and
    /// (where this copy knows it, on the host) only players who could take it now. The host may hand it to itself (take
    /// it back); a joined speaker is offered the host and every other player. A copy that is neither the speaker nor
    /// the host is offered nobody (only those two may hand it on, <see cref="DialogSpeaker.HandTo"/>).
    /// </summary>
    public static class Handpick
    {
        /// <summary>
        /// The players to offer, in the session's order (host first). "present" null: every player in the list counts
        /// as present (a joined copy does not know the others' state; the host refuses in plain words if needed).
        /// </summary>
        public static List<int> Targets(IList<int> players, int speaker, int me, int hostId, Func<int, bool> present = null)
        {
            var list = new List<int>();
            if (players == null || speaker < 0) return list;
            if (me != speaker && me != hostId) return list;
            foreach (int p in players)
            {
                if (p == speaker || list.Contains(p)) continue;
                if (p != hostId && present != null && !present(p)) continue;
                list.Add(p);
            }
            return list;
        }

        /// <summary>The button text for one target: "Take it back" for the host's own button, else "Hand it to Name".</summary>
        public static string Label(int target, int me, string name)
        {
            return target == me ? "Take it back" : "Hand it to " + name;
        }
    }
}
