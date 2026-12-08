using System;

namespace KingmakerCoop
{
    // Thread "srhost" (switch "srhost", both copies): the spell resistance roll of a single-target spell is the host's, on
    // the host-decisions channel (src/Decisions.cs, domain "sr"). The game rolls one d20 in RuleSpellResistanceCheck
    // (AbilityExecutionProcess.DoApplyEffect), and a resisted spell applies nothing, so each copy used to rule on its own
    // whether the debuff, buff or summon of the spell happened (damage and healing were already the host's). The rule
    // runs in one go, so a joined copy cannot wait: it asks at the rule's end, and when the host's result is there and
    // differs it forces its own rule's outcome (IgnoreSpellResistance for "overcome", TargetIsImmune for "resisted");
    // with no result it keeps its own and tells the store, which compares when the host's comes. Areas have their own
    // channel (src/Areadecide.cs, domain "areasr") and are left out. No game, Unity or Steam types here.
    public static class Spellres
    {
        public const string Domain = "sr";

        /// <summary>The subject of one spell on one target: "&lt;caster host id&gt;&gt;&lt;target host id&gt;&gt;&lt;ability guid&gt;"; null when too long for the channel.</summary>
        public static string Subject(string casterHostId, string targetHostId, string abilityGuid)
        {
            string s = (string.IsNullOrEmpty(casterHostId) ? "none" : casterHostId) + ">" + (targetHostId ?? "?") + ">" + (string.IsNullOrEmpty(abilityGuid) ? "none" : abilityGuid);
            return s.Length > Decisions.MaxSubject ? null : s;
        }

        /// <summary>
        /// The host's value for a check with no roll (the target has no spell resistance and is not immune). Both copies
        /// count every check of a subject: the joined copy's Ask in the prefix uses an occurrence before it can know
        /// whether there is a roll, so the host sends one for every check too, or the counts part and every later host
        /// result for that caster, target and spell is dropped as late (second review pass, 2026-12-08).
        /// </summary>
        public const string NoRoll = "-";

        /// <summary>Whether a host value is <see cref="NoRoll"/>.</summary>
        public static bool IsNoRoll(string value) { return value == NoRoll; }

        /// <summary>What a joined copy has to do to its own rule to match the host's result.</summary>
        public enum Fix { None, ForceOvercome, ForceResisted }

        /// <summary>The host's result (overcome true / resisted false) against this copy's own rule result.</summary>
        public static Fix Reconcile(bool hostOvercame, bool ownResisted)
        {
            if (hostOvercame && ownResisted) return Fix.ForceOvercome;
            if (!hostOvercame && !ownResisted) return Fix.ForceResisted;
            return Fix.None;
        }
    }
}
