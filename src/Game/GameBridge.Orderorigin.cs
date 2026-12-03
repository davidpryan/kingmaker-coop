using System;
#if !COOP_STUBS
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Parts;
#endif
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: "orderorigin" (design docs/design/order-origin.md, issue #436). Game-facing code lives in
    // src/Game/ and src/Main.cs; the rules are in src/Orderorigin.cs.
    //
    // Step 1 (switch "orderorigin", default on, log only): OnLocalRun reads a few fields of the order and the unit
    // (UnitCommand.CreatedByPlayer, AiAction, Cutscene; UnitEntityData.IsDirectlyControllable; the confusion part's
    // Cmd; UnitState.IsPanicked), classifies the order once, and names the origin in the order log line, the bot's
    // "last-order" and the blackbox record. Which copy runs the order is not changed by this step.
    // Members read in the 2.1.7b IL: UnitCommand.CreatedByPlayer (public bool field, set by ClickGroundHandler.RunCommand,
    // ClickUnitHandler.OnClick, ClickMapObjectHandler.TryInteract before UnitCommands.Run), UnitCommand.AiAction
    // (property, set by AiBrainController.SelectAction before Run), UnitCommand.Cutscene (bool property),
    // UnitEntityData.IsDirectlyControllable (bool property), UnitState.IsPanicked (bool property).
    //
    // Step 2 (same switch, still log only): scope counters (OrderScopes, src/Orderorigin.cs) set by hooks around
    // ActionList.Run (the autonomy pair), UnitConfusionController.TickOnUnit (the confusion pair),
    // UnitFearController.TickOnUnit, and the ability clicks that do not set CreatedByPlayer:
    // ClickWithSelectedAbilityHandler.OnClick, MechanicActionBarSlot(.Ability/.Item/.MemorizedSpell/.SpontaneusSpell/
    // .SpontaneusConvertedSpell).OnClick, InteractiveObjectOvertipController.OnClick (signatures read in 2.1.7b).
    //
    // Step 3 (switch "orderhost", opt-in, both copies): an order of the game's AI for a party member whose control the
    // rules took away (confused, panicked, PreventDirectControl, an uncontrollable faction) goes to the session as a
    // host-decided order: the host runs and sends it, joined copies cancel their own (Orderorigin.Route). Confusion's
    // narrow rule (#428, Confuse.HostDecides) is the subset of this for confusion; it stays as the fallback while
    // "orderhost" is off or the facts cannot be read.
    public partial class GameBridge
    {
        /// <summary>From the hooks (Main.cs): enter or leave a scope. Never throws.</summary>
        public static void OrderScopeEnter(OrderScopes.Kind k) { OrderScopes.Enter(k); }
        public static void OrderScopeExit(OrderScopes.Kind k) { OrderScopes.Exit(k); }

        readonly OrderOriginCounts _originCounts = new OrderOriginCounts();

        static bool OrderOriginOn { get { return FeatureSwitches.On(FeatureSwitches.OrderOrigin); } }

#if !COOP_STUBS
        /// <summary>The facts of step 1, from fields only. hostDecidedType: the described order is host-decided by kind.</summary>
        OrderFacts OrderoriginRead(UnitEntityData unit, UnitCommand cmd, bool hostDecidedType, bool isParty)
        {
            var f = new OrderFacts { Remote = ApplyingRemote, HostDecidedType = hostDecidedType };
            if (unit == null || cmd == null) return f;
            f.CreatedByPlayer = cmd.CreatedByPlayer;
            f.AiAction = cmd.AiAction != null;
            f.Cutscene = cmd.Cutscene;
            f.NotDirectlyControllable = !unit.IsDirectlyControllable;
            UnitState state = unit.Descriptor != null ? unit.Descriptor.State : null;
            if (state != null)
            {
                f.Confused = state.HasCondition(UnitCondition.Confusion) || state.HasCondition(UnitCondition.AttackNearest);
                f.Panicked = state.IsPanicked;
            }
            if (f.Confused)
            {
                UnitPartConfusion part = unit.Get<UnitPartConfusion>();
                f.ConfusionOrder = part != null && ReferenceEquals(part.Cmd, cmd);
            }
            // Last resort, party members only and only when nothing else named it: the "selected + input this frame"
            // guess the refusal line has used since #38.
            f = OrderScopes.With(f);   // step 2: inside a script, a confusion/fear controller or a UI click
            if (isParty && Orderorigin.Classify(f) == OrderOrigin.Unknown) f.SelectedWithInput = SelectedWithInputNow(unit);
            return f;
        }
#endif

        /// <summary>The unit is selected and a key or mouse button went down or up in this frame (#38's click guess).</summary>
        static bool SelectedWithInputNow(object unit)
        {
#if !COOP_STUBS
            var selection = global::SelectionManagerBase.Instance;
            var data = unit as UnitEntityData;
            if (selection == null || data == null || !selection.IsSelected(data)) return false;
            return Input.anyKeyDown || Input.GetMouseButtonUp(0) || Input.GetMouseButtonUp(1);
#else
            return false;
#endif
        }

        static bool OrderHostOn { get { return FeatureSwitches.On(FeatureSwitches.OrderHost); } }

        /// <summary>The rows of the design's table switched on now (steps 3-6).</summary>
        static RouteSwitches OrderRouteSwitches()
        {
            return new RouteSwitches { HostControlLost = OrderHostOn };
        }

        /// <summary>
        /// From OnLocalRun: classifies the order when any origin switch is on. tag: for the log ("ai, control lost"),
        /// null when "orderorigin" is off or the facts could not be read (then the line is as before); counted for
        /// party members. route: what the switched-on rows say (AsToday when the facts could not be read).
        /// </summary>
        void OrderoriginDecide(object unit, object cmd, bool hostDecidedType, bool isParty, string type, out string tag, out OrderRoute route)
        {
            tag = null; route = OrderRoute.AsToday;
            RouteSwitches switches = OrderRouteSwitches();
            if (!OrderOriginOn && !switches.HostControlLost) return;
#if !COOP_STUBS
            try
            {
                OrderFacts f = OrderoriginRead(unit as UnitEntityData, cmd as UnitCommand, hostDecidedType, isParty);
                OrderOrigin origin = Orderorigin.Classify(f);
                route = Orderorigin.Route(origin, f, isParty, switches);
                if (!OrderOriginOn) return;
                tag = Orderorigin.Tag(origin, f);
                if (isParty) _originCounts.Add(tag, type);
            }
            catch (Exception ex) { Once("orderorigin-read", "Co-op: could not tell where an order came from; it follows today's rule and the log names none: " + ex.Message); tag = null; route = OrderRoute.AsToday; }
#endif
        }

        /// <summary>Bot: "order-origins [no-unknown] [clear]" (party members' orders classified on this copy).</summary>
        string OrderoriginBotAction(string[] w)
        {
            if (w.Length == 0 || w[0] != "order-origins") return null;
            bool noUnknown = false, clear = false;
            for (int i = 1; i < w.Length; i++)
            {
                if (w[i] == "no-unknown") noUnknown = true;
                else if (w[i] == "clear") clear = true;
                else return "fail: order-origins [no-unknown] [clear]";
            }
            if (!OrderOriginOn) return "skip: switch orderorigin is off";
            string answer = _originCounts.Answer(noUnknown);
            if (clear) _originCounts.Clear();
            return answer;
        }
    }
}
