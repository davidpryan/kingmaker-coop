using System;
using System.Collections.Generic;
using System.Reflection;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Blueprints.Items;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.ElementsSystem;
using Kingmaker.Items;
using Kingmaker.View.MapObjects;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "loottrig" part (scene scan High risk, switch "loottrig", every copy). The rule is game-free
    // in src/Loottrig.cs. Checked in the 2.1.7b IL (read in the cloud from the test copy's Assembly-CSharp.dll; nothing
    // here has run in the game):
    // - LootComponent (InteractionComponent<LootPersistentData>) has private fields TriggerData m_ItemTakenTrigger and
    //   m_OnClosedTrigger. TriggerData is a private nested class: public ActionsHolder Action; bool TriggerOnce,
    //   OnlyTriggerWhenEmpty, TriggerOnSpecificItem; BlueprintItem SpecificItem { get; }.
    // - public void HandleItemsRemoved(ItemsCollection collection, ItemEntity item, int count) (IItemsCollectionHandler):
    //   returns unless collection == Loot; empty = no item of Loot with IsLootable; if (bool)m_ItemTakenTrigger.Action and
    //   Action.Actions.HasActions: OnlyTriggerWhenEmpty needs empty, TriggerOnSpecificItem needs item.Blueprint ==
    //   SpecificItem, TriggerOnce needs !Data.TriggeredTake; then Data.TriggeredTake = true and Action.Actions.Run().
    //   Then the vendor table, the marker name and destroy-when-empty, which still run here on every copy.
    // - private void OnLootClosed(): the same for m_OnClosedTrigger, except the specific item must still be in Loot
    //   (Loot.Contains) and the flag is Data.TriggeredClose. It is the close callback OnInteract hands the loot window
    //   (ILootInterractionHandler.HandleLootInterraction(user, loots, type, OnLootClosed)), so it runs only on the copy
    //   whose window it was.
    // Joined copy, switch on, host deciding: the take prefix holds the take list's Action off (null) for the call and the
    // postfix puts it back (LocalTick puts back any the postfix missed); the close prefix returns false when the close
    // list has actions and sends "loot.closed" with the container's tag. Host: the prefixes test whether the list will
    // run, the postfixes name its action types on the host-lists channel (GameBridge.Hostlist.cs); a joined player's
    // close runs the container's own OnLootClosed after Loottrig.CloseDelaySeconds.
    public partial class GameBridge
    {
        readonly Loottrig.Closes _loottrigCloses = new Loottrig.Closes();
        int _loottrigSkippedTake, _loottrigSkippedClose, _loottrigHostTake, _loottrigHostClose, _loottrigRemoteClose, _loottrigNotFound, _loottrigFailed;
        string _loottrigLast = "none";

        static bool LoottrigOn { get { return FeatureSwitches.On(FeatureSwitches.LootTrig); } }

        /// <summary>Host: a joined player closed a container's loot window; its close actions are the host's to run.</summary>
        bool LoottrigMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "loot.closed") return false;   // Loottrig.Topic
            if (Session == null || Session.Mode != SessionMode.Host) return true;
            string tag, area;
            if (!Loottrig.Decode(v, out tag, out area)) { Once("loottrig-bad", "Co-op: loot containers: a close from a joined player could not be read; ignored"); return true; }
            if (!LoottrigOn) { Once("loottrig-off|" + tag, "Co-op: loot containers: a joined player closed " + tag + ", but 'loottrig' is off here; its close actions are not run for them"); return true; }
            if (!_loottrigCloses.Add(tag, area, fromPlayer, UnityEngine.Time.realtimeSinceStartup)) Once("loottrig-full", "Co-op: loot containers: too many closes waiting; one was dropped");
            return true;
        }

