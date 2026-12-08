namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The guard hooks (src/Game/GameBridge.Guardhost.cs) belong to the switch "guardhost" (see OwnerPart).</summary>
        static readonly OwnerPart GuardhostOwners = new OwnerPart(FeatureSwitches.GuardHost, "src/Guardhost.cs")
            .Patches("GuardhostTickPrefix", "GuardhostTickPostfix");
    }

    /// <summary>
    /// Scene scan row 4 (docs/risks/scene-scan.md, switch "guardhost"), free of game types. A level's guard
    /// (UnitGuardSettings on a spawner: 14 in 4 areas) gets a UnitPartGuard with a range and an OnDetect list.
    /// UnitGuardController.TickOnUnit runs on every copy: a party unit within range that the guard's group sees, and
    /// not yet in its DetectedUnits, is added there and OnDetect runs with that unit as the interacting unit
    /// (2.1.7b IL). The lists start a conversation (the Irovetti tent's guards, RushlightFestivalCamp), a fight
    /// (AxiomiteLair's boss, Lostlarn Keep's secret iron golem) or a summon pool and a fight (Tsanna,
    /// ShrineOfLamashtuFW). Seeing is each copy's own (perception, stealth, light), so a joined copy could detect a
    /// sneaking character the host did not, and start the fight on its side only.
    /// Now only the host's guards detect: a joined copy skips the guard's tick (its own DetectedUnits stay as the save
    /// left them), and the host names what its OnDetect list ran on the host-lists channel, so joined copies ask for
    /// the host's save when it summoned units or played a cutscene. A conversation already goes through the host
    /// (GameBridge.OnDialogStart) and a fight follows the host's units. Off: every copy's guards detect on their own.
    /// </summary>
    public static class Guardhost
    {
        /// <summary>True when this copy's guards must not detect (a joined copy whose host decides, switch on).</summary>
        public static bool SkipHere(bool joinedAndHostDecides, bool switchOn) { return joinedAndHostDecides && switchOn; }

        /// <summary>Host: the tick detected someone new when the guard's set grew.</summary>
        public static bool Detected(int before, int after) { return after > before; }

        /// <summary>The "what" on the host-lists channel.</summary>
        public static string What(string guard, string detected)
        {
            return "guard " + (string.IsNullOrEmpty(guard) ? "?" : guard) + " detected " + (string.IsNullOrEmpty(detected) ? "a party member" : detected);
        }
    }
}
