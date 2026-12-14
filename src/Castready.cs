using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// The test bot's caster choice ("pick ... caster", src/TestBot.cs) and the reason in "ability-use"'s skip (game part
    /// "cast-blocked" in src/Game/GameBridge.BotCombat.cs). PC rerun round 4 2026-12-14: buffparams, roundsave and
    /// timed-buff-clock passed hollow on "H ability-use 2 HoldPerson at spawned -> skip: Amiri cannot use HoldPerson now" (round 3
    /// too, for roundsave and timed-buff-clock): "pick hosts 2|1|any owned H" took Amiri, a barbarian.
    ///
    /// [IL 2.1.7b] AbilityData.IsAvailableForCast is false for a spell while UnitState.SpellCastingForbidden is set (and when the
    /// body is polymorphed without the natural-spell feature, among other checks). StandartRageBuff carries ForbidSpellCasting
    /// (blueprint dump), and rage is a toggle (StandartRageActivateableAbility). [guess] that Amiri's rage switched on when the
    /// spawned enemy started the fight is what blocked the cast; the next run's skip names the buff that forbids it.
    /// So "caster" passes over members who cannot cast spells now or who have a toggle whose buff forbids spells, while
    /// another member fits; with none, the old choice stands and ability-use says why it cannot cast.
    /// </summary>
    public static class Castready
    {
        /// <summary>Why the member cannot be counted on to cast a spell, or null. <paramref name="forbiddenNow"/>: SpellCastingForbidden;
        /// <paramref name="forbiddingBuffs"/>: buffs on it that forbid spells; <paramref name="forbiddingToggles"/>: its toggles whose
        /// buff forbids spells (on or off: rage switches on by itself in a fight).</summary>
        public static string Why(bool forbiddenNow, bool polymorphed, IEnumerable<string> forbiddingBuffs, IEnumerable<string> forbiddingToggles)
        {
            var parts = new List<string>();
            List<string> buffs = (forbiddingBuffs ?? Enumerable.Empty<string>()).Where(x => !string.IsNullOrEmpty(x)).ToList();
            List<string> toggles = (forbiddingToggles ?? Enumerable.Empty<string>()).Where(x => !string.IsNullOrEmpty(x)).ToList();
            if (forbiddenNow) parts.Add("spell casting is forbidden now" + (buffs.Count > 0 ? " (by " + string.Join(", ", buffs.ToArray()) + ")" : ""));
            if (polymorphed) parts.Add("polymorphed");
            if (toggles.Count > 0) parts.Add("has a toggle that forbids spells (" + string.Join(", ", toggles.ToArray()) + ")");
            return parts.Count == 0 ? null : string.Join("; ", parts.ToArray());
        }

        /// <summary>The game part's answer to "cast-blocked &lt;member&gt;": "yes: &lt;why&gt;" or "no".</summary>
        public static string Answer(string name, string why) { return why == null ? "no: " + name + " can cast spells" : "yes: " + name + ": " + why; }

        /// <summary>True when that answer says the member is not one to pick as a caster.</summary>
        public static bool Blocked(string answer) { return answer != null && answer.StartsWith("yes", System.StringComparison.Ordinal); }
    }
}
