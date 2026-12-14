using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Joined copy, part of switch "partyxp" (PC rerun round 2, 2026-12-14, dlc2-centaur-check: "expect-instep 60 -> RESYNCED:
    /// 1 automatic resend ... (last: xp, inv for xp, party.Valerie_Companion.xp, party.Amiri_Companion.xp, ...)"). Game-free.
    ///
    /// A conversation's own actions run on every copy (NOTES.md, a guess so far): CentaursvsSettlers_DLC2_end_dialog's Cue_0013
    /// and Cue_0014 have OnShow GainExp (CR 8, blueprint dump), so every copy gives the party that experience itself. The host's
    /// per-character figures ("party.xp") are sent when they change and again every Abil.ResendSeconds (15 s). When the host's
    /// new figure reaches the joined copy before that copy plays the same cue, the copy writes the host's figure and then adds
    /// its own gain on top: it stays ahead until the next resend, the state check (every 5 s) sees party.*.xp differ three
    /// times in a row and asks for a resend, which the bot fails as a live-sync miss.
    ///
    /// Now the joined copy keeps the host's last figure per character and puts a character back to it once it has differed
    /// for <see cref="GraceSeconds"/> (so the host's own next line, a second or two behind a gain both copies make, settles
    /// it first) while the host still sends (<see cref="Partyxp.HostSends"/> of that character's last line).
    /// </summary>
    public sealed class Xphold
    {
        /// <summary>How long a character may differ from the host's last figure before it is put back. Above the host's
        /// one-second look plus a round trip; well below three state checks (3 x 5 s).</summary>
        public const double GraceSeconds = 3;

        readonly Dictionary<string, int> _host = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<string, double> _heardAt = new Dictionary<string, double>(StringComparer.Ordinal);
        readonly Dictionary<string, double> _differsSince = new Dictionary<string, double>(StringComparer.Ordinal);

        /// <summary>How many times a character was put back to the host's figure.</summary>
        public int PutBack { get; private set; }

        public int Count { get { return _host.Count; } }

        /// <summary>A figure from the host's "party.xp" line for one character (host unit id). Unreadable lines are ignored.</summary>
        public void Heard(string id, string line, double now)
        {
            int xp;
            if (string.IsNullOrEmpty(id) || !Partyxp.TryParse(line, out xp)) return;
            _host[id] = xp;
            _heardAt[id] = now;
            _differsSince.Remove(id);   // a fresh figure is written at once by the normal path; the grace starts again
        }

        /// <summary>
        /// The host's figure to write for this character now, or -1 to leave it: no figure, the host no longer sends,
        /// the same figure, or a difference younger than <see cref="GraceSeconds"/>.
        /// </summary>
        public int Wanted(string id, int here, double now)
        {
            int host;
            double at;
            if (id == null || !_host.TryGetValue(id, out host) || !_heardAt.TryGetValue(id, out at)) return -1;
            if (!Partyxp.HostSends(at, now) || here == host) { _differsSince.Remove(id); return -1; }
            double since;
            if (!_differsSince.TryGetValue(id, out since)) { _differsSince[id] = now; return -1; }
#if COOP_MUT
            if (Mut.On("xphold_never")) return -1;
#endif
            if (now - since < GraceSeconds) return -1;
            _differsSince.Remove(id);
            PutBack++;
            return host;
        }

        /// <summary>The character ids that have a figure from the host.</summary>
        public IEnumerable<string> Ids { get { return _host.Keys; } }

        /// <summary>Session over or offline: forget everything.</summary>
        public void Forget() { _host.Clear(); _heardAt.Clear(); _differsSince.Clear(); }
    }
}
