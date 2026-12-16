using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// How much damage the test bot's "healthtrig-hit" deals (game part: src/Game/GameBridge.Botswitches.cs). Game-free.
    ///
    /// PC run 2026-12-16 (job hollow68): healthtrig and boss-phase were HOLLOW on "healthtrig-hit half -> skip: this area has
    /// no health trigger with a living owner listening". Two causes:
    /// 1. The bot looked for the trigger's unit with GameLogicComponent.GetSubscribingUnit(), which is Fact.GetSubscribingUnit()
    ///    of the component's fact [IL 2.1.7b: Fact's returns null; only OwnedFact&lt;UnitDescriptor|ItemEntity&gt; names a unit].
    ///    UnitHealthTrigger and EvaluatedUnitHealthTrigger are BlueprintArea components (areas dump), so that unit was never
    ///    found, in any area. The trigger names its unit: UnitHealthTrigger.Unit is a BlueprintUnit and HandleDamageDealt fires
    ///    for any damaged unit with that blueprint [IL]; the bot now looks for a living unit of that blueprint in the area.
    /// 2. The scenarios ran in whatever area the chunk had loaded (ch1-olegs), which has no such trigger.
    ///
    /// The game's test [IL 2.1.7b, UnitHealthTrigger.HandleDamageDealt]: after the damage, with t = 0.01 * Percentage * MaxHP
    /// (in doubles, in that order), the actions run when HPLeft + Damage &gt;= t and HPLeft &lt; t. "cross" deals the least
    /// damage that crosses the highest threshold the unit is still at or above; "half" and a number are as before.
    /// </summary>
    public static class Healthcross
    {
        /// <summary>The game's threshold in hit points, computed as its IL does.</summary>
        public static double Threshold(int percentage, int maxHp) { return 0.01 * (double)percentage * (double)maxHp; }

        /// <summary>True when damage that leaves <paramref name="hpAfter"/> fires a trigger at that percentage (the game's own test).</summary>
        public static bool Fires(int hpAfter, int damage, int percentage, int maxHp)
        {
            double t = Threshold(percentage, maxHp);
            return (double)(hpAfter + damage) >= t && (double)hpAfter < t;
        }

        /// <summary>
        /// The damage for "cross": the least that crosses the highest of <paramref name="percentages"/> the unit has not crossed
        /// yet (HPLeft &gt;= threshold). 0 and a reason when none is left to cross; <paramref name="crossed"/> is the percentage.
        /// </summary>
        public static int CrossAmount(int hpLeft, int maxHp, IEnumerable<int> percentages, out int crossed, out string why)
        {
            crossed = -1; why = null;
            if (maxHp < 1 || hpLeft < 1) { why = "the unit has no hit points left"; return 0; }
            foreach (int p in percentages)
                if (p >= 1 && p <= 100 && hpLeft >= Threshold(p, maxHp) && p > crossed) crossed = p;
            if (crossed < 0) { why = "every threshold is crossed already (hit points " + hpLeft + " of " + maxHp + ")"; return 0; }
            int after = (int)Math.Ceiling(Threshold(crossed, maxHp)) - 1;
            while (after > 0 && (double)after >= Threshold(crossed, maxHp)) after--;   // rounding of the double product
            if (after < 0) after = 0;
            return hpLeft - after;
        }
    }
}
