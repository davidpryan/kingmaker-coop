using System;

namespace KingmakerCoop
{
    // Thread "dispelhost" (switch "dispelhost", both copies): whether a dispel magic check (RuleDispelMagic: a d20 plus
    // caster level against a DC) succeeds is the host's, on the host-decisions channel (src/Decisions.cs, domain "dispel").
    // The game removes the buff (Buff.Remove) or ends the area (AreaEffectEntityData.ForceEnd) inside the rule's own
    // OnTrigger, so a joined copy's own roll changed state at once, and the host's correction put it back or took it
    // away a moment later. Now the host sends its result; a joined copy removes only when the host said "success", and
    // when no result is here yet it removes nothing (the host's buff list corrects it within a second). No game types here.
    public static class Dispelres
    {
        // The dispel hooks (src/Game/GameBridge.Dispelres.cs) belong to "dispelhost"; DispelSuccessPrefix is declared here
        // (OwnerPart), the older four in HookOwners.Patches.
        public const string SuccessPrefix = "DispelSuccessPrefix";

        public const string Domain = "dispel";
        public const string Success = "1", Failed = "0";

        /// <summary>"&lt;caster host id&gt;&gt;&lt;target host id&gt;&gt;&lt;what&gt;": what is a buff's blueprint guid or an area key (Areadecide.AreaKey); null when too long.</summary>
        public static string Subject(string casterHostId, string targetHostId, string what)
        {
            string s = (string.IsNullOrEmpty(casterHostId) ? "none" : casterHostId) + ">" + (string.IsNullOrEmpty(targetHostId) ? "none" : targetHostId) + ">" + (what ?? "?");
            return s.Length > Decisions.MaxSubject ? null : s;
        }

        public static string Value(bool success) { return success ? Success : Failed; }

        /// <summary>The host's value read back; null when it is neither.</summary>
        public static bool? Parse(string value) { return value == Success ? true : value == Failed ? (bool?)false : null; }

        /// <summary>Joined copy: may the rule's removal go through? Only on the host's success; with no answer (null) it does not.</summary>
        public static bool AllowRemoval(bool? hostSuccess) { return hostSuccess == true; }

        /// <summary>
        /// Joined copy: what the rule reports as its result (RuleDispelMagic.Success, read by the rule's own removal and by
        /// ContextActionDispelMagic for OnSuccess/OnFail, the dispel-failed trigger and "stop after the first removed"):
        /// the host's when it came, so the action's loop tries the same buffs as the host's; with no answer, its own (as
        /// before: nothing is removed here, and the loop goes on as this copy's roll says).
        /// </summary>
        public static bool Reported(bool? hostSuccess, bool own) { return hostSuccess ?? own; }

        /// <summary>
        /// Joined copy, after the rule: must the bridge remove the buff (or end the area) itself? Only when the host
        /// succeeded and it is still there, i.e. the game's own removal did not run for the reported success (the forced
        /// result could not be put into the rule, or the rule removes by another path).
        /// </summary>
        public static bool RemoveHere(bool? hostSuccess, bool stillThere) { return hostSuccess == true && stillThere; }

        public enum Follow { Same, HostRemoved, HostKept, NoAnswer }

        /// <summary>How the host's result relates to this copy's own roll (for the log).</summary>
        public static Follow Compare(bool? hostSuccess, bool own)
        {
            if (hostSuccess == null) return Follow.NoAnswer;
            if (hostSuccess.Value == own) return Follow.Same;
            return hostSuccess.Value ? Follow.HostRemoved : Follow.HostKept;
        }
    }

    public static partial class HookOwners
    {
        static readonly OwnerPart DispelresOwners = new OwnerPart(FeatureSwitches.DispelHost, "src/Dispelres.cs").Patches(Dispelres.SuccessPrefix);
    }
}
