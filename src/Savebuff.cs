namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>Game data scan row 8: the Demoralize hook (src/Main.cs) belongs to "savebuffhost" (see OwnerPart).</summary>
        static readonly OwnerPart SavebuffSkillOwners = new OwnerPart(FeatureSwitches.SaveBuffHost, "src/Savebuff.cs")
            .Patches("SavebuffDemoralizePrefix");
    }

    /// <summary>
    /// Issue #366 (switch "savebuffhost", opt-in until a game run, joined copy only), game-free. A spell's, an area
    /// round's or an on-hit effect's one-shot saving throw is rolled on every copy with its own dice, and the branch of
    /// ContextActionConditionalSaved that the copy's own result picked applies or removes buffs there (Sleep, Color
    /// Spray's stun, Glitterdust's blindness, Web's entangle...). On a joined copy the host's buff list (MatchBuffs,
    /// two corrections) then puts right what its own dice did, so for about half a second a unit is asleep on one screen
    /// only, and the buff's activation (and its Fx) runs extra times there.
    /// With the switch on, a joined copy whose host decides outcomes skips ContextActionApplyBuff and
    /// ContextActionRemoveBuff while a ContextActionConditionalSaved branch runs, for a target whose buffs the host's
    /// corrections carry; the host's buff comes through MatchBuffs, with the host's caster level and DC ("buffparams").
    /// In the terms of docs/design/host-decisions.md this is not a decision to pair: the save result is not sent
    /// (the copies do not roll in the same order, see the issue), the buff list travels as state (latest wins, resent
    /// every correction), the joined copy never applies its own outcome (no wait, no own roll used), and a late list is
    /// simply the next correction. No step of that design is needed.
    /// Since #370/#387 (spell side) the same switch also covers random picks in spells: ContextActionRandomize (one of
    /// several action lists), ContextActionOnRandomTargetsAround and ContextActionOnRandomAreaTarget (which units the
    /// actions land on) roll with each copy's own UnityEngine.Random, so a joined copy would put its buffs on another
    /// branch or other units than the host. Inside such a pick (<see cref="RandomDepth"/>) a joined copy leaves every
    /// buff change to the host for a target whose buffs the corrections carry, the caster's own included (the pick
    /// decides those too). Damage there is the host's already (OutcomePrefix); Fx and floating texts still follow this
    /// copy's own pick.
    /// </summary>
    public sealed class Savebuff
    {
        /// <summary>How deep this copy is inside ConditionalSaved branches now (set by the hooks, reset every tick).</summary>
        public int Depth;
        /// <summary>How deep this copy is inside random picks of spells (ContextActionRandomize, random targets); reset every tick.</summary>
        public int RandomDepth;
        /// <summary>Buff changes left to the host / made here because the target's buffs were not carried.</summary>
        public int SkippedApply, SkippedRemove, OwnUncovered;
        /// <summary>Of the buff changes left to the host, those made inside a random pick (#370/#387).</summary>
        public int SkippedInRandom;
        /// <summary>Game data scan row 8: Demoralize runs (an Intimidate roll and its Shaken/Frightened buffs) left to the host.</summary>
        public int SkippedDemoralize;

        /// <summary>
        /// Game data scan row 8: Demoralize (2.1.7b IL: RunAction rolls a RuleSkillCheck with this copy's dice and adds its
        /// buffs with UnitHelper.AddBuff, not through ContextActionApplyBuff) is skipped whole on a joined copy whose host
        /// decides, for a target whose buffs the corrections carry: the host's roll and buff arrive with its corrections.
        /// ContextActionSkillCheck (Success / Failure lists) is counted as a random pick instead (see LeaveToHost).
        /// </summary>
        public static bool DemoralizeLeftToHost(bool client, bool hostDecides, bool switchOn, bool buffsCovered)
        {
            return client && hostDecides && switchOn && buffsCovered;
        }
        /// <summary>Times a tick found the depth not back at 0 (a branch that threw): reset then.</summary>
        public int DepthResets;

        /// <summary>Save branches run here (ConditionalSaved entered: a saving throw was rolled and its branch picked) and buff
        /// applications made inside one, on any copy and with the switch either way (test bot "savebuff-state", src/Savebuffseen.cs).</summary>
        public int BranchesRun, BranchApplies;

        public void Enter() { Depth++; BranchesRun++; }
        /// <summary>A ContextActionApplyBuff ran (asked by the apply hook before anything else; remove: a ContextActionRemoveBuff).</summary>
        public void NoteBuffAction(bool remove) { if (!remove && Depth > 0) BranchApplies++; }
        public void Leave() { if (Depth > 0) Depth--; }
        public void EnterRandom() { RandomDepth++; }
        public void LeaveRandom() { if (RandomDepth > 0) RandomDepth--; }

        /// <summary>Once a frame, outside any action: actions run synchronously, so both depths must be 0 here.</summary>
        public void Tick() { if (Depth != 0 || RandomDepth != 0) { Depth = 0; RandomDepth = 0; DepthResets++; } }

        /// <summary>
        /// Whether this copy leaves a buff change to the host: a joined copy whose host decides outcomes, switch on, inside
        /// a save branch, for a target (not the caster itself by ToCaster) whose buffs the corrections carry.
        /// </summary>
        public static bool LeaveToHost(bool client, bool hostDecides, bool switchOn, int depth, bool toCaster, bool buffsCovered)
        {
#if COOP_MUT
            if (Mut.On("savebuff_caster_too")) return client && hostDecides && switchOn && depth > 0 && buffsCovered;
            if (Mut.On("savebuff_outside_branch")) return client && hostDecides && switchOn && !toCaster && buffsCovered;
            if (Mut.On("savebuff_uncovered_left")) return client && hostDecides && switchOn && depth > 0 && !toCaster;
#endif
            return client && hostDecides && switchOn && depth > 0 && !toCaster && buffsCovered;
        }

        /// <summary>
        /// The same, with random picks (#370/#387): inside a random pick of a spell every buff change is left to the host,
        /// the caster's own included, for a target whose buffs the corrections carry.
        /// </summary>
        public static bool LeaveToHost(bool client, bool hostDecides, bool switchOn, int depth, int randomDepth, bool toCaster, bool buffsCovered)
        {
#if COOP_MUT
            if (Mut.On("savebuff_random_ignored")) return LeaveToHost(client, hostDecides, switchOn, depth, toCaster, buffsCovered);
            if (Mut.On("savebuff_random_uncovered")) return client && hostDecides && switchOn && (randomDepth > 0 || (depth > 0 && !toCaster && buffsCovered));
#endif
            if (randomDepth > 0) return client && hostDecides && switchOn && buffsCovered;
            return LeaveToHost(client, hostDecides, switchOn, depth, toCaster, buffsCovered);
        }

        public void Reset() { Depth = RandomDepth = 0; SkippedApply = SkippedRemove = OwnUncovered = DepthResets = SkippedInRandom = SkippedDemoralize = 0; }
    }
}
