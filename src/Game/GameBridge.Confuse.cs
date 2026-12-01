using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Commands.Base;
#if !COOP_STUBS
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Parts;
#endif
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "confuse" part (issue #218 step 1). The game's UnitConfusionController (2.1.7b,
    // TickOnUnit) rolls a d100 each round for a unit with UnitCondition.Confusion (25) or AttackNearest (30), stores
    // its forced order in UnitPartConfusion.Cmd and then calls unit.Commands.Run(part.Cmd), which reaches OnLocalRun.
    // Only that very order is treated as host-decided (Confuse.HostDecides): the host runs and sends it, a joined copy
    // cancels its own. No hook, no new message. The client's own d100 still decides PreventDirectControl there (step 2).
    public partial class GameBridge
    {
        readonly ConfuseNotes _confuseNotes = new ConfuseNotes();

#if !COOP_STUBS
        /// <summary>The unit has either confusion condition; the order is the one in its UnitPartConfusion.Cmd.</summary>
        static void ConfuseRead(UnitEntityData unit, UnitCommand cmd, out bool confused, out bool isControllerOrder)
        {
            confused = false; isControllerOrder = false;
            if (unit == null || cmd == null || unit.Descriptor == null) return;
            UnitState state = unit.Descriptor.State;
            confused = state.HasCondition(UnitCondition.Confusion) || state.HasCondition(UnitCondition.AttackNearest);
            if (!confused) return;
            UnitPartConfusion part = unit.Get<UnitPartConfusion>();
            isControllerOrder = part != null && ReferenceEquals(part.Cmd, cmd);
        }
#else
        static void ConfuseRead(UnitEntityData unit, UnitCommand cmd, out bool confused, out bool isControllerOrder) { confused = false; isControllerOrder = false; }
#endif

        /// <summary>From OnLocalRun: true when this party member's order is passed to the session as host-decided.</summary>
        bool ConfuseHostDecides(UnitEntityData unit, UnitCommand cmd, bool isParty)
        {
            if (!isParty) return false;
            bool confused, isControllerOrder;
            try { ConfuseRead(unit, cmd, out confused, out isControllerOrder); }
            catch (System.Exception ex) { Once("confuse-read", "Co-op: could not read a confused character's state; their orders follow ownership: " + ex.Message); return false; }
            if (!Confuse.HostDecides(isParty, confused, isControllerOrder)) return false;
            string line = _confuseNotes.Offer(unit.UniqueId, unit.CharacterName, Time.realtimeSinceStartup);
            if (line != null) Log(line);
            return true;
        }
    }
}