#if !COOP_STUBS
        static readonly FieldInfo LoottrigTakenField = typeof(LootComponent).GetField("m_ItemTakenTrigger", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo LoottrigClosedField = typeof(LootComponent).GetField("m_OnClosedTrigger", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly MethodInfo LoottrigOnClosed = typeof(LootComponent).GetMethod("OnLootClosed", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
        static FieldInfo _ltAction, _ltOnce, _ltEmpty, _ltSpecific;
        static PropertyInfo _ltItem;
        static bool _ltLooked;

        /// <summary>Take lists held off on this copy (TriggerData, its Action), put back by the postfix or LocalTick.</summary>
        static readonly List<KeyValuePair<object, object>> LoottrigHeld = new List<KeyValuePair<object, object>>();
        /// <summary>Host: what the prefix found would run, for the postfix (one call at a time on the main thread).</summary>
        static bool _loottrigTakeWill, _loottrigCloseWill;

        static bool LoottrigFields()
        {
            if (_ltLooked) return _ltAction != null;
            _ltLooked = true;
            Type t = LoottrigTakenField != null ? LoottrigTakenField.FieldType : null;
            if (t == null) return false;
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            _ltAction = t.GetField("Action", all);
            _ltOnce = t.GetField("TriggerOnce", all);
            _ltEmpty = t.GetField("OnlyTriggerWhenEmpty", all);
            _ltSpecific = t.GetField("TriggerOnSpecificItem", all);
            _ltItem = t.GetProperty("SpecificItem", all);
            if (_ltAction == null || _ltOnce == null || _ltEmpty == null || _ltSpecific == null || _ltItem == null)
            {
                if (Main.Bridge != null) Main.Bridge.Log("Co-op: loot containers: the game's TriggerData is not as read in 2.1.7b; 'loottrig' does nothing");
                _ltAction = null;
                return false;
            }
            return true;
        }

        static ActionsHolder LoottrigHolder(object data)
        {
            return data == null ? null : _ltAction.GetValue(data) as ActionsHolder;
        }

        static bool LoottrigHasActions(object data)
        {
            ActionsHolder holder = LoottrigHolder(data);
            return holder != null && holder.Actions != null && holder.Actions.HasActions;
        }

        /// <summary>The game's own test for one of the two lists (see the notes at the top); item is the taken item, or null for the close list.</summary>
        static bool LoottrigWillRun(LootComponent c, object data, bool take, ItemEntity item)
        {
            var state = c.Data as LootComponent.LootPersistentData;
            if (data == null || c.Loot == null || state == null) return false;
            bool empty = true;
            foreach (ItemEntity i in c.Loot.Items) if (i != null && i.IsLootable) { empty = false; break; }
            var specific = _ltItem.GetValue(data, null) as BlueprintItem;
            bool specificOk = take ? (item != null && item.Blueprint == specific) : c.Loot.Contains(specific);
            return Loottrig.WillRun(LoottrigHasActions(data), (bool)_ltEmpty.GetValue(data), empty, (bool)_ltSpecific.GetValue(data), specificOk,
                (bool)_ltOnce.GetValue(data), take ? state.TriggeredTake : state.TriggeredClose);
        }

        static string LoottrigName(LootComponent c)
        {
            MapObjectView view = c.MapObject;
            return view != null ? view.name : c.name;
        }

        /// <summary>Hook, prefix on LootComponent.HandleItemsRemoved.</summary>
        public static void LoottrigTakeBefore(LootComponent c, ItemsCollection collection, ItemEntity item)
        {
            _loottrigTakeWill = false;
            GameBridge bridge = Main.Bridge;
            if (c == null || bridge == null || bridge.Session == null || collection == null || collection != c.Loot || !LoottrigOn || !LoottrigFields()) return;
            object data = LoottrigTakenField.GetValue(c);
            if (!LoottrigHasActions(data)) return;
            if (Loottrig.SkipHere(Main.HostDecidesOutcomes, true))
            {
                LoottrigHeld.Add(new KeyValuePair<object, object>(data, _ltAction.GetValue(data)));
                _ltAction.SetValue(data, null);   // (bool)Action is false: the game skips the list and does the rest
                bridge._loottrigSkippedTake++;
                bridge._loottrigLast = "take skipped: " + LoottrigName(c);
                bridge.Once("loottrig-skip-take|" + InteractionTag(c), Loottrig.SkippedLine(true, LoottrigName(c)));
                return;
            }
            if (bridge.Session.Mode == SessionMode.Host && bridge.Session.PlayerCount > 1) _loottrigTakeWill = LoottrigWillRun(c, data, true, item);
        }

        /// <summary>Hook, postfix on LootComponent.HandleItemsRemoved.</summary>
        public static void LoottrigTakeAfter(LootComponent c)
        {
            LoottrigRestore();
            if (!_loottrigTakeWill || c == null) return;
            _loottrigTakeWill = false;
            GameBridge bridge = Main.Bridge;
            if (bridge == null) return;
            bridge._loottrigHostTake++;
            bridge.LoottrigTell(c, LoottrigTakenField.GetValue(c), true, -1);
        }

        /// <summary>Hook, prefix on LootComponent.OnLootClosed: false on a joined copy (the host runs it).</summary>
        public static bool LoottrigCloseBefore(LootComponent c)
        {
            _loottrigCloseWill = false;
            GameBridge bridge = Main.Bridge;
            if (c == null || bridge == null || bridge.Session == null || !LoottrigOn || !LoottrigFields()) return true;
            object data = LoottrigClosedField.GetValue(c);
            if (!LoottrigHasActions(data)) return true;
            if (Loottrig.SkipHere(Main.HostDecidesOutcomes, true))
            {
                string tag = InteractionTag(c);
                if (string.IsNullOrEmpty(tag)) { bridge.Once("loottrig-notag", "Co-op: loot containers: a container closed here could not be named for the host; its close actions are not run"); return false; }
                bridge.Session.SendGame("loot.closed", Loottrig.Encode(tag, bridge.AreaId));
                bridge._loottrigSkippedClose++;
                bridge._loottrigLast = "close sent to the host: " + LoottrigName(c);
                bridge.Once("loottrig-skip-close|" + tag, Loottrig.SkippedLine(false, LoottrigName(c)));
                return false;
            }
            if (bridge.Session.Mode == SessionMode.Host && bridge.Session.PlayerCount > 1) _loottrigCloseWill = LoottrigWillRun(c, data, false, null);
            return true;
        }

        /// <summary>Hook, postfix on LootComponent.OnLootClosed.</summary>
        public static void LoottrigCloseAfter(LootComponent c)
        {
            if (!_loottrigCloseWill || c == null) return;
            _loottrigCloseWill = false;
            GameBridge bridge = Main.Bridge;
            if (bridge == null) return;
            bridge._loottrigHostClose++;
            bridge.LoottrigTell(c, LoottrigClosedField.GetValue(c), false, bridge._loottrigFor);
        }

        int _loottrigFor = -1;

        /// <summary>Host: name the list's action types to the others (they ask for the host's save when units or a cutscene came of it).</summary>
        void LoottrigTell(LootComponent c, object data, bool take, int player)
        {
            _loottrigLast = (take ? "take ran: " : "close ran: ") + LoottrigName(c);
            Once("loottrig-ran|" + (take ? "t|" : "c|") + InteractionTag(c), Loottrig.RanLine(take, LoottrigName(c), player));
            ActionsHolder holder = LoottrigHolder(data);
            if (holder == null) return;
            var types = new HashSet<string>();
            HostlistTypes(holder.Actions, types, 0);
            HostlistSend(c.MapObject, take ? "loot item taken" : "loot window closed", types);
        }

        static void LoottrigRestore()
        {
            if (LoottrigHeld.Count == 0) return;
            foreach (KeyValuePair<object, object> kv in LoottrigHeld)
                try { if (kv.Key != null && _ltAction.GetValue(kv.Key) == null) _ltAction.SetValue(kv.Key, kv.Value); } catch (Exception) { }
            LoottrigHeld.Clear();
        }

        /// <summary>From LocalTick (every copy): puts back held take lists; on the host, runs joined players' closes that are due.</summary>
        void LoottrigTick()
        {
            LoottrigRestore();
            if (Session == null || Session.Mode != SessionMode.Host || !InGame) { _loottrigCloses.Clear(); return; }
            if (_loottrigCloses.Count == 0) return;
            foreach (Loottrig.Closes.Close close in _loottrigCloses.Due(UnityEngine.Time.realtimeSinceStartup, AreaId))
            {
                var c = FindTaggedInteraction(close.Tag) as LootComponent;
                if (c == null || LoottrigOnClosed == null)
                {
                    _loottrigNotFound++;
                    _loottrigLast = "close not found: " + close.Tag;
                    Once("loottrig-missing|" + close.Tag, "Co-op: loot containers: player " + close.Player + " closed " + close.Tag + ", which the host does not have; its close actions are not run");
                    continue;
                }
                try
                {
                    _loottrigRemoteClose++;
                    _loottrigFor = close.Player;
                    LoottrigOnClosed.Invoke(c, null);   // the container's own close: the host's contents and "once" flag decide
                }
                catch (Exception ex)
                {
                    _loottrigFailed++;
                    _loottrigLast = "close failed: " + close.Tag;
                    Once("loottrig-fail|" + close.Tag, "Co-op: loot containers: running the close of " + close.Tag + " on the host failed: " + (ex.InnerException ?? ex).Message);
                }
                finally { _loottrigFor = -1; }
            }
        }

        /// <summary>The nearest container of this area whose take or close list has actions (within max metres of the point).</summary>
        static LootComponent LoottrigNearest(UnityEngine.Vector3 from, float max, string which)
        {
            LootComponent best = null;
            float bestDistance = max;
            foreach (LootComponent c in UnityEngine.Object.FindObjectsOfType<LootComponent>())
            {
                if (c == null || !c.isActiveAndEnabled || c.Loot == null) continue;
                bool take = LoottrigHasActions(LoottrigTakenField.GetValue(c)), close = LoottrigHasActions(LoottrigClosedField.GetValue(c));
                if (which == "take" ? !take : which == "close" ? !close : !(take || close)) continue;
                float d = UnityEngine.Vector3.Distance(c.transform.position, from);
                if (d <= bestDistance) { best = c; bestDistance = d; }
            }
            return best;
        }

        static string LoottrigDescribe(LootComponent c)
        {
            var parts = new List<string>();
            foreach (bool take in new[] { true, false })
            {
                object data = (take ? LoottrigTakenField : LoottrigClosedField).GetValue(c);
                if (!LoottrigHasActions(data)) continue;
                var types = new HashSet<string>();
                HostlistTypes(LoottrigHolder(data).Actions, types, 0);
                var specific = _ltItem.GetValue(data, null) as BlueprintItem;
                parts.Add((take ? "take" : "close") + ((bool)_ltOnce.GetValue(data) ? " once" : "") + ((bool)_ltEmpty.GetValue(data) ? " when-empty" : "")
                    + ((bool)_ltSpecific.GetValue(data) ? " item=" + (specific != null ? specific.name : "?") : "") + " [" + string.Join(",", Hostlist.Clean(types).ToArray()) + "]");
            }
            var state = c.Data as LootComponent.LootPersistentData;
            return "'" + LoottrigName(c) + "' " + InteractionTag(c) + " (" + c.Loot.Items.Count + " stack(s)" + (state != null ? ", fired take " + state.TriggeredTake + " close " + state.TriggeredClose : "") + "): " + string.Join("; ", parts.ToArray());
        }

        object _loottrigBotChestBox;   // a LootComponent (typed object: a feature-only game type stays out of GameBridge's fields)
        object _loottrigBotOpener;     // the UnitEntityData "loottrig-open" sent (for loottrig-close's note)

        /// <summary>Test bot (see docs in tests/scenarios/loot-trigger-p2.txt):
        ///   loottrig-state                        the switch and the counters on this copy
        ///   loottrig-list                         this copy: the area's containers with a take or close list
        ///   loottrig-go [take|close|any] [gap]    host: the party a few metres from the nearest such container ("skip:" when none)
        ///   loottrig-open [member] [take|close|any]  this copy: the member opens the nearest such container (40 m); take-all then takes from it
        ///   loottrig-close                        this copy: the open loot window closes the game's way (its close button)
        ///   loottrig-fired                        this copy: the opened (else the nearest) container's "once" flags (for expect-same take / close)</summary>
        string LoottrigBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || !w[0].StartsWith("loottrig-")) return null;
            if (w[0] != "loottrig-state" && !LoottrigFields()) return "fail: the game's TriggerData is not as read in 2.1.7b";
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            Game game = Game.Instance;
            if (w[0] == "loottrig-list")
            {
                if (!InGame) return "fail: not in a game";
                var lines = new List<string>();
                foreach (LootComponent c in UnityEngine.Object.FindObjectsOfType<LootComponent>())
                    if (c != null && c.Loot != null && (LoottrigHasActions(LoottrigTakenField.GetValue(c)) || LoottrigHasActions(LoottrigClosedField.GetValue(c)))) lines.Add(LoottrigDescribe(c));
                return lines.Count == 0 ? "skip: no container with its own actions in this area" : "ok: " + lines.Count + ": " + string.Join(" | ", lines.ToArray());
            }
            if (w[0] == "loottrig-go")
            {
                if (session.Mode == SessionMode.Client) return "fail: only the host moves the party this way";
                if (!InGame) return "fail: not in a game";
                string which = w.Length > 1 ? w[1] : "any";
                float gap = 3f;
                if (w.Length > 2) float.TryParse(w[2], System.Globalization.NumberStyles.Float, invariant, out gap);
                UnitEntityData me = game.Player.MainCharacter.Value;
                LootComponent chest = LoottrigNearest(me.Position, float.MaxValue, which);
                if (chest == null) return "skip: no container with a " + which + " list in this area";
                UnityEngine.Vector3 at = chest.transform.position;
                UnityEngine.Vector3 away = me.Position - at; away.y = 0;
                away = away.sqrMagnitude < 0.01f ? new UnityEngine.Vector3(1, 0, 0) : away.normalized;
                int n = 0;
                foreach (UnitEntityData member in RealControllable(game.Player))
                {
                    UnityEngine.Vector3 side = new UnityEngine.Vector3(-away.z, 0, away.x) * (n - 1) * 1.5f;
                    member.CombatState.PreventAttacksOfOpporunityNextFrame = true;
                    member.Position = Kingmaker.View.ObstacleAnalyzer.GetDeepNavmeshPoint(at + away * gap + side, 1.5f);
                    n++;
                }
                return "ok: party moved " + gap.ToString("0", invariant) + " m from " + LoottrigDescribe(chest);
            }
            if (w[0] == "loottrig-open")
            {
                if (!InGame) return "fail: not in a game";
                UnitEntityData unit = BotUnit(w.Length > 1 ? w[1] : "0");
                if (unit == null) return "fail: no party member '" + (w.Length > 1 ? w[1] : "0") + "' here";
                LootComponent chest = LoottrigNearest(unit.Position, 40f, w.Length > 2 ? w[2] : "any");
                if (chest == null) return "skip: no container with its own actions within 40 m of " + unit.CharacterName;
                _loottrigBotChestBox = chest;
                _loottrigBotOpener = unit;
                _botLoot = chest.Loot;
                unit.Commands.Run(new Kingmaker.UnitLogic.Commands.UnitInteractWithObject(chest));
                return "ok: " + unit.CharacterName + " ordered to open " + LoottrigDescribe(chest);
            }
            if (w[0] == "loottrig-close")
            {
                var ui = game.UI;
                Kingmaker.UI.Loot.LootWindowController lw = ui != null ? ui.LootWindowController : null;
                if (lw == null || !lw.IsShow)
                {
                    // PC job 2026-12-16-r16-rerun loot-trigger-p2: say why (src/Loottrig.cs NoWindowNote)
                    var who = _loottrigBotOpener as UnitEntityData;
                    var box = _loottrigBotChestBox as LootComponent;
                    string cmd = who == null ? null : who.Commands.Standard != null ? who.Commands.Standard.GetType().Name : who.Commands.Move != null ? "UnitMoveTo" : null;   // UnitCommands.Move/.Standard as GameBridge.Zonesync.cs
                    double m = who != null && box != null ? (double)UnityEngine.Vector3.Distance(who.Position, box.transform.position) : -1;
                    return "fail: no loot window is open here" + Loottrig.NoWindowNote(_lootOpen != null, game.IsPaused, game.Player.IsInCombat, who != null ? who.CharacterName : null, cmd, m);
                }
                lw.OnButtonClose();
                return "ok: the loot window was closed here" + (lw.IsShow ? " (but it still shows)" : "");
            }
            if (w[0] == "loottrig-fired")
            {
                var c = _loottrigBotChestBox as LootComponent;
                if (c == null && InGame && game.Player.MainCharacter.Value != null) c = LoottrigNearest(game.Player.MainCharacter.Value.Position, 40f, "any");   // the host did not open it itself
                var state = c != null ? c.Data as LootComponent.LootPersistentData : null;
                if (state == null) return "fail: no container with its own actions was opened here or is within 40 m";
                return "ok: take " + (state.TriggeredTake ? "fired" : "not-fired") + " close " + (state.TriggeredClose ? "fired" : "not-fired");
            }
            if (w[0] != "loottrig-state") return null;
            return "ok: switch " + (LoottrigOn ? "on" : "off") + ", takes-skipped " + _loottrigSkippedTake + ", closes-sent " + _loottrigSkippedClose
                + ", host-takes " + _loottrigHostTake + ", host-closes " + _loottrigHostClose + ", for-joined " + _loottrigRemoteClose
                + ", not-found " + _loottrigNotFound + ", failed " + _loottrigFailed + ", waiting " + _loottrigCloses.Count + ", dropped " + _loottrigCloses.Dropped + "; last: " + _loottrigLast;
        }
#else
        void LoottrigTick() { }
        string LoottrigBotAction(string[] w, Session session) { return null; }
#endif
    }
}
