using Kingmaker.EntitySystem.Entities;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    // Part of GameBridge: the "hpgap" part (switch "hpgap", client, on by default). The rule is game-free in
    // src/Hpgap.cs. ApplySnapshot asks HpgapDamage for the damage to set on a unit (the correction and both revive
    // paths): the host's, unless that would kill here a creature that the host has alive and that dies (not falls
    // unconscious) at its hit points.
    // Each unit held short of death is logged once, with this copy's and the host's numbers.
    //
    // Game members used (2.1.7b, compiled against; the death rule read from UnitLifeController.TickOnUnit's IL, see
    // src/Hpgap.cs; not run): UnitEntityData.Stats.HitPoints (ModifiableValue, int), DamageNonLethal, Damage,
    // IsPlayerFaction; UnitState.AllowDyingCondition and IsRegenerate (CountableFlag, bool), CharacterName.
    public partial class GameBridge
    {
        int _hpgapHeld;

        /// <summary>The damage to set on <paramref name="unit"/> from the host's correction <paramref name="s"/>.</summary>
        int HpgapDamage(UnitEntityData unit, UnitSnapshot s)
        {
            bool on = FeatureSwitches.On(FeatureSwitches.HpGap);
            var state = unit.Descriptor.State;
            bool downNotDead = unit.IsPlayerFaction || state.AllowDyingCondition || state.IsRegenerate;
            int before = (int)unit.Stats.HitPoints - unit.DamageNonLethal;   // the damage at which this copy's game kills it
            int damage = Hpgap.DamageHere(on, s.Damage, s.Dead, downNotDead, before);
            if (damage != s.Damage)
            {
                _hpgapHeld++;
                Once("hpgap-" + unit.UniqueId, "Co-op: " + unit.CharacterName + " lives on the host with " + s.Damage + " damage, which would kill it here (" + before
                    + " hit points on this copy, so its maximum is lower here); kept at 1 hit point until the host's death (" + _hpgapHeld + " corrections held this session)");
            }
            return damage;
        }
    }
}
