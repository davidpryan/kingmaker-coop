namespace KingmakerCoop
{
    /// <summary>
    /// Issue #367 (switch "killhost", on by default, joined copy only), game-free. ContextActionKillTarget.RunAction
    /// (save-or-die spells, after each copy's own saving throw) sets the target's MarkedForDeath on whichever copy failed
    /// the save, so a unit could die on player 2's copy only and be stood up again by the corrections seconds later. A
    /// joined copy whose host decides outcomes leaves the kill to the host: the host's death reaches it with the
    /// snapshot's Dead (ApplySnapshot pushes a unit over after two corrections, as for any death by damage).
    /// In the terms of docs/design/host-decisions.md this is not a decision to pair: the joined copy never kills by
    /// itself (no own roll, no wait), and the host's result travels as state (the unit's Dead flag, latest wins, resent
    /// with every correction), so a late result is simply the next correction. No step of that design is needed; the
    /// per-round save-or-die (BuffSaveOrDieEachRound) is #365's "roundsavehost".
    /// </summary>
    public static class Killhost
    {
        /// <summary>Kills left to the host so far on this copy (for the log and the bot).</summary>
        public static int Skipped;
        /// <summary>Kills run here although the host decides, because no correction named the unit lately.</summary>
        public static int OwnUncovered;

        /// <summary>
        /// Whether this copy leaves a kill to the host: only a joined copy whose host decides outcomes, with the switch on,
        /// and only for a unit the host's corrections name (else the host's death could never reach it: it is killed here).
        /// </summary>
        public static bool LeaveToHost(bool client, bool hostDecides, bool switchOn, bool seen)
        {
#if COOP_MUT
            if (Mut.On("killhost_unseen_left")) return client && hostDecides && switchOn;
            if (Mut.On("killhost_host_leaves")) return hostDecides && switchOn && seen;
#endif
            return client && hostDecides && switchOn && seen;
        }
    }
}
