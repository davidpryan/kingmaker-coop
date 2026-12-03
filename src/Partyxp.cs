using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// Issue #432 (switch "partyxp"): each character's experience is the host's. Game-free rules.
    ///
    /// Before, a joined copy compared only the main character's experience with the host's and added the difference to
    /// every party member. That is right only when every member gained the same amount. On the host the members do not
    /// always: Player.GainPartyExperience shares 6 x gained among the active party (or gives all characters the amount
    /// when the "only active companions" setting is off or in the capital), UnitProgressionData.AdvanceExperienceTo tops up
    /// one character, a quest can reward one. Seen in the game (0.8.8, levelup-owner): after the host's level-up of the
    /// joined player's character, that character had 15000 on the host and 21000 on the joined copy.
    ///
    /// Now the host sends every character's own figure ("party.xp": host unit id = experience) when it changes and again
    /// every Abil.ResendSeconds; a joined copy writes it in place. While those lines come, the old spread of the main
    /// character's difference is not used (it would undo them). The state check compares each member's experience
    /// (party.&lt;who&gt;.xp), report-only while the switch is off.
    /// </summary>
    public static class Partyxp
    {
        public const string Topic = "party.xp";
        /// <summary>The host looks at its characters' experience this often.</summary>
        public const double TickSeconds = 1;
        /// <summary>A joined copy counts the host as sending per-character experience while its last line is younger than this
        /// (more than the resend interval, so one lost line does not bring the old spread back).</summary>
        public const double HeardSeconds = 40;
        /// <summary>Experience is never negative and stays far below this (level 20 is 3,600,000 on the slow track).</summary>
        public const int MaxValue = 100000000;

        public static string Line(int xp) { return xp.ToString(CultureInfo.InvariantCulture); }

        /// <summary>A figure from the host: digits only, 0 to MaxValue.</summary>
        public static bool TryParse(string text, out int xp)
        {
            xp = 0;
            if (string.IsNullOrEmpty(text) || text.Length > 9) return false;
            foreach (char c in text) if (c < '0' || c > '9') return false;
            int v;
#if COOP_MUT
            if (Mut.On("partyxp_no_max")) { xp = int.Parse(text, CultureInfo.InvariantCulture); return true; }
#endif
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out v) || v > MaxValue) return false;
            xp = v;
            return true;
        }

        /// <summary>Joined copy: does the host send per-character experience now (heardAt &lt; 0: never in this session)?</summary>
        public static bool HostSends(double heardAt, double now)
        {
#if COOP_MUT
            if (Mut.On("partyxp_heard_forever")) return heardAt >= 0;
#endif
            return heardAt >= 0 && now >= heardAt && now - heardAt <= HeardSeconds;
        }

        /// <summary>
        /// Joined copy, ApplyInventory: may the main character's difference still be spread over the party? Only when the
        /// switch is off here or the host does not send per-character figures (an older host, or belongings not shared).
        /// </summary>
        public static bool SpreadMainDifference(bool switchOn, double heardAt, double now)
        {
#if COOP_MUT
            if (Mut.On("partyxp_spread_while_host_sends")) return true;
#endif
            return !switchOn || !HostSends(heardAt, now);
        }

        /// <summary>
        /// Joined copy: the figure to write for one character, or -1 to leave it: unreadable line, or already the host's.
        /// Lower as well as higher: a copy that got ahead (the old spread) must come back down.
        /// </summary>
        public static int Wanted(int here, string hostLine)
        {
            int host;
            if (!TryParse(hostLine, out host)) return -1;
#if COOP_MUT
            if (Mut.On("partyxp_never_lowers") && host < here) return -1;
#endif
            return host == here ? -1 : host;
        }

        /// <summary>The ids of a catch-up package's per-character experience ("xp:&lt;host unit id&gt;").</summary>
        public const string CatchUpPrefix = "xp:";

        /// <summary>True for the state check's per-member experience key (party.&lt;who&gt;.xp).</summary>
        public static bool IsKey(string key)
        {
            return key != null && key.StartsWith("party.", StringComparison.Ordinal) && key.EndsWith(".xp", StringComparison.Ordinal);
        }
    }
}
