using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using Kingmaker.UnitLogic.Commands.Base;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    // Part of GameBridge: Stop and Hold (#377, switch "stophold"; rule in src/Stophold.cs).
    //
    // What the game does (2.1.7b IL): Game.Initialize binds the keys "Stop" and "Hold" to Game.UI.SelectionManager.Stop()
    // and .Hold() (lambdas <Initialize>b__136_4 and _5); IngameMenuController.Stop() / .Hold() (the menu-bar buttons)
    // and the console UI call the same two methods. Each runs over SelectionManagerBase.SelectedUnits (a
    // List<UnitEntityData>):
    //   Stop: unit.HoldState = false; unit.Commands.InterruptAll(c => !c.IsStarted);
    //         unit.CombatState.LastTarget = null; unit.CombatState.ManualTarget = null;
    //   Hold: unit.HoldState = true; unit.Commands.InterruptMove();
    // None of it goes through UnitCommands.Run, so the order hook never saw it. TurnController.TickMovement also calls
    // SelectionManagerBase.Stop() (the turn-based auto-stop after the first move action); in turn-based combat the call
    // is left to the game, as before.
    //
    // With the switch on, a prefix on both methods does their work itself, unit by unit, after asking the session as
    // for any order (Session.OnLocalCommand with an order of kind Stop or Hold): a unit of this player is stopped here
    // and the order is sent (a client to the host; the host to everyone); a unit of another player is left alone here,
    // with the usual "belongs to" line. On the host, Execute does the same work for an order a player sent and the session
    // relays it, held while the host saves (#23) like any order.
#if !COOP_STUBS
    public partial class GameBridge
    {
        /// <summary>Prefix on SelectionManagerBase.Stop() / .Hold(): false when the mod did the work (or refused it) itself.</summary>
        public bool StopholdOnSelection(SelectionManagerBase selection, bool hold)
        {
            Session session = Session;
            if (ApplyingRemote || selection == null || session == null) return true;
            GameModeType mode = Game.Instance.CurrentMode;
            bool normal = mode == GameModeType.Default || mode == GameModeType.Pause;
            if (!Stophold.Routes(FeatureSwitches.On(FeatureSwitches.StopHold), session.Mode != SessionMode.Offline, InGame, normal, InTurnBasedCombat())) return true;

            List<UnitEntityData> selected = selection.SelectedUnits != null ? selection.SelectedUnits.ToList() : new List<UnitEntityData>();
            CommandKind kind = hold ? CommandKind.Hold : CommandKind.Stop;
            foreach (UnitEntityData unit in selected)
            {
                if (unit == null) continue;
                bool isParty = Game.Instance.Player.ControllableCharacters.Contains(unit);
                string id = HostId(unit);
                var cmd = new CommandMsg { UnitId = id, Kind = kind };
                bool allowed = session.OnLocalCommand(id, cmd, isParty);
                TraceOrder(unit, kind.ToString(), session.LastVerdict, isParty, allowed, true);
                BlackboxOrder(id, kind.ToString(), session.LastVerdict, isParty, allowed);   // thread "blackbox"
                if (allowed) StopholdApply(unit, hold);
                else { LocalRefuseOrder(id, unit.CharacterName, unit, isParty, session.LastVerdict); }   // #38: "belongs to" on screen
            }
            return false;
        }

        /// <summary>What SelectionManagerBase.Stop / .Hold do to one unit (2.1.7b IL, see the top of this file).</summary>
        void StopholdApply(UnitEntityData unit, bool hold)
        {
            if (unit == null) return;
            if (hold)
            {
                unit.HoldState = true;
                if (unit.Commands != null) unit.Commands.InterruptMove();
                return;
            }
            unit.HoldState = false;
            if (unit.Commands != null) unit.Commands.InterruptAll(new Func<UnitCommand, bool>(StopholdNotStarted));
            if (unit.CombatState != null) { unit.CombatState.LastTarget = null; unit.CombatState.ManualTarget = null; }
        }

        static bool StopholdNotStarted(UnitCommand c) { return !c.IsStarted; }

        /// <summary>From Execute: a Stop or Hold another copy sent (relayed by the host, or sent to it by the owner).</summary>
        void StopholdExecute(UnitEntityData unit, CommandMsg msg)
        {
            _remoteOrders++;
            Log("Order for " + unit.CharacterName + " - from another player: " + Stophold.Describe(msg.Kind));
            StopholdApply(unit, msg.Kind == CommandKind.Hold);
        }
    }
#endif
}
