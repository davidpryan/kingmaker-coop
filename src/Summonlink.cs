using System;

namespace KingmakerCoop
{
    /// <summary>
    /// Which party member a unit follows for ownership (design #436 step 7, #445; widened 2026-12-09). Game-free: the game
    /// part (GameBridge.Orderorigin.cs) reads the facts and Session.NoteSummoner keeps the link in the entity table, so
    /// OwnerOf and AuthorityOf answer the summoner's (or master's) player unless the unit has an owner of its own.
    ///
    /// Why it was widened: the PC soak on main 7f64f946 (2026-12-08, scenario soak-fight) cast the game's own Summon
    /// Monster I for a joined player's character; the dog was "controllable no, summoner seen by the mod no" on the host and
    /// on the joined copy. The 2.1.7b data says why: 192 of the 193 ContextActionSpawnMonster actions in the ability
    /// blueprints have IsDirectlyControllable false (the game's summons are run by their own AI), and the mod linked only
    /// directly controllable summons, so a real summon was never tied to its summoner on any copy. Pets were never linked to
    /// their master either, so an animal companion stayed the host's after its master went to a joined player.
    ///
    /// The link does not change who runs an uncontrollable summon's AI: its orders are "game AI, control lost", which the
    /// host decides (switch "orderhost", Orderorigin.Route). It does make OwnerOf/HomeOf/SummonerOf the same on every copy,
    /// lets the host's grant over a player who left cover their summons and pets, and gives a pet to its master's player.
    /// </summary>
    public static class Summonlink
    {
        /// <summary>
        /// The id of the party member the unit follows, or null.
        /// A summon (it carries the summon part) follows its summoner when the summoner is another unit and one of the
        /// player's characters (in Player.ControllableCharacters: party members, their pets and their summons). A summon
        /// "not linked to caster" names itself as summoner (2.1.7b IL, RuleSummonUnit.OnTrigger and Summon.RunAction) and
        /// follows nobody. A pet (UnitDescriptor.IsPet) follows its master when the master is one of the player's characters.
        /// An enemy's summon follows nobody (its summoner is not the player's): it stays the host's.
        /// </summary>
        public static string Parent(string unitId, bool hasSummonPart, string summonerId, bool summonerIsPlayers, bool isPet, string masterId, bool masterIsPlayers)
        {
            if (string.IsNullOrEmpty(unitId)) return null;
            if (hasSummonPart && !string.IsNullOrEmpty(summonerId) && summonerId != unitId && summonerIsPlayers) return summonerId;
            if (isPet && !string.IsNullOrEmpty(masterId) && masterId != unitId && masterIsPlayers) return masterId;
            return null;
        }

        /// <summary>The host looks over the player's characters for unlinked summons and pets this often (seconds).</summary>
        public const float SweepSeconds = 2f;
    }
}
