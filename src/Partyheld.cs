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
    ///
    /// The mirror case (twins-taldor-leave, PC job 2026-12-16-rerun-round11, table of 3): Kalikke in play on the joined copies
    /// and not on the host (in its party and on its lost list, src/Lostmark.cs). Her party.* keys were here-only; three checks
    /// in a row started a units resend at the same check where the roster repair put her on the lost list (8 ms later), and the
    /// resend was logged as the mend. Who is in the party is story.party's in both directions, so a member in play here and
    /// not on the host (<see cref="ExtraHere"/>) is held the same way, and so are "here only" entries of units.oneSided up to
    /// that count.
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

        /// <summary>The members this copy has in play (party.&lt;who&gt;.dead) and the host has not (twins-taldor-leave).</summary>
        public static HashSet<string> ExtraHere(IDictionary<string, string> host, IDictionary<string, string> mine)
        {
            return MissingHere(mine, host);
        }

        /// <summary>The keys of <paramref name="lasting"/> that story.party's difference covers (empty when story.party agrees).</summary>
        public static List<string> Covered(IEnumerable<string> lasting, IDictionary<string, string> host, IDictionary<string, string> mine)
        {
            var held = new List<string>();
            if (lasting == null || host == null || mine == null) return held;
            string hp, mp;
            if (!host.TryGetValue(PartyKey, out hp) || !mine.TryGetValue(PartyKey, out mp) || hp == mp) return held;
            HashSet<string> missing = MissingHere(host, mine);
            HashSet<string> extra = ExtraHere(host, mine);   // twins-taldor-leave: the mirror case, in play here and not on the host
#if COOP_MUT
            if (Mut.On("partyheld_no_mirror")) extra.Clear();   // twin: a member in play here and not on the host is resent as units
#endif
            if (missing.Count == 0 && extra.Count == 0) return held;
            foreach (string k in lasting)
            {
                string who = Who(k);
                if (who != null && (missing.Contains(who) || extra.Contains(who))) { held.Add(k); continue; }
                if (k == OneSidedKey && OneSidedCovered(mine, missing.Count, extra.Count)) held.Add(k);
            }
#if COOP_MUT
            if (Mut.On("partyheld_never")) held.Clear();   // twin: a member missing from play here is resent as units
#endif
            return held;
        }

        /// <summary>units.oneSided is covered when its host-only units are no more than the members missing here and its here-only
        /// units no more than the members in play here and not on the host.</summary>
        static bool OneSidedCovered(IDictionary<string, string> mine, int missing, int extra)
        {
            string ids;
            if (!mine.TryGetValue(OneSidedIdsKey, out ids) || string.IsNullOrEmpty(ids)) return false;
            var list = ids.Split(',').Where(x => x != "").Distinct().ToList();
            int hostOnly = list.Count(x => x.StartsWith("host:", StringComparison.Ordinal));
            int hereOnly = list.Count(x => x.StartsWith("here:", StringComparison.Ordinal));
            return list.Count > 0 && hostOnly + hereOnly == list.Count && hostOnly <= missing && hereOnly <= extra;
        }

        /// <summary>The line said once per hold.</summary>
        public static string HeldLine(IEnumerable<string> keys)
        {
            return "Co-op: party member(s) in play on the host or here only (story.party differs); " + string.Join(", ", (keys ?? Enumerable.Empty<string>()).Take(6).ToArray())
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
