namespace KingmakerCoop
{
    /// <summary>
    /// Switch "hpgap" (2026-12-08 PC runs, drop-hold-fight and the travel-into-fight rerun on main ce3c63d3): a joined
    /// copy never lets the host's damage total kill a creature the host still has alive.
    ///
    /// The corrections copy the host's damage taken (UnitEntityData.Damage), not its hit points left, because maximum
    /// hit points follow buffs and levels on each copy. When this copy's maximum is lower than the host's, the host's
    /// damage can reach it here while the host's creature still stands: it died on the joined copy only. The revive
    /// path then stood it up with the same damage, so it stayed dead (or died again on the next tick); its fight
    /// ended on that copy, the game took every party member out of combat each frame, MatchCombat put them back (the
    /// "left the fight on this copy ... put back" line, 300+ times in 3 minutes), the bot's "attack" found no living
    /// enemy, and the state check differed in units.dead (+1 here) and units.inCombat (-1 here). Seen with the test
    /// bot's "spawn ... hp 2000", which raised the base hit points on the host only.
    ///
    /// The rule: for a creature that the host has alive and that dies (rather than falls unconscious) when its damage
    /// reaches its hit points, the damage set here stops one hit point short of this copy's death. From the IL of
    /// UnitLifeController.TickOnUnit (2.1.7b, read with ikdasm, not run): Damage >= HitPoints + Constitution is death
    /// for anyone; a regenerating unit at Damage >= HitPoints is only down; otherwise Damage + DamageNonLethal >=
    /// HitPoints is down for a unit with AllowDyingCondition (party members, pets) and death for the rest (Ferocity
    /// aside). Units that can be down are left alone: the host's "down" is not this copy's to second-guess. The host's
    /// death still comes with the correction that says dead, which copies the full damage as before. The state check
    /// still differs in units.combatDamage while the maximums differ (a true difference, now without the ghost fight).
    /// </summary>
    public static class Hpgap
    {
        /// <summary>
        /// The damage a joined copy sets on a unit from the host's correction. <paramref name="downNotDead"/>: the unit
        /// falls unconscious rather than dying at its hit points here (player's side, AllowDyingCondition, regenerating).
        /// <paramref name="deathAt"/>: the damage at which this copy's game kills it (HitPoints - DamageNonLethal).
        /// </summary>
        public static int DamageHere(bool switchOn, int hostDamage, bool hostDead, bool downNotDead, int deathAt)
        {
#if COOP_MUT
            if (Mut.On("hpgap_never")) return hostDamage;
            if (Mut.On("hpgap_party_too")) downNotDead = false;
            if (Mut.On("hpgap_dead_too")) hostDead = false;
#endif
            if (!switchOn || hostDead || downNotDead || deathAt < 2 || hostDamage < deathAt) return hostDamage;
            return deathAt - 1;
        }

        /// <summary>True when <see cref="DamageHere"/> held the unit short of death (for the log line and the count).</summary>
        public static bool Held(bool switchOn, int hostDamage, bool hostDead, bool downNotDead, int deathAt)
        {
            return DamageHere(switchOn, hostDamage, hostDead, downNotDead, deathAt) != hostDamage;
        }

        /// <summary>
        /// The test bot's "spawn ... hp n" (GameBridge.Botspawn): how much to add to the new unit's base hit points so its
        /// maximum is n (0 when the blueprint already has n or more; the host then lowers them with damage, which the
        /// corrections carry). The host sends the same number with "botspawn", so a joined copy makes the same maximum.
        /// </summary>
        public static int BaseRaise(int wantedHp, int maxHp)
        {
#if COOP_MUT
            if (Mut.On("hpgap_raise_off_by_one")) return wantedHp > maxHp ? wantedHp - maxHp - 1 : 0;
#endif
            return wantedHp > maxHp ? wantedHp - maxHp : 0;
        }
    }
}
