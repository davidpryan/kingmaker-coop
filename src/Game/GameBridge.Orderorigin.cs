using System;
#if !COOP_STUBS
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Parts;
using System.Linq;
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
    // Step 4 (same switch): an order made inside ActionList.Run or by a cutscene command (UnitCommand.Cutscene) is the
    // host's for every unit (#444: a background cutscene's move for player 2's character was cancelled on the host and
    // CommandMoveUnit.IsFinished then saw it as done, so the scene went on without it).
    // Step 5 (same switch, #443): UnitCommands.AddToQueueFirst(UnitCommand cmd) marks its order (FollowUpMarks); such
    // an order, met in OnLocalRun, is a follow-up of an order this copy ran (a charge's attack with IsCharge, a touch
    // spell's touch, a Fast Bombs or kineticist follow-up) and runs here without being sent or cancelled, for any unit.
    // Before, the host cancelled the follow-up of a player 2 character as "belongs to", and player 2's copy sent a
    // plain Attack or Ability that the host rebuilt without the game's flags. No wire field is needed: the mark is the
    // order object on this copy.
    // Step 6 (switch "owneraway", default on after the owner's decision on #378): the party AI's order (origin GameAi,
    // control not lost) for a character whose owner is away - the activity code on the keep-alive (window, Esc menu,
    // background; src/Activity.cs) - is host-decided: the host's brain fights for them, the owner's copy cancels its own
    // brain's orders until the activity clears. Needs "hostwindows" on every copy (it carries the activity).
    // Step 7 (switch "summonowner", opt-in, both copies; the owner's decision on #445): a directly controllable summon
    // of a party member is treated like a party member owned by the summoner's player (Session.OwnerOf follows
    // Session.NoteSummoner), so that player's clicks run on their copy and reach the host, other players' clicks are
    // refused, and its AI follows the same rules as a party member's (steps 3-6).
    // 2026-12-09 (src/Summonlink.cs): every summon of the player's characters and every pet is linked, controllable or
    // not (the game's own summon spells make uncontrollable summons, whose AI orders steps 3 and the host decide), by
    // AfterSummonRule and by the host's sweep (SummonlinkTick); OrderoriginSummonerOfUnit still says which summons a
    // player may click.
    public partial class GameBridge
    {
        /// <summary>From the hooks (Main.cs): enter or leave a scope. Never throws.</summary>
        public static void OrderScopeEnter(OrderScopes.Kind k) { OrderScopes.Enter(k); }
        public static void OrderScopeExit(OrderScopes.Kind k) { OrderScopes.Exit(k); }

        readonly OrderOriginCounts _originCounts = new OrderOriginCounts();
        readonly FollowUpMarks _followUps = new FollowUpMarks();

#if !COOP_STUBS
        /// <summary>Step 6: the unit's owner is away (a window, the Esc menu, out of focus), as this copy can tell.</summary>
        bool OrderoriginOwnerAway(UnitEntityData unit)
        {
            Session session = Session;
            if (unit == null || session == null || session.Mode == SessionMode.Offline) return false;
            int owner = session.OwnerOf(HostId(unit));
            bool isHost = session.Mode == SessionMode.Host;
            return Orderorigin.OwnerAwayFor(isHost, owner, session.LocalId, session.LocalActivity, session.PlayerActivity(owner));   // U4: a joined copy knows a third owner's from the host's records
        }
#endif

        static bool SummonOwnerOn { get { return FeatureSwitches.On(FeatureSwitches.SummonOwner); } }

#if !COOP_STUBS
        /// <summary>
        /// Step 7 (#445): the unit is a directly controllable summon of a party member (UnitPartSummonedMonster.Summoner
        /// in Player.ControllableCharacters, UnitEntityData.IsDirectlyControllable). Notes it in the session, whose
        /// OwnerOf then answers the summoner's owner. False when the switch is off or it is not such a summon.
        /// </summary>
        bool OrderoriginPartySummon(UnitEntityData unit, Session session)
        {
            if (!SummonOwnerOn || unit == null || session == null) return false;
            UnitEntityData summoner = OrderoriginSummonerOfUnit(unit);
            if (summoner == null) return false;
            session.NoteSummoner(HostId(unit), HostId(summoner));
            return true;
        }

        /// <summary>The party member whose directly controllable summon this unit is, or null (never throws).</summary>
        UnitEntityData OrderoriginSummonerOfUnit(UnitEntityData unit)
        {
            try
            {
                UnitPartSummonedMonster part = unit.Get<UnitPartSummonedMonster>();
                if (part == null || !unit.IsDirectlyControllable) return null;
                UnitEntityData summoner = part.Summoner;
                if (summoner == null || summoner == unit || !Kingmaker.Game.Instance.Player.ControllableCharacters.Contains(summoner)) return null;
                return summoner;
            }
            catch (Exception ex) { Once("orderorigin-summon", "Co-op: could not tell who a summon belongs to; it stays the host's: " + ex.Message); return null; }
        }

        /// <summary>
        /// 2026-12-09 (src/Summonlink.cs): the party member this unit follows for ownership, controllable or not: the
        /// summoner of a summon (the game's own summon spells make summons its AI runs, IsDirectlyControllable false) or
        /// the master of a pet; null for anything else. Never throws.
        /// </summary>
        UnitEntityData SummonlinkOfUnit(UnitEntityData unit)
        {
            try
            {
                if (unit == null || unit.Descriptor == null) return null;
                var players = Kingmaker.Game.Instance.Player.ControllableCharacters;
                UnitPartSummonedMonster part = unit.Get<UnitPartSummonedMonster>();
                UnitEntityData summoner = part != null ? part.Summoner : null;
                UnitEntityData master = unit.Descriptor.IsPet ? unit.Descriptor.Master.Value : null;
                string up = Summonlink.Parent(unit.UniqueId, part != null, summoner != null ? summoner.UniqueId : null, summoner != null && players.Contains(summoner),
                    unit.Descriptor.IsPet, master != null ? master.UniqueId : null, master != null && players.Contains(master));
                return up == null ? null : (summoner != null && summoner.UniqueId == up ? summoner : master);
            }
            catch (Exception ex) { Once("summonlink-of", "Co-op: could not tell whose summon or pet a unit is; it stays the host's: " + ex.Message); return null; }
        }

        /// <summary>
        /// Step 7 (#445), Session.SummonerLookup (set by Main): the host id of the party member the unit with this host id
        /// follows (SummonlinkOfUnit), or null. The host asks it when a player's order for a unit it never linked comes in
        /// (a summon already there when a save was loaded, or one forgotten when the list was full). Never throws.
        /// Why not from the scripts (Spawnwatch, "scriptunits"): in 2.1.7b only RuleSummonUnit.OnTrigger calls
        /// UnitPartSummonedMonster.Init with a caster (IL: its only other caller, the story action Summon.RunAction with
        /// AddSummonMechanics, passes the summoned unit itself as summoner), and the host's AfterSummonRule already links
        /// every summon that rule makes, whether a spell or a script ran it.
        /// </summary>
        public string SummonlinkOf(string hostId)
        {
            if (!SummonOwnerOn || string.IsNullOrEmpty(hostId) || !InGame) return null;
            try
            {
                UnitEntityData unit = FindUnit(hostId);
                UnitEntityData up = unit != null ? SummonlinkOfUnit(unit) : null;
                return up != null ? HostId(up) : null;
            }
            catch (Exception ex) { Once("summonlink-lookup", "Co-op: could not look up whose summon or pet a unit is; its orders stay the host's: " + ex.Message); return null; }
        }

        float _summonlinkAt = -100f;
        /// <summary>Summons and pets the host's sweep linked (log and bot "owners").</summary>
        int _summonlinkSwept;

        /// <summary>
        /// Every copy, every Summonlink.SweepSeconds: links every summon and pet among the player's characters to its summoner
        /// or master (pets are never made by a rule the mod sees; a summon in a loaded save neither). NoteSummoner does nothing
        /// for a link already there, so the table changes only when something new is found.
        /// A joined copy links in its own table too (PC 2026-12-09, tables of 3 and 4: C1's copy answered "linked here no,
        /// owner 0" for the soak's dog that the host had linked): a summon or pet has the same summoner or master on every
        /// copy, so the owner it resolves to (the summoner's, from the party list) is the host's answer without waiting for,
        /// or depending on, the host's table.
        /// </summary>
        void SummonlinkTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline || !SummonOwnerOn || !InGame) return;
            float now = Time.realtimeSinceStartup;
            if (now - _summonlinkAt < Summonlink.SweepSeconds) return;
            _summonlinkAt = now;
            foreach (UnitEntityData u in Kingmaker.Game.Instance.Player.ControllableCharacters.ToList())
            {
                if (u == null || session.SummonerOf(HostId(u)) != null) continue;
                UnitEntityData up = SummonlinkOfUnit(u);
                if (up == null) continue;
                session.NoteSummoner(HostId(u), HostId(up));
                if (_summonlinkSwept++ < 20) Log("Co-op: " + (session.Mode == SessionMode.Host ? "" : "(joined copy) ") + u.CharacterName + " (" + u.UniqueId + ") follows " + up.CharacterName + "'s player now (" + (u.Descriptor.IsPet ? "pet" : "summon") + ", controllable " + (u.IsDirectlyControllable ? "yes" : "no") + ")");
            }
        }
