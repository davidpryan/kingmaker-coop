using System;
using System.Collections.Generic;
using Kingmaker.EntitySystem.Entities;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Facts;
using Kingmaker.Designers.EventConditionActionSystem.Events;
using Kingmaker.ElementsSystem;
using Kingmaker.Items;
using Kingmaker.PubSubSystem;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "itemtrig" part (game data scan row 11, switch "itemtrig", joined copy). The rule is
    // game-free in src/Itemtrig.cs; the channel, the lines and the drain are the health triggers' (GameBridge.Healthtrig.cs,
    // kinds itemadd / itemrem).
    // Checked in the 2.1.7b IL (read in the cloud from the test copy's Assembly-CSharp.dll; nothing here has run in the
    // game): ItemTrigger is a GameLogicComponent and an IItemsCollectionHandler + IGlobalSubscriber with public fields
    // BlueprintItem Item, ActionList OnAddActions, ActionList OnRemoveActions. public void HandleItemsAdded(ItemsCollection
    // collection, ItemEntity item, int count) and HandleItemsRemoved(same parameters) test item.Blueprint == Item, then
    // run the list once if any of Game.Instance.Player.ControllableCharacters has Inventory == collection. No state of
    // their own.
    // Host (always while hosting with someone joined; nothing is skipped): the prefix makes the same test and, when the
    // list will run, decides the firing on the host decision channel (domain "trigger").
    // Joined copy, switch on and the host deciding: the prefix returns false (this copy's own firing, from a script's
    // ItemGive or the host's inventory correction, is not run); HealthtrigDrain hands the host's firing to ItemtrigRun,
    // which finds the same component among this copy's IItemsCollectionHandler subscribers and runs its list once in
    // the component's own context, as the game's event bus would.
    public partial class GameBridge
    {
        int _itemtrigSent, _itemtrigSkipped, _itemtrigRan, _itemtrigNotFound, _itemtrigNotRun, _itemtrigFailed;
        string _itemtrigLast = "none";

        static bool ItemtrigOn { get { return FeatureSwitches.On(FeatureSwitches.ItemTrig); } }

#if !COOP_STUBS
        /// <summary>Hook, prefix on ItemTrigger.HandleItemsAdded/Removed: false skips this copy's own firing.</summary>
        public static bool ItemtrigAllow(ItemTrigger trigger, ItemsCollection collection, ItemEntity item, bool added)
        {
            GameBridge bridge = Main.Bridge;
            Session session = bridge != null ? bridge.Session : null;
            if (trigger == null || session == null) return true;
            if (Itemtrig.SkipHere(Main.HostDecidesOutcomes, ItemtrigOn))
            {
                bridge._itemtrigSkipped++;
                if (ItemtrigFires(trigger, collection, item))
                {
                    Fact fact = trigger.Fact;
                    bridge.Once("itemtrig-skip|" + (fact != null && fact.Blueprint != null ? fact.Blueprint.AssetGuid : "") + "|" + added,
                        Itemtrig.SkippedLine(item != null && item.Blueprint != null ? item.Blueprint.name : null, added, fact != null && fact.Blueprint != null ? fact.Blueprint.name : null));
                }
                return false;
            }
            if (Itemtrig.SendFromHere(session.Mode == SessionMode.Host, session.PlayerCount, ItemtrigFires(trigger, collection, item)))
                bridge.ItemtrigSend(trigger, item, added);
            return true;
        }

        /// <summary>The game's own test (see the notes at the top).</summary>
        static bool ItemtrigFires(ItemTrigger trigger, ItemsCollection collection, ItemEntity item)
        {
            if (item == null || collection == null || trigger.Item == null || item.Blueprint != trigger.Item) return false;
            bool party = false;
            Game game = Game.Instance;
            if (game != null && game.Player != null)
                foreach (UnitEntityData u in game.Player.ControllableCharacters)
                    if (u != null && u.Inventory == collection) { party = true; break; }
            return Itemtrig.Fires(true, party);
        }

        void ItemtrigSend(ItemTrigger trigger, ItemEntity item, bool added)
        {
            try
            {
                Fact fact = trigger.Fact;
                if (fact == null || fact.Blueprint == null) return;
                var f = new Healthtrig.Fired
                {
                    Kind = Itemtrig.Kind(added), FactGuid = fact.Blueprint.AssetGuid, FactName = fact.Blueprint.name,
                    Index = fact.Components.IndexOf(trigger), ComponentName = trigger.name,
                };
                if (f.Index < 0 || string.IsNullOrEmpty(f.FactGuid)) { Once("itemtrig-noidx", "Co-op: item trigger: one ran on the host but could not be named for the others"); return; }
                Session.DecideHost.Decide(Decisions.Trigger, Healthtrig.Subject(f), Healthtrig.Value(f), UnityEngine.Time.realtimeSinceStartup);
                _itemtrigSent++;
                _itemtrigLast = "sent " + Healthtrig.Describe(f);
                Once("itemtrig-sent|" + Healthtrig.Key(f), "Co-op: item trigger: " + Healthtrig.Describe(f) + " ran on the host (" + (item.Blueprint != null ? item.Blueprint.name : "?") + "); sent to the others");
            }
            catch (Exception ex) { Once("itemtrig-send", "Co-op: item trigger: a firing was not sent: " + ex.Message); }
        }

        /// <summary>Joined copy: a firing of the host's (from HealthtrigRun).</summary>
        void ItemtrigRun(Healthtrig.Fired f)
        {
            string key = Healthtrig.Key(f);
            if (!Main.HostDecidesOutcomes) { _itemtrigLast = "not run (this copy runs its own): " + Healthtrig.Describe(f); return; }
            if (!ItemtrigOn)
            {
                _itemtrigNotRun++;
                _itemtrigLast = "not run (switch off): " + Healthtrig.Describe(f);
                Once("itemtrig-off|" + key, "Co-op: item trigger: " + Healthtrig.Describe(f) + " ran on the host; this copy runs its own item triggers ('itemtrig' is off)");
                return;
            }
            if (!InGame) { _itemtrigNotFound++; _itemtrigLast = "not found (not in a game): " + Healthtrig.Describe(f); return; }
            try
            {
                var finder = new ItemtrigFinder { Want = f };
                EventBus.RaiseEvent<IItemsCollectionHandler>(new Action<IItemsCollectionHandler>(finder.Look));
                if (finder.Trigger == null)
                {
                    _itemtrigNotFound++;
                    _itemtrigLast = "not found: " + Healthtrig.Describe(f);
                    Once("itemtrig-missing|" + key, "Co-op: item trigger: " + Healthtrig.Describe(f) + " ran on the host, but this copy has no such trigger listening (another area, or the fact is not active here); not run");
                    return;
                }
                ActionList list = f.Kind == Healthtrig.ItemAdd ? finder.Trigger.OnAddActions : finder.Trigger.OnRemoveActions;
                if (list != null) { using (finder.Trigger.CreateContextData()) list.Run(); }
                _itemtrigRan++;
                _itemtrigLast = "ran: " + Healthtrig.Describe(f);
                Once("itemtrig-ran|" + key, "Co-op: item trigger: " + Healthtrig.Describe(f) + " ran on the host; its actions were run here too");
            }
            catch (Exception ex)
            {
                _itemtrigFailed++;
                _itemtrigLast = "failed: " + Healthtrig.Describe(f);
                Once("itemtrig-fail|" + key, "Co-op: item trigger: running " + Healthtrig.Describe(f) + " here failed: " + ex.Message);
            }
        }

        /// <summary>Looks through this copy's IItemsCollectionHandler subscribers for the host's ItemTrigger (a class of its
        /// own, so the delegate's game type stays out of GameBridge's fields).</summary>
        sealed class ItemtrigFinder
        {
            public Healthtrig.Fired Want;
            public ItemTrigger Trigger;

            public void Look(IItemsCollectionHandler h)
            {
                if (Trigger != null) return;
                try
                {
                    ItemTrigger t = h as ItemTrigger;
                    if (t == null || t.Fact == null || t.Fact.Blueprint == null) return;
                    if (!Healthtrig.Matches(Want, Want.Kind, t.Fact.Blueprint.AssetGuid, t.Fact.Components.IndexOf(t), t.name, null)) return;
                    Trigger = t;
                }
                catch (Exception) { }   // one odd subscriber does not stop the search
            }
        }

        readonly int[] _itemtrigMark = new int[4];   // test bot: sent, skipped, ran, notfound at the last "mark"

        /// <summary>Test bot: "itemtrig-state [mark]" (the switch, the counters since the last mark and the last firing seen on this copy).</summary>
        string ItemtrigBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "itemtrig-state") return null;
            if (w.Length > 1 && w[1] == "mark") { _itemtrigMark[0] = _itemtrigSent; _itemtrigMark[1] = _itemtrigSkipped; _itemtrigMark[2] = _itemtrigRan; _itemtrigMark[3] = _itemtrigNotFound; }
            return "ok: switch " + (ItemtrigOn ? "on" : "off") + ", sent " + (_itemtrigSent - _itemtrigMark[0]) + ", own firings skipped " + (_itemtrigSkipped - _itemtrigMark[1]) + ", ran " + (_itemtrigRan - _itemtrigMark[2])
                + ", not found " + (_itemtrigNotFound - _itemtrigMark[3]) + ", not run (off) " + _itemtrigNotRun + ", failed " + _itemtrigFailed + "; last: " + _itemtrigLast;
        }
#else
        void ItemtrigRun(Healthtrig.Fired f) { }
        string ItemtrigBotAction(string[] w, Session session) { return null; }
#endif
    }
}
