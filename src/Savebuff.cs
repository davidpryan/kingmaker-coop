namespace KingmakerCoop
{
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
    /// </summary>
    public sealed class Savebuff
    {
        /// <summary>How deep this copy is inside ConditionalSaved branches now (set by the hooks, reset every tick).</summary>
        public int Depth;
        /// <summary>Buff changes left to the host / made here because the target's buffs were not carried.</summary>
        public int SkippedApply, SkippedRemove, OwnUncovered;
        /// <summary>Times a tick found the depth not back at 0 (a branch that threw): reset then.</summary>
        public int DepthResets;

        public void Enter() { Depth++; }
        public void Leave() { if (Depth > 0) Depth--; }

        /// <summary>Once a frame, outside any action: actions run synchronously, so the depth must be 0 here.</summary>
        public void Tick() { if (Depth != 0) { Depth = 0; DepthResets++; } }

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

        public void Reset() { Depth = 0; SkippedApply = SkippedRemove = OwnUncovered = DepthResets = 0; }
    }
}