#else
        bool OrderoriginPartySummon(object unit, Session session) { return false; }
        public string SummonlinkOf(string hostId) { return null; }
        void SummonlinkTick(Session session) { }
#endif

        /// <summary>Prefix on UnitCommands.AddToQueueFirst (via Hooks, step 5): marks the order as a follow-up.</summary>
        public void OrderoriginMarkFollowUp(object cmd)
        {
            if (cmd == null || (!OrderOriginOn && !OrderHostOn)) return;
            _followUps.Mark(cmd, Time.realtimeSinceStartup);
        }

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
            f.FollowUp = _followUps.Take(cmd, Time.realtimeSinceStartup);   // step 5: queued by a running order (AddToQueueFirst)
            f = OrderScopes.With(f);   // step 2: inside a script, a confusion/fear controller or a UI click
            if (isParty && Orderorigin.Classify(f) == OrderOrigin.Unknown) f.SelectedWithInput = SelectedWithInputNow(unit);
            return f;
        }
#endif

        /// <summary>The unit is selected and a key or mouse button went down or up in this frame (#38's click guess).</summary>
        static bool SelectedWithInputNow(object unit)
        {
#if !COOP_STUBS
            var selection = Kingmaker.UI.Selection.SelectionManager.Instance;   // not SelectionManagerBase.Instance: nothing assigns that one (2.1.7b IL)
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
            bool host = OrderHostOn;
            return new RouteSwitches { HostControlLost = host, HostScripts = host, LocalFollowUps = host, OwnerAway = FeatureSwitches.On(FeatureSwitches.OwnerAway) };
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
            if (!OrderOriginOn && !switches.HostControlLost && !switches.HostScripts && !switches.LocalFollowUps && !switches.OwnerAway) return;
#if !COOP_STUBS
            try
            {
                OrderFacts f = OrderoriginRead(unit as UnitEntityData, cmd as UnitCommand, hostDecidedType, isParty);
                if (isParty && switches.OwnerAway) f.OwnerAway = OrderoriginOwnerAway(unit as UnitEntityData);   // step 6 (#378)
                OrderOrigin origin = Orderorigin.Classify(f);
                route = Orderorigin.Route(origin, f, isParty, switches);
                if (!OrderOriginOn) return;
                tag = Orderorigin.Tag(origin, f);
                if (isParty) _originCounts.Add(tag, type);
            }
            catch (Exception ex) { Once("orderorigin-read", "Co-op: could not tell where an order came from; it follows today's rule and the log names none: " + ex.Message); tag = null; route = OrderRoute.AsToday; }
#endif
        }

        /// <summary>
        /// Bot: "script-move &lt;member&gt; &lt;dx&gt; &lt;dz&gt;": a move for any party member (another player's too) given inside the
        /// script scope, as a story script's RunCommand would give it (design #436 step 4). It checks the routing, not
        /// the ActionList hook itself.
        /// </summary>
        string OrderoriginScriptMove(string[] w)
        {
#if !COOP_STUBS
            if (w.Length < 2) return "fail: script-move <member> [dx] [dz]";
            if (!InGame) return "fail: not in a game";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            float dx = 0, dz = 0;
            if (w.Length > 2) float.TryParse(w[2], System.Globalization.NumberStyles.Float, inv, out dx);
            if (w.Length > 3) float.TryParse(w[3], System.Globalization.NumberStyles.Float, inv, out dz);
            Vector3 target = unit.Position + new Vector3(dx, 0, dz);
            OrderScopes.Enter(OrderScopes.Kind.Script);
            try { unit.Commands.Run(new Kingmaker.UnitLogic.Commands.UnitMoveTo(target, 0.3f)); }
            finally { OrderScopes.Exit(OrderScopes.Kind.Script); }
            return "ok: " + unit.CharacterName + " given a script move to " + target.x.ToString("0.0", inv) + "," + target.z.ToString("0.0", inv);
#else
            return "fail: not in the stand-in build";
#endif
        }

        /// <summary>Bot: "order-origins [no-unknown] [clear]" (party members' orders classified on this copy).</summary>
        string OrderoriginBotAction(string[] w)
        {
            if (w.Length > 0 && w[0] == "script-move") return OrderoriginScriptMove(w);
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
