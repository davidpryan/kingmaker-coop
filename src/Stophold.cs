using System;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    /// <summary>
    /// #377 (switch "stophold"): the game's Stop and Hold commands (the "Stop" and "Hold" key bindings and the menu-bar
    /// buttons, all ending in SelectionManagerBase.Stop() / .Hold()) act on the selected units directly, not through
    /// UnitCommands.Run, so the order hook never saw them: a character stopped on one copy only. With the switch on the
    /// mod takes the call over and sends each selected unit through the session like any other order (Session.OnLocalCommand:
    /// only the owner's copy runs it and sends it; the host runs it and relays it to the others; held while the host saves).
    /// Game part: src/Game/GameBridge.Stophold.cs. Game-free.
    /// </summary>
    public static class Stophold
    {
        /// <summary>
        /// Does the mod take this Stop or Hold call over? Only in a session, in a game, in the normal or paused mode.
        /// Not in turn-based combat: TurnController.TickMovement calls SelectionManagerBase.Stop() itself on every copy
        /// (the auto-stop after the first move action), and turn-based co-op has its own rules; left as before there.
        /// </summary>
        public static bool Routes(bool switchOn, bool inSession, bool inGame, bool normalMode, bool turnBased)
        {
#if COOP_MUT
            if (Mut.On("stophold_in_turns")) turnBased = false;   // twin: the turn-based auto-stop is taken over too
#endif
            return switchOn && inSession && inGame && normalMode && !turnBased;
        }

        /// <summary>The order kinds this part adds.</summary>
        public static bool IsStopOrHold(CommandKind kind) { return kind == CommandKind.Stop || kind == CommandKind.Hold; }

        /// <summary>What the order does to the unit, in the words of the log.</summary>
        public static string Describe(CommandKind kind)
        {
            return kind == CommandKind.Hold ? "hold (stays where it is, stops moving)" : kind == CommandKind.Stop ? "stop (all orders not yet begun, targets cleared)" : kind.ToString();
        }
    }
}
