using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Game-free rule (dlc2-hire-4, PC runs 2026-12-15 and 2026-12-16, table of 4: "RESYNCED: 1 automatic resend ... units, xp,
    /// eq for units.oneSided, party.CustomCompanion~741c2f18.dead/level/xp/pos/damage" on all three joined copies, the third
    /// run in a row; Savedue (PR 1067) did not stop it). The full logs of 2026-12-16 show each joined copy loading every
    /// hand-over save (SHA-256 the host's) within 4 s of the host writing it, and after each load still without the hired
    /// character in play: story.party and story.levels differed (host=18 here=15), the hired characters were in the host's
    /// party.* keys and "host only" in units.oneSided. The story repair put them in play (RepairParty, BringPartyIntoPlay) at
    /// the same check where the three-in-a-row count started the units resend, which was then logged as the mend.
    ///
    /// The class: a party member the host has in play and this copy has not is story.party's to bring (the in-place party
    /// repair, else the host's save). Its party.&lt;who&gt;.* keys and its "host only" entry in units.oneSided follow from that
    /// one difference; a units resend cannot put a member in play. The here-side twin of this rule already stands in
    /// GameBridge.Onesided.cs ("who is in the party is story.party's"). So while story.party differs, those keys do not
    /// start an automatic resend, for at most <see cref="MaxHoldSeconds"/> (a story repair that never comes gets the resend
    /// as before). They are still counted, reported and seen by the bot's state check.
    /// Why the host's save loads without the hired character in play is not known (bring back the copies' state dumps).
    /// </summary>
    public static class Partyheld
    {
        public const string PartyKey = "story.party";
        public const string OneSidedKey = "units.oneSided";
        public const string OneSidedIdsKey = "info.units.oneSidedIds";
        /// <summary>Two rounds of the story repair (detail ask, apply, check) and a save's load fit in this.</summary>
        public const double MaxHoldSeconds = 60;

        /// <summary>party.&lt;who&gt;.&lt;field&gt; -&gt; who, else null.</summary>
        public static string Who(string key)
        {
            if (key == null || !key.StartsWith("party.", StringComparison.Ordinal)) return null;
            int dot = key.LastIndexOf('.');
            if (dot <= 6) return null;
            return key.Substring(6, dot - 6);
        }

        /// <summary>The members the host has in play (party.&lt;who&gt;.dead) and this copy has not.</summary>
        public static HashSet<string> MissingHere(IDictionary<string, string> host, IDictionary<string, string> mine)
        {
            var result = new HashSet<string>(StringComparer.Ordinal);
            if (host == null || mine == null) return result;
            foreach (string k in host.Keys)
            {
                if (!k.EndsWith(".dead", StringComparison.Ordinal)) continue;
                string who = Who(k);
                if (who != null && !mine.ContainsKey(k)) result.Add(who);
            }
            return result;
        }

        /// <summary>The keys of <paramref name="lasting"/> that story.party's difference covers (empty when story.party agrees).</summary>
        public static List<string> Covered(IEnumerable<string> lasting, IDictionary<string, string> host, IDictionary<string, string> mine)
        {
            var held = new List<string>();
            if (lasting == null || host == null || mine == null) return held;
            string hp, mp;
            if (!host.TryGetValue(PartyKey, out hp) || !mine.TryGetValue(PartyKey, out mp) || hp == mp) return held;
            HashSet<string> missing = MissingHere(host, mine);
            if (missing.Count == 0) return held;
            foreach (string k in lasting)
            {
                string who = Who(k);
                if (who != null && missing.Contains(who)) { held.Add(k); continue; }
                if (k == OneSidedKey && OneSidedCovered(mine, missing.Count)) held.Add(k);
            }
#if COOP_MUT
            if (Mut.On("partyheld_never")) held.Clear();   // twin: a member missing from play here is resent as units
#endif
            return held;
        }

        /// <summary>units.oneSided is covered when it counts only units the host has and no more than the members missing here.</summary>
        static bool OneSidedCovered(IDictionary<string, string> mine, int missing)
        {
            string ids;
            if (!mine.TryGetValue(OneSidedIdsKey, out ids) || string.IsNullOrEmpty(ids)) return false;
            var list = ids.Split(',').Where(x => x != "").Distinct().ToList();
            return list.Count > 0 && list.Count <= missing && list.All(x => x.StartsWith("host:", StringComparison.Ordinal));
        }

        /// <summary>The line said once per hold.</summary>
        public static string HeldLine(IEnumerable<string> keys)
        {
            return "Co-op: the host has party member(s) in play that this copy has not (story.party differs); " + string.Join(", ", (keys ?? Enumerable.Empty<string>()).Take(6).ToArray())
                + " left to the story repair, not resent as units (at most " + MaxHoldSeconds.ToString("0", CultureInfo.InvariantCulture) + " s)";
        }
    }

    /// <summary>A joined copy's hold: true while story.party covers lasting keys, for at most Partyheld.MaxHoldSeconds.</summary>
    public sealed class PartyHold
    {
        double _since = -1;
        public bool Holds(bool coveredNow, double now)
        {
            if (!coveredNow) { _since = -1; return false; }
            if (_since < 0) _since = now;
            return now - _since < Partyheld.MaxHoldSeconds;
        }
    }
}
