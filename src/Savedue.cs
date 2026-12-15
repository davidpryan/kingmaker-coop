using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Game-free rule (PC nightly 2026-12-15, dlc2-hire-4 on a table of 4: "RESYNCED: 1 automatic resend ... units, xp, eq for
    /// units.oneSided, party.CustomCompanion~6bb755d6.dead/level/xp/pos/damage" on all three joined copies). The host's bot
    /// added three hired characters to the party; each add asks for a save for everyone (Session.RequestHandoff). That save
    /// may wait: never two hand-over saves within MinHandoffGapSeconds (20 s), never while a player still loads the last one
    /// (the hire's own save, four copies on one PC), never in a fight. The host goes on sending its state checks meanwhile,
    /// so a joined copy saw the new member on the host only in three checks in a row and asked for an automatic resend of
    /// what the save on its way carries: a deliberate, temporary difference read as a drift (sync lessons, class 18). Guessed
    /// from the run's lines and the code, not seen in a log: the DESYNC line's time against the host's "Saving for the
    /// others" line decides it (bring back both).
    ///
    /// The rule: the host's state check carries the report-only key <see cref="Key"/> while a hand-over save is due (settling
    /// or being written), naming whom it is for. A joined copy it is for does not start an automatic resend while the key
    /// says so, for at most <see cref="MaxHoldSeconds"/> from the first check that said it (a save refused for longer, in a
    /// fight, gets the resend as before). Nothing else changes: the differences are still counted and reported, the bot's
    /// state check still sees them, and once the save is loaded they are gone.
    /// </summary>
    public static class Savedue
    {
        /// <summary>The host's word in its state check: "all", or the ids of the players the due save is for.</summary>
        public const string Key = Session.ReportOnlyPrefix + "save.due";
        /// <summary>The longest a due save holds the automatic resend: the 20 s gap, the 3 s settle, writing, sending and loading.</summary>
        public const double MaxHoldSeconds = 45;

        public static bool IsReportOnlyKey() { return Session.IsReportOnly(Key); }

        /// <summary>The key's value on the host: null when no save is due; "all" (recipients null) or the players' ids.</summary>
        public static string HostValue(bool due, ICollection<int> recipients)
        {
            if (!due) return null;
            if (recipients == null) return "all";
            return string.Join(",", recipients.OrderBy(x => x).Select(x => x.ToString(CultureInfo.InvariantCulture)).ToArray());
        }

        /// <summary>Whether the host's value says the due save is for <paramref name="playerId"/>.</summary>
        public static bool For(string value, int playerId)
        {
            if (string.IsNullOrEmpty(value)) return false;
            if (value == "all") return true;
            foreach (string p in value.Split(','))
            {
                int id;
                if (int.TryParse(p, NumberStyles.Integer, CultureInfo.InvariantCulture, out id) && id == playerId) return true;
            }
            return false;
        }

        /// <summary>The line said once per hold.</summary>
        public static string HeldLine(IEnumerable<string> keys)
        {
            return "Co-op: a save for this copy is due on the host; " + string.Join(", ", (keys ?? Enumerable.Empty<string>()).Take(6).ToArray())
                + " not resent meanwhile (at most " + MaxHoldSeconds.ToString("0", CultureInfo.InvariantCulture) + " s)";
        }
    }

    /// <summary>A joined copy's hold: true while the host's checks say a save for it is due, for at most Savedue.MaxHoldSeconds.</summary>
    public sealed class SaveDueHold
    {
        double _since = -1;
        public bool Holds(bool dueNow, double now)
        {
#if COOP_MUT
            if (Mut.On("savedue_never_holds")) return false;   // twin: a due save never holds the automatic resend
#endif
            if (!dueNow) { _since = -1; return false; }
            if (_since < 0) _since = now;
            return now - _since < Savedue.MaxHoldSeconds;
        }
        public void Reset() { _since = -1; }
    }
}
