using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Which entries of the game's character lists are real party members (2.1.7b IL, Player.UpdateCharacterLists and
    /// AddCharacterToLists): Player.ControllableCharacters and AllCharacters are built from the party AND from every unit
    /// in the cross-scene entity state, so a summon of a party member is in both, alive or dead, until the game destroys it
    /// (run F: the host kept the dead summon, the joined copy dropped it, so story.party, story.roster and the level sum
    /// differed). Anything that counts, fingerprints or compares characters must skip such a summon; a dead real companion
    /// stays (the game keeps it and it can be raised).
    /// A summon is a unit that carries UnitPartSummonedMonster (the part is never removed when the unit dies) and is not
    /// in Player.Party (a pet of a party member is; so is a companion a script "summoned"). Game-free: the game part says
    /// which of the two each unit is.
    /// </summary>
    public static class Realparty
    {
        /// <summary>True when the unit is only a summon, in none of the real party's lists.</summary>
        public static bool IsSummonOnly(bool hasSummonPart, bool inPartyList) { return hasSummonPart && !inPartyList; }

        /// <summary>The list without its summons, in order; null entries are kept (callers check them as before).</summary>
        public static List<T> Without<T>(IEnumerable<T> all, Func<T, bool> isSummonOnly) where T : class
        {
            var result = new List<T>();
            if (all == null) return result;
            foreach (T u in all)
                if (u == null || !isSummonOnly(u)) result.Add(u);
            return result;
        }
    }
}
