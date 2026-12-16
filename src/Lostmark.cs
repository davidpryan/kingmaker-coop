using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// A companion the host has in its party AND on its lost list (Player.ExCompanions) is a state the host's save cannot
    /// carry: the game's Player.PostLoad rebuilds ExCompanions without every unit that is also in PartyCharacters,
    /// DetachedPartyCharacters or RemoteCompanions (2.1.7b IL, Player.PostLoad: ExCompanions.Distinct().Where(..)
    /// .Except(PartyCharacters).Except(DetachedPartyCharacters).Except(RemoteCompanions)). So every joined copy that loads
    /// the host's save has that companion in play (Player.AddCharacterToLists leaves only lost ones out of
    /// ControllableCharacters), story.party, story.roster and story.levels differ, the roster repair refuses ("a companion
    /// here that the host ... has lost"), the next save brings the same, and the copy asks again until it gives up.
    /// Seen: twins-taldor-leave, PC run 2026-12-16 (three saves of the host loaded on each joined copy, Kalikke in play on
    /// each, not in play on the host, whose own party list still had her).
    /// The rule: such a companion, in the party here too and not lost here, with the host's blueprint, is put back on this
    /// copy's lost list (the host's state, as it is), instead of loading a save that cannot change it.
    /// Game-free; the game part is GameBridge.Repair.cs RepairRoster, behind the roster repair's switch.
    /// </summary>
    public static class Lostmark
    {
        /// <summary>The host's entry is one its save drops: on the lost list and in the party (a pet goes with its master).</summary>
        public static bool SaveDrops(Storyfix.RosterEntry host)
        {
            return host.Lost && host.InParty && !host.Pet && !string.IsNullOrEmpty(host.Id);
        }

        /// <summary>Ids of units to put on this copy's lost list, sorted: the host has each in the party and lost, this copy has
        /// it in the party, not lost, with the same blueprint.</summary>
        public static List<string> ToMark(IEnumerable<Storyfix.RosterEntry> host, IEnumerable<Storyfix.RosterEntry> here)
        {
            var result = new List<string>();
            if (host == null || here == null) return result;
            var hereById = new Dictionary<string, Storyfix.RosterEntry>(StringComparer.Ordinal);
            foreach (Storyfix.RosterEntry e in here) if (!string.IsNullOrEmpty(e.Id)) hereById[e.Id] = e;
            foreach (Storyfix.RosterEntry h in host)
            {
                if (!SaveDrops(h)) continue;
                Storyfix.RosterEntry mine;
                if (!hereById.TryGetValue(h.Id, out mine)) continue;
                if (mine.Lost || mine.Pet || !mine.InParty) continue;
                if (!string.Equals(mine.Blueprint ?? "", h.Blueprint ?? "", StringComparison.Ordinal)) continue;
                result.Add(h.Id);
            }
#if COOP_MUT
            if (Mut.On("lostmark_never")) result.Clear();   // twin: the mark is never put back; the copy loads saves that cannot help
#endif
            result.Sort(StringComparer.Ordinal);
            return result.Distinct().ToList();
        }

        /// <summary>The log line for marks put back here.</summary>
        public static string Line(IEnumerable<string> names)
        {
            var l = (names ?? Enumerable.Empty<string>()).Where(n => !string.IsNullOrEmpty(n)).ToArray();
            return "Co-op: put back on the lost list as on the host (in its party and lost there; its save cannot carry that, the game's load takes the mark off): " + string.Join(", ", l);
        }
    }
}
