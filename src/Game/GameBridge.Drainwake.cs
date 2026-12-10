using System;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Parts;

namespace KingmakerCoop
{
    // Thread "drainwake" (switch "drainwake"), the game part; the rule is src/Drainwake.cs.
    // Read in the IL of 2.1.7b (ikdasm of Assembly-CSharp, 2026-12-10; not yet seen running with this guard):
    // - public static void UnitReturnToConsciousController.MakeUnitConscious(UnitEntityData unit), 554 IL bytes; called by
    //   UnitReturnToConsciousController.Tick (out of combat) and by a Player method that stands up the party. IL_0107..IL_015d:
    //   part = unit.Get<UnitPartNegativeLevels>(); while (part && part.Count >= unit.Descriptor.Progression.CharacterLevel)
    //   { c = part.Count; if (part.RemoveTemporary(false) != c) continue; if (part.RemovePermanent(false) != c) continue;
    //   UberDebug.LogError(...); break; } - never ends with only permanent levels.
    // - UnitPartNegativeLevels (Kingmaker.UnitLogic.Parts): public int Count { get; } (sum of the private Data list's Count);
    //   public int RemoveTemporary(bool all) / RemovePermanent(bool all): with all=false, Aggregate picks one Data (for
    //   RemoveTemporary a non-Permanent one when any, and takes nothing if the pick is Permanent; for RemovePermanent a
    //   Permanent one when any, else any), lowers its Count by 1 (UpdateBuff, or removes it and its buff at 0), returns 1;
    //   0 on an empty list. When the total falls below 1 the part removes itself from its owner (Owner.Remove<>), so the
    //   game's own Get<> afterwards finds none. UnitPart's op_Implicit is a null check.
    // - UnitDescriptor.Progression is a field (UnitProgressionData), CharacterLevel a property; UnitEntityData.Get<T>().
    public partial class GameBridge
    {
        /// <summary>Counts and the once-per-unit log (game-free).</summary>
        internal static readonly Drainwake.Guard DrainwakeGuard = new Drainwake.Guard();

        /// <summary>Hook, before UnitReturnToConsciousController.MakeUnitConscious: takes the negative levels down so its loop ends.</summary>
        public static void DrainwakeBefore(UnitEntityData unit)
        {
            if (unit == null || !FeatureSwitches.On(FeatureSwitches.DrainWake)) return;
            UnitPartNegativeLevels part = unit.Get<UnitPartNegativeLevels>();
            if (part == null || unit.Descriptor == null || unit.Descriptor.Progression == null) return;
            int level = unit.Descriptor.Progression.CharacterLevel;
            if (!Drainwake.Needed(true, part.Count, level)) return;
            Drainwake.Result r = Drainwake.Run(level, () => part.Count, () => part.RemoveTemporary(false), () => part.RemovePermanent(false));
            string line = DrainwakeGuard.Note(unit.UniqueId, unit.CharacterName, r);
            GameBridge bridge = Main.Bridge;
            if (line != null && bridge != null) bridge.Log(line);
        }
    }
}
