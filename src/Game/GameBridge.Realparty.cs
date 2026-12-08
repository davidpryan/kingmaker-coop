using System;
#if !COOP_STUBS
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: "realparty" (rule in src/Realparty.cs). Player.ControllableCharacters and AllCharacters hold every
    // summon of a party member too, alive or dead (2.1.7b IL, see NOTES.md "summons and the character lists"), and a copy
    // may or may not have destroyed a dead one. Everything that counts, fingerprints or compares characters reads these two
    // instead of the game's lists. Orders for a live, controllable summon are not affected: they go through
    // OrderoriginSummonerOfUnit, which looks at the summon itself.
    // Game members used: Player.Party, Player.ControllableCharacters, Player.AllCharacters, UnitEntityData.Get<UnitPartSummonedMonster>
    // (all already used elsewhere in the mod).
    public partial class GameBridge
    {
#if !COOP_STUBS
        /// <summary>The unit is a summon and not a party member (never throws; false when unsure).</summary>
        static bool IsSummonOnly(Player player, UnitEntityData unit)
        {
            if (unit == null) return false;
            try
            {
                bool part = unit.Get<Kingmaker.UnitLogic.Parts.UnitPartSummonedMonster>() != null;
                return part && Realparty.IsSummonOnly(true, player.Party.Contains(unit));
            }
            catch (Exception) { return false; }
        }

        /// <summary>Player.ControllableCharacters without summons: what story.party, story.levels and the level sums are made of.</summary>
        static List<UnitEntityData> RealControllable(Player player)
        {
            return Realparty.Without(player.ControllableCharacters, u => IsSummonOnly(player, u));
        }

        /// <summary>Player.AllCharacters without summons: what story.roster, experience and portraits are made of.</summary>
        static List<UnitEntityData> RealAll(Player player)
        {
            return Realparty.Without(player.AllCharacters, u => IsSummonOnly(player, u));
        }
#endif
    }
}
