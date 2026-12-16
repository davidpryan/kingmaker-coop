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
        /// PC job 2026-12-16-r15-rerun (healthtrig): "healthtrig-hit cross -> ok: 52 damage to Cephal Lorentus, crossing 80 %; hit
        /// points left 222 of 257": the unit took 35 of the 52 asked (its own reduction, which the bot cannot read beforehand), stayed
        /// over 80 % (205.6) and nothing fired; the step said ok, and the scenario failed 15 s later on "sent 0". "cross" now hits
        /// again until the threshold is crossed (at most <see cref="MaxHits"/> hits), asking each time for what is still needed scaled
        /// by how much of the last ask landed, and fails, naming what landed, when it never crosses.
        /// </summary>
        public const int MaxHits = 6;

        /// <summary>The next ask: <paramref name="need"/> more hit points to cross, when <paramref name="dealt"/> of <paramref name="asked"/> landed last time.</summary>
        public static int NextAsk(int need, int asked, int dealt)
        {
            if (need < 1) return 0;
            if (asked < 1 || dealt >= asked) return need;
            if (dealt < 1) return Math.Min(100000, Math.Max(need, asked) * 2);   // nothing landed: a flat reduction at least this big
            double scaled = Math.Ceiling((double)need * asked / dealt);
            return (int)Math.Min(100000, Math.Max(need, scaled));
        }

        /// <summary>The answer after the hits: ok when the threshold was crossed, else a fail naming what landed.</summary>
        public static string HitAnswer(string unit, int asked, int dealt, int hits, bool crossed, int percentage, int hpLeft, int maxHp)
        {
            string what = asked + " damage asked, " + dealt + " taken, in " + hits + " hit(s) on " + unit + "; hit points left " + hpLeft + " of " + maxHp;
            return crossed ? "ok: " + what + ", crossing " + percentage + " %" : "fail: " + what + ", still at or over " + percentage + " % (" + Threshold(percentage, maxHp).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "): the trigger cannot have fired";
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
