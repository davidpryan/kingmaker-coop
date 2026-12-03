namespace KingmakerCoop
{
    /// <summary>
    /// Issue #450 (switch "pausedeath"): a kill on the host while the game is paused reaches a joined copy at once.
    ///
    /// The 2026-12-02 game run: the test bot's cleanup killed an enemy on the paused host; the joined copy copied the
    /// host's damage and, two corrections later, asked its game to kill the unit (GameHelper.KillUnit). That only sets
    /// UnitState.ForceKill: the game applies deaths in UnitLifeController.TickOnUnit, which does not run while paused.
    /// The unit stayed alive and in combat on the joined copy, and the state check differed in units.dead,
    /// units.inCombat and units.combatDamage. The host's own deaths while paused (the bot's cleanup and kill-enemy, a
    /// script) set the life state at once, so the joined copy now does the same for such a unit: dead now, out of the
    /// fight, and its game's next unpaused tick still runs the death (OnUnitDeath runs when the state is already dead).
    /// </summary>
    public static class Pausedeath
    {
        /// <summary>
        /// The joined copy, matching a unit the host says is dead (#450): true when it should also set the unit's life
        /// state to dead at once instead of leaving it to its game's next tick. The game decides deaths only on an
        /// unpaused tick (UnitLifeController), so a kill on the host while paused left the unit standing and in combat
        /// on the joined copy until someone unpaused; a state check in that time differed. Only for units outside the
        /// party (a party member's death goes through death's door and the revive rules) and only while paused (when
        /// running the next tick decides it as before).
        /// </summary>
        public static bool DeadNow(bool switchOn, bool paused, bool playerFaction)
        {
#if COOP_MUT
            if (Mut.On("pausedeath_never")) return false;
#endif
#if COOP_MUT
            if (Mut.On("pausedeath_party_too")) return switchOn && paused;
            if (Mut.On("pausedeath_running_too")) return switchOn && !playerFaction;
#endif
            return switchOn && paused && !playerFaction;
        }

    }
}
