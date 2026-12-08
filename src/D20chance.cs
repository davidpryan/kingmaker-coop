using System.Globalization;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The ModifyD20 hooks (src/Game/GameBridge.D20chance.cs) belong to the switch "d20chance" (see OwnerPart).</summary>
        static readonly OwnerPart D20chanceOwners = new OwnerPart(FeatureSwitches.D20Chance, "src/D20chance.cs")
            .Patches("D20ChancePrefix", "D20ChancePostfix");
    }

    /// <summary>
    /// Blueprint scan 2026-12-08 (docs/risks/blueprint-scan-random.md, row 1; switch "d20chance"), free of game types.
    /// The game's ModifyD20 component (2.1.7b: Kingmaker.Designers.Mechanics.Facts.ModifyD20, a buff component on
    /// RuleRollD20) can replace a d20 with a fixed number, and with "WithChance" it first draws
    /// <c>UnityEngine.Random.Range(0, 101) &lt; Chance</c> straight from the shared stream, not through the rules' dice
    /// (RulebookEvent.Dice.D), so "attackhost" never replays that draw. The Lantern King's curse uses it for every
    /// d20 of the final fight (the party's rolls become a 1 on 10 to 40 %, its enemies' a 20). On a joined copy that
    /// draw differs from the host's, and an overridden roll draws no die at all, which also moves the order of the
    /// dice the attack tape replays.
    /// The host sends, per roll the component looked at, whether the chance passed ("1": the replacement was applied);
    /// a joined copy asks the host decision channel (domain "d20mod") and either skips the component (host: "0") or runs
    /// it with its chance draw taken out (host: "1"). Without the host's answer it draws its own, says so, and compares
    /// when the answer comes late (the store drops it).
    /// </summary>
    public static class D20chance
    {
        /// <summary>The subject on the host decision channel (domain "d20mod"): the roller's host id and the buff's blueprint name.</summary>
        public static string Subject(string hostUnitId, string buffName) { return (hostUnitId ?? "") + "|" + (buffName ?? ""); }

        public static string Value(bool applied) { return applied ? "1" : "0"; }

        /// <summary>True when the host's value says the replacement was applied; null for anything that is not "1" or "0".</summary>
        public static bool? Parse(string value)
        {
            if (value == "1") return true;
            if (value == "0") return false;
            return null;
        }

        /// <summary>What a joined copy does with the host's answer for one run of the component.</summary>
        public enum Plan { OwnDraw, Skip, ForceApply }

        public static Plan PlanFor(string hostValue)
        {
            bool? v = Parse(hostValue);
            if (v == null) return Plan.OwnDraw;
            return v.Value ? Plan.ForceApply : Plan.Skip;
        }

        /// <summary>The line the first answers are logged with.</summary>
        public static string Line(string unit, string buff, bool applied)
        {
            return "Co-op: d20 chance: the host's answer for " + unit + " (" + buff + "): " + (applied ? "the roll is replaced" : "the roll stays");
        }

        public static string Report(int sent, int used, int own, int skipped, int forced)
        {
            return string.Format(CultureInfo.InvariantCulture, "d20chance: sent {0}, used {1} (skipped {2}, forced {3}), own draws {4}", sent, used, skipped, forced, own);
        }
    }
}
