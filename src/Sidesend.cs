using System;

namespace KingmakerCoop
{
    /// <summary>
    /// Which units' sides (factions) the host puts in its snapshots. Game-free: GameBridge asks this for each unit.
    ///
    /// Sides were sent only in combat, so a side changed out of combat never reached the joined copies, which then kept
    /// the old side: PC run q886, faction-swap (Valerie stayed Mobs and her owner's orders were cancelled as "control
    /// lost") and ch5-bard-defection (a Kobold Sentinel the host moved from Mobs to Neutrals stayed Mobs on the joined
    /// copy, so the mid-state compare differed). A side is sent in combat, during a full recovery, for player-side units,
    /// for a unit not on its blueprint's side, and from then on for every unit once its side has been sent: a unit that
    /// goes back to its blueprint's side out of combat is then still seen. A snapshot delta carries a side only when it
    /// changed (Snapdelta FSide), so the steady cost is small; each joined copy applies it on its own, for 2-4 players.
    /// </summary>
    public static class Sidesend
    {
        public static bool Send(bool inCombat, bool recoverFull, bool playerSide, bool offBlueprintSide, bool sentBefore)
        {
            return inCombat || recoverFull || playerSide || offBlueprintSide || sentBefore;
        }
    }
}
