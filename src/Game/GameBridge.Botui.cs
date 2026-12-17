using System;
#if !COOP_STUBS
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Items;
using Kingmaker.PubSubSystem;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Class.LevelUp;
using KingmakerCoop.Net;
using UnityEngine;
using UiSlot = Kingmaker.UI.ServiceWindow.ItemSlot;
using GameSlot = Kingmaker.Items.Slots.ItemSlot;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botui" part (issue #1114, coverage gap of 2026-12-16, context #528). Test bot only; nothing
    // here runs for players, sends a message of its own or installs a hook.
    //
    // The bot's older words change the game's mechanics directly (Spellbook.Memorize, ItemSlot.RemoveItem, LevelUpController
    // .Commit, VendorLogic.AddForSell). A player uses the game's windows, whose handlers call those and also hold state of
    // their own (a dragged slot, an open level-up window, a redrawn stash) while the mod's once-a-second corrections run.
    // These words open the real window and call what its buttons and drag handlers call, so that code path runs in a
    // co-op test. Members read from the IL of Assembly-CSharp.dll 2.1.7b [IL] (docs/game/README.md, "UI windows"); the
    // part compiles against the real libraries; NONE of it has run in the game.
    //
    //   ui-inv open <member>        asks for the inventory window (ServiceWindowController.HandleOpenInventory, the portrait
    //                               bar's button) and selects the member as a click on its portrait does
    //                               (GroupController.SelectUnit); "ok: ... (window open)" when it is open at once
    //   ui-inv state                the open window: which character it shows, how many stash slot widgets hold an item
    //   ui-inv close                ServiceWindowTabs.Show(false) when the inventory is open
    //   ui-inv print <member>       "ok: uiinv <hash> | ..." the member's worn items and the party's loose items by blueprint
    //                               name (for "expect-same uiinv"); needs no window
    //   ui-drag begin <member> equip|unequip <name part>
    //                               a mouse press-and-move on a slot: equip = a loose item of the stash widget list, to the
    //                               first worn slot that takes it ("last" as the name part: the item of the last drop); unequip = a worn item, to the stash. Calls ItemSlot
    //                               .StartDrag() (the slot's own drag start, raises ISlotsController.HandleSlotDragStart)
    //                               and holds; nothing moves yet, as with a real held mouse button
    //   ui-drag state               while held: the slot still shows the picked item and the item is still the party's
    //   ui-drag drop                the mouse release over the target: ISlotsController.HandleSlotDragEnd(from, to), what
    //                               ItemSlot.EndDrag raises; then the verdict of src/Uiwin.cs
    //   ui-drag cancel              the release over nothing (DragNDropManager.DropTarget null, ItemSlot.EndDrag)
    //   ui-level open <member>      the portrait's level-up button: ILevelUpInitiateUIHandler.HandleLevelUpStart(descriptor,
    //                               null, null, LevelUp), what CharSLevel.LevelUp raises; the window is the game's own
    //   ui-level choose             the window's own choices (CharacterBuildController.SetClass, SpendAttributePoint,
    //                               SpendSkillPoint, SetFeature) for the class the member has most of
    //   ui-level state              window open for whom, level now, choices still open
    //   ui-level done               the confirm button: CharacterBuildController.Commit(); then the verdict
    //   ui-level abandon            hides the window without a commit (Show(false)); ok when none is open
    //   ui-spell open <member>      GroupController.SelectUnit + ServiceWindowController.HandleOpenSpellbook
    //   ui-spell memorize <member> <name part>
    //                               the window's drop of a spell on a slot: SpellBookController.PosibleMemorize then
    //                               MemorizeWithSound(spell, slot), then OnChangeMemorizePanel (the panel's redraw)
    //   ui-spell forget <member> <name part>
    //                               the slot's own forget (SpellSlotItem.TryForgetSpell, the slot widget's right click)
    //   ui-vendor open              the conversation action StartTrade's call: IVendorUIHandler.HandleTradeStarted(vendor)
    //                               for the nearest vendor with goods (the conversation itself is not played)
    //   ui-vendor state             window shown, trading, vendor, goods in its list
    //   ui-vendor deal              the Deal button: VendorUI.Deal() when the game says a deal is possible; a sellable item
    //                               is put on the sell table first (VendorLogic.AddForSell, as the window's double click)
    //   ui-vendor close             VendorUI.HandleTradeExit() (the close button; the old word "close-trade" does the same)
    //
    // Scenarios: ui-inv-drag, ui-inv-drag-gear, ui-levelup-save, ui-spellbook, ui-vendor-open.
    public partial class GameBridge
    {
#if !COOP_STUBS
        BotuiWin _botuiWin;

        string BotuiAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            switch (w[0]) { case "ui-inv": case "ui-drag": case "ui-level": case "ui-spell": case "ui-vendor": break; default: return null; }
            try
            {
                if (_botuiWin == null) _botuiWin = new BotuiWin(this);
                return _botuiWin.Run(w, session);
            }
            catch (Exception ex) { return "fail: " + w[0] + ": " + ex.GetType().Name + ": " + ex.Message; }
        }

        /// <summary>The words' game code and the state a held drag keeps. A nested class, so the game types named here stay out of
        /// GameBridge's own fields and delegate caches (tools/coretypes).</summary>
        sealed class BotuiWin
        {
            readonly GameBridge _g;
            public BotuiWin(GameBridge g) { _g = g; }

            // the held drag
            UiSlot _from, _to;
            ItemEntity _item;
            string _kind, _name, _lastName;   // _lastName: the item of the last drop ("last" as the name part)

            public string Run(string[] w, Session session)
            {
                switch (w[0])
                {
                    case "ui-inv": return Inv(w);
                    case "ui-drag": return Drag(w);
                    case "ui-level": return Level(w, session);
                    case "ui-spell": return Spell(w);
                    default: return Vendor(w);
                }
            }

            // ------------------------------------------------------------ inventory window
            /// <summary>
            /// "ui-inv close" and "ui-spell close": the service window (inventory, spellbook, ... are its tabs) closed whichever
            /// tab is open; ok when none is (a cleanup line). PC run 2026-12-17: ui-spellbook's "ui-inv close" left the spellbook
            /// open, and the next two scenarios could not start (mode FullScreenUi).
            /// </summary>
            static string CloseServiceWindow(Kingmaker.UI.ServiceWindow.ServiceWindowController sw)
            {
                Game game = Game.Instance;
                var book = game.UI == null ? null : game.UI.SpellBookController;
                bool inv = InvWindow() != null, spells = book != null && book.IsShow;
                if (!inv && !spells) return "ok: no service window was open (mode " + game.CurrentMode + ")";
                if (sw == null) return "fail: no service window controller";
                sw.WindowTabs.Show(false);
                // The window hides over the next frames (rerun 2026-12-17, paused: still drawn right after Show(false)); a window
                // really left open stops the next scenario at its start check (mode FullScreenUi), which names it.
                bool still = InvWindow() != null || (book != null && book.IsShow);
                return "ok: the service window was asked to close (was: " + (inv ? "inventory" : "spellbook") + "; still drawn this frame: " + still + ", mode " + game.CurrentMode + ")";
            }

            static Kingmaker.UI.ServiceWindow.Inventory InvWindow()
            {
                foreach (var win in Resources.FindObjectsOfTypeAll<Kingmaker.UI.ServiceWindow.Inventory>())
                    if (win != null && win.IsShow && win.gameObject.activeInHierarchy) return win;
                return null;
            }

            static void SelectLikeAClick(UnitEntityData unit)
            {
                var group = Kingmaker.UI.Group.GroupController.Instance;
                if (group != null) group.SelectUnit(unit);
            }

            static string Names(IEnumerable<string> names) { return string.Join(", ", names.Take(6).ToArray()); }

            string Inv(string[] w)
            {
                const string usage = "fail: ui-inv open|state|close|print <member>";
                if (w.Length < 2) return usage;
                Game game = Game.Instance;
                var sw = game.UI == null ? null : game.UI.ServiceWindow;
                if (w[1] == "state")
                {
                    var win = InvWindow();
                    if (win == null) return "fail: the inventory window is not open";
                    UnitEntityData shown = win.Doll == null ? null : win.Doll.CurrentUnit;
                    int widgets = 0, withItem = 0;
                    foreach (UiSlot s in win.Stash.GetComponentsInChildren<UiSlot>(false)) { widgets++; if (s.HasItem) withItem++; }
                    int dollSlots = win.Doll == null ? 0 : win.Doll.GetSlotList().Count;
                    return "ok: inventory window open, showing " + (shown == null ? "nobody" : shown.CharacterName) + "; stash widgets " + widgets + " (" + withItem + " with an item), doll slots " + dollSlots;
                }
                if (w[1] == "close") return CloseServiceWindow(sw);
                if (w.Length < 3) return usage;
                UnitEntityData unit = _g.BotUnit(w[2]);
                if (unit == null) return "fail: no party member '" + w[2] + "'";
                if (w[1] == "open")
                {
                    if (sw == null) return "fail: no service window controller";
                    if (InvWindow() == null) sw.HandleOpenInventory();
                    SelectLikeAClick(unit);
                    var win = InvWindow();
                    return win == null ? "fail: the inventory window did not open (mode " + game.CurrentMode + ")" : "ok: inventory window open for " + unit.CharacterName + " (shows " + (win.Doll == null || win.Doll.CurrentUnit == null ? "nobody yet" : win.Doll.CurrentUnit.CharacterName) + ")";
                }
                if (w[1] == "print")
                {
                    var worn = new List<string>();
                    foreach (GameSlot slot in unit.Body.AllSlots)
                        worn.Add(slot.MaybeItem != null && slot.MaybeItem.Blueprint != null ? slot.MaybeItem.Blueprint.name : "-");
                    var loose = new SortedDictionary<string, int>(StringComparer.Ordinal);
                    foreach (ItemEntity item in game.Player.Inventory.Items)
                    {
                        if (item == null || item.Blueprint == null || item.HoldingSlot != null) continue;
                        int n; loose.TryGetValue(item.Blueprint.name, out n); loose[item.Blueprint.name] = n + item.Count;
                    }
                    var parts = new List<string>(worn);
                    foreach (var kv in loose) parts.Add(kv.Key + "x" + kv.Value);
                    return "ok: uiinv " + Castprint.Hash(parts) + " | " + unit.CharacterName + " wears " + worn.Count(x => x != "-") + " of " + worn.Count + " slots; loose kinds " + loose.Count;
                }
                return usage;
            }

            // ------------------------------------------------------------ the drag
            static string ItemName(UiSlot s) { return s == null || s.Item == null || s.Item.Blueprint == null ? "" : s.Item.Blueprint.name; }

            string Drag(string[] w)
            {
                const string usage = "fail: ui-drag begin <member> equip|unequip <name part> | state | drop | cancel";
                if (w.Length < 2) return usage;
                Game game = Game.Instance;
                if (w[1] == "begin")
                {
                    if (w.Length < 5 || (w[3] != "equip" && w[3] != "unequip")) return usage;
                    if (_from != null) return "fail: a drag of " + _name + " is already held; ui-drag drop or cancel first";
                    UnitEntityData unit = _g.BotUnit(w[2]);
                    if (unit == null) return "fail: no party member '" + w[2] + "'";
                    var win = InvWindow();
                    if (win == null) return "fail: the inventory window is not open (ui-inv open first)";
                    if (win.Doll == null || win.Doll.CurrentUnit != unit) return "fail: the window shows " + (win.Doll == null || win.Doll.CurrentUnit == null ? "nobody" : win.Doll.CurrentUnit.CharacterName) + ", not " + unit.CharacterName;
                    string part = w[4];
                    if (part == "last") { if (string.IsNullOrEmpty(_lastName)) return "skip: no earlier drop to name (ui-drag begin ... last)"; part = _lastName; }
                    UiSlot from = null, to = null;
                    var stash = win.Stash.GetComponentsInChildren<UiSlot>(false).ToList();
                    if (w[3] == "equip")
                    {
                        foreach (UiSlot s in stash)
                        {
                            if (!s.HasItem || s.Item.Blueprint == null || s.Item.HoldingSlot != null || s.Item.Blueprint.name.IndexOf(part, StringComparison.OrdinalIgnoreCase) < 0) continue;
                            foreach (var eq in win.Doll.GetSlotList())
                                if (eq != null && eq.Slot != null && !eq.Slot.HasItem && eq.Slot.CanInsertItem(s.Item)) { from = s; to = eq; break; }
                            if (to != null) break;
                        }
                        if (from == null) return "skip: no loose item with a name like '" + part + "' in the stash widgets (" + stash.Count + ") that a free worn slot of " + unit.CharacterName + " takes";
                    }
                    else
                    {
                        // An empty stash slot, as a player drops onto: the shown ones first, then the stash's other slot widgets
                        // (rerun 2026-12-17: all 99 shown were full, the drop went onto an item, and the game refused the swap).
                        UiSlot target = stash.FirstOrDefault(s => !s.HasItem) ?? win.Stash.GetComponentsInChildren<UiSlot>(true).FirstOrDefault(s => !s.HasItem);
                        if (target == null) return "skip: no empty stash slot widget to drop " + part + " on (" + stash.Count + " shown, all full); a drop onto an item is a swap the game refuses for worn gear";
                        foreach (var eq in win.Doll.GetSlotList())
                            if (eq != null && eq.Slot != null && eq.HasItem && eq.Item.Blueprint != null && eq.Slot.CanRemoveItem() && eq.Item.Blueprint.name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0) { from = eq; break; }
                        if (from == null) return "skip: " + unit.CharacterName + " wears nothing with a name like '" + part + "' that can be taken off";
                        to = target;
                    }
                    _from = from; _to = to; _item = from.Item; _kind = w[3]; _name = from.Item.Blueprint.name;
                    from.StartDrag();
                    return "ok: drag of " + _name + " begun (" + _kind + ", " + unit.CharacterName + "), held; nothing has moved";
                }
                if (_from == null && w[1] != "drop" && w[1] != "cancel" && w[1] != "state") return usage;
                if (_from == null) return w[1] == "cancel" ? "ok: no drag was held (nothing to cancel)" : "fail: no drag is held (ui-drag begin first)";
                if (_from == null || _to == null) return "fail: the slot widgets of the held drag are gone (the window closed while held)";
                bool inParty = game.Player.Inventory.Items.Contains(_item);
                bool worn = _item.HoldingSlot != null;
                if (w[1] == "state")
                    return Uiwin.HoldVerdict(_name, ItemName(_from), inParty, worn, worn ? "worn" : "in the party inventory");
                if (w[1] == "cancel")
                {
                    Kingmaker.UI.DragNDrop.DragNDropManager.DropTarget = null;
                    var from = _from; string name = _name;
                    Clear();
                    from.EndDrag(new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current));
                    return "ok: drag of " + name + " cancelled (released over nothing)";
                }
                if (w[1] == "drop")
                {
                    UiSlot from = _from, to = _to; ItemEntity item = _item; string kind = _kind, name = _name;
                    string slotAtDrop = ItemName(from);
                    // Rerun 2 (2026-12-17): the empty stash slot picked at "begin" was filled while the drag was held (the host's
                    // "give" lands in the first empty slot), and the drop became a swap the game refuses for worn gear. A player
                    // drops onto a slot that is empty when they let go, so the target is picked again here when it filled.
                    string retarget = "";
                    if (kind == "unequip" && to.HasItem)
                    {
                        var win = InvWindow();
                        UiSlot empty = win == null || win.Stash == null ? null
                            : win.Stash.GetComponentsInChildren<UiSlot>(false).FirstOrDefault(s => !s.HasItem) ?? win.Stash.GetComponentsInChildren<UiSlot>(true).FirstOrDefault(s => !s.HasItem);
                        retarget = empty != null ? "; the stash slot picked at begin filled while held (" + ItemName(to) + "), so the drop goes to another empty one"
                                                 : "; the stash slot picked at begin filled while held (" + ItemName(to) + ") and no empty one is left";
                        if (empty != null) to = empty;
                    }
                    bool refused = kind == "equip" ? !(to is Kingmaker.UI.GenericSlot.EquipSlotBase && ((Kingmaker.UI.GenericSlot.EquipSlotBase)to).Slot != null && ((Kingmaker.UI.GenericSlot.EquipSlotBase)to).Slot.CanInsertItem(item))
                                                    : item.HoldingSlot != null && !item.HoldingSlot.CanRemoveItem();
                    Clear();
                    _lastName = name;
                    int action = -1;
                    try { action = (int)Kingmaker.UI.Common.UIUtility.GetEndDragAction(from, to); } catch (Exception) { }
                    string why = Uiwin.DropContext(action, from.GetType().Name, to.GetType().Name, ReferenceEquals(from.Item, item), to.HasItem,
                        item.HoldingSlot != null && item.HoldingSlot.CanRemoveItem(), game.CurrentMode.ToString());
                    EventBus.RaiseEvent<Kingmaker.UI.ServiceWindow.ISlotsController>(h => h.HandleSlotDragEnd(from, to));
                    string verdict = Uiwin.DropVerdict(kind, name, slotAtDrop, game.Player.Inventory.Items.Contains(item), item.HoldingSlot != null, refused) + " [" + why + "]" + retarget;
                    _g.Log("Co-op: test bot: ui-drag drop " + verdict);
                    return verdict;
                }
                return usage;
            }

            void Clear() { _from = null; _to = null; _item = null; _kind = null; _name = null; }

            // ------------------------------------------------------------ level-up window
            static Kingmaker.UI.LevelUp.CharacterBuildController BuildWindow()
            {
                Game game = Game.Instance;
                return game.UI == null ? null : game.UI.CharacterBuildController;
            }

            string Level(string[] w, Session session)
            {
                const string usage = "fail: ui-level open <member> | choose | state | done | abandon";
                if (w.Length < 2) return usage;
                Game game = Game.Instance;
                var ui = BuildWindow();
                if (ui == null) return "fail: no level-up window controller";
                if (w[1] == "open")
                {
                    if (w.Length < 3) return usage;
                    UnitEntityData unit = _g.BotUnit(w[2]);
                    if (unit == null) return "fail: no party member '" + w[2] + "'";
                    if (ui.IsShow) return "fail: a level-up window is already open";
                    if (!LevelUpController.CanLevelUp(unit.Descriptor)) return "skip: " + unit.CharacterName + " cannot level up here (level " + unit.Descriptor.Progression.CharacterLevel + ", experience " + unit.Descriptor.Progression.Experience + ")";
                    int refusedBefore = _g._levelcheckRefused;
                    UnitDescriptor who = unit.Descriptor;
                    EventBus.RaiseEvent<ILevelUpInitiateUIHandler>(h => h.HandleLevelUpStart(who, null, null, LevelUpState.CharBuildMode.LevelUp));
                    return Uiwin.LevelOpenVerdict(ui.IsShow, ui.Unit == who, _g._levelcheckRefused - refusedBefore, unit.CharacterName);
                }
                if (w[1] == "abandon")
                {
                    if (!ui.IsShow) return "ok: no level-up window was open";
                    ui.Show(false);
                    return "ok: level-up window hidden without a commit (open now: " + ui.IsShow + ")";
                }
                if (!ui.IsShow || ui.Unit == null) return w[1] == "state" ? "ok: no level-up window is open" : "fail: no level-up window is open (ui-level open first)";
                UnitDescriptor d = ui.Unit;
                if (w[1] == "state")
                {
                    var c = ui.LevelUpController;
                    int open = c == null || c.State == null ? -1 : c.State.Selections.Count(s => !s.Selected);
                    return "ok: level-up window open for " + d.CharacterName + ", level " + d.Progression.CharacterLevel + ", choices left open " + open + ", mode " + game.CurrentMode;
                }
                if (w[1] == "choose")
                {
                    var c = ui.LevelUpController;
                    if (c == null) return "fail: the window has no level-up controller";
                    BlueprintCharacterClass cls = null; int most = 0;
                    foreach (var cd in d.Progression.Classes) if (cd.Level > most) { most = cd.Level; cls = cd.CharacterClass; }
                    if (cls == null) return "fail: " + d.CharacterName + " has no class yet";
                    if (c.State.SelectedClass == null) ui.SetClass(cls);
                    int guard = 0;
                    while (c.State.AttributePoints > 0 && guard++ < 20) { int was = c.State.AttributePoints; ui.SpendAttributePoint(StatType.Constitution, true); if (c.State.AttributePoints == was) break; }
                    guard = 0;
                    while (c.State.SkillPointsRemaining > 0 && guard++ < 40)
                    {
                        int left = c.State.SkillPointsRemaining;
                        foreach (StatType skill in StatTypeHelper.Skills) if (c.State.SkillPointsRemaining > 0) ui.SpendSkillPoint(skill, true);
                        if (c.State.SkillPointsRemaining == left) break;
                    }
                    for (int round = 0; round < 8; round++)
                    {
                        bool picked = false;
                        foreach (FeatureSelectionState choice in c.State.Selections.ToList())
                        {
                            if (choice.Selected) continue;
                            foreach (IFeatureSelectionItem item in choice.Selection.Items)
                            {
                                if (!choice.Selection.CanSelect(d, c.State, choice, item)) continue;
                                ui.SetFeature(choice, item); picked = true; break;
                            }
                        }
                        if (!picked) break;
                    }
                    return "ok: " + d.CharacterName + " chose " + cls.name + " in the window; choices left open " + c.State.Selections.Count(s => !s.Selected);
                }
                if (w[1] == "done")
                {
                    int before = d.Progression.CharacterLevel;
                    string name = d.CharacterName;
                    ui.Commit();
                    return Uiwin.LevelDoneVerdict(before, d.Progression.CharacterLevel, ui.IsShow, name);
                }
                return usage;
            }

            // ------------------------------------------------------------ spellbook window
            string Spell(string[] w)
            {
                const string usage = "fail: ui-spell open|memorize|forget <member> [<name part>] | close";
                Game game = Game.Instance;
                if (w.Length == 2 && w[1] == "close") return CloseServiceWindow(game.UI == null ? null : game.UI.ServiceWindow);
                if (w.Length < 3) return usage;
                UnitEntityData unit = _g.BotUnit(w[2]);
                if (unit == null) return "fail: no party member '" + w[2] + "'";
                var ctl = game.UI == null ? null : game.UI.SpellBookController;
                if (ctl == null) return "fail: no spellbook window controller";
                if (w[1] == "open")
                {
                    if (!ctl.IsShow) game.UI.ServiceWindow.HandleOpenSpellbook();
                    SelectLikeAClick(unit);
                    return ctl.IsShow ? "ok: spellbook window open, showing " + (ctl.CurrentCharacter == null ? "nobody" : ctl.CurrentCharacter.CharacterName) + (ctl.CurrentSpellbook != null ? ", book " + ctl.CurrentSpellbook.Blueprint.name : ", no book") : "fail: the spellbook window did not open";
                }
                if (w.Length < 4 || (w[1] != "memorize" && w[1] != "forget")) return usage;
                if (!ctl.IsShow) return "fail: the spellbook window is not open (ui-spell open first)";
                if (ctl.CurrentCharacter != unit) return "fail: the window shows " + (ctl.CurrentCharacter == null ? "nobody" : ctl.CurrentCharacter.CharacterName) + ", not " + unit.CharacterName;
                Spellbook book = ctl.CurrentSpellbook;
                if (book == null) return "skip: " + unit.CharacterName + " has no spellbook in the window";
                string part = w[3];
                var slots = new Dictionary<SlotAddr, SpellSlot>();
                SpellprepTable(book, null, slots);
                var addrs = new List<SlotAddr>(slots.Keys);
                addrs.Sort();
                if (w[1] == "forget")
                {
                    foreach (var item in UnityEngine.Object.FindObjectsOfType<Kingmaker.UI.ServiceWindow.SpellSlotItem>())
                    {
                        var data = SlotData(item);
                        if (data == null || data.Spell == null || data.Spell.Blueprint == null || data.Spell.Blueprint.name.IndexOf(part, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        string name = data.Spell.Blueprint.name;
                        item.TryForgetSpell();
                        return "ok: " + unit.CharacterName + " forgot " + name + " with the slot widget's own forget";
                    }
                    return "skip: no slot widget of the open spellbook holds a spell with a name like '" + part + "' (or the window keeps its slot data under another name)";
                }
                for (int level = 0; level < SpellcastLevels; level++)
                    foreach (AbilityData known in book.GetKnownSpells(level))
                    {
                        if (known == null || known.Blueprint == null || known.Blueprint.name.IndexOf(part, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        foreach (SlotAddr a in addrs)
                        {
                            SpellSlot slot = slots[a];
                            if (a.Level != level || slot.Spell != null) continue;
                            var spell = new AbilityData(known.Blueprint, book);
                            if (!ctl.PosibleMemorize(spell, slot)) continue;
                            if (!ctl.MemorizeWithSound(spell, slot)) continue;
                            ctl.OnChangeMemorizePanel();
                            return "ok: " + unit.CharacterName + " prepared " + known.Blueprint.name + " in slot " + a.Encode() + " through the spellbook window";
                        }
                    }
                return "skip: " + unit.CharacterName + " has no known spell with a name like '" + part + "' and a free slot of its level";
            }

            /// <summary>The mechanic slot a slot widget shows: a private field of SpellSlotItem [IL]; null when the build names it otherwise.</summary>
            static SpellSlot SlotData(Kingmaker.UI.ServiceWindow.SpellSlotItem item)
            {
                var f = typeof(Kingmaker.UI.ServiceWindow.SpellSlotItem).GetField("m_SpellMechanicSlotData", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                return f == null ? null : f.GetValue(item) as SpellSlot;
            }

            // ------------------------------------------------------------ vendor window
            string Vendor(string[] w)
            {
                const string usage = "fail: ui-vendor open|state|deal|close";
                if (w.Length < 2) return usage;
                Game game = Game.Instance;
                var trade = game.Vendor;
                var ui = UnityEngine.Object.FindObjectOfType<Kingmaker.UI.Vendor.VendorUI>();
                if (w[1] == "open")
                {
                    UnitEntityData me = game.Player.MainCharacter.Value;
                    if (me == null) return "fail: no main character";
                    if (trade.IsTrading) return "fail: a trade is already on (ui-vendor close first)";
                    string why;
                    UnitEntityData vendor = _g.BotFindVendor(me, true, out why);
                    if (vendor == null) return why;
                    EventBus.RaiseEvent<IVendorUIHandler>(h => h.HandleTradeStarted(vendor));
                    return "ok: asked for the vendor window of " + vendor.CharacterName + " (the window opens on the next frame: ui-vendor state)";
                }
                if (w[1] == "state")
                {
                    bool shown = ui != null && ui.IsShow;
                    string vendorName = trade.IsTrading && trade.VendorUnit != null ? trade.VendorUnit.CharacterName : "nobody";
                    int goods = trade.IsTrading && trade.VendorUnit != null && trade.VendorUnit.VendorInventory != null ? trade.VendorUnit.VendorInventory.Count() : 0;
                    return (shown && trade.IsTrading ? "ok: " : "fail: ") + "vendor window " + (shown ? "shown" : "not shown") + ", trading " + trade.IsTrading + " with " + vendorName + ", goods " + goods + ", gold " + game.Player.Money;
                }
                if (ui == null || !ui.IsShow || !trade.IsTrading) return w[1] == "close" ? "ok: the vendor window was not open" : "fail: the vendor window is not open (ui-vendor open, then retry)";
                if (w[1] == "close")
                {
                    if (trade.IsChanged) return "fail: items are on the deal tables, the game would ask first";
                    ui.HandleTradeExit();
                    return "ok: vendor window closed with its close button's call (shown: " + ui.IsShow + ", trading: " + trade.IsTrading + ")";
                }
                if (w[1] == "deal")
                {
                    long gold = game.Player.Money;
                    ItemEntity item = game.Player.Inventory.Items.FirstOrDefault(i => i != null && i.Blueprint != null && i.Wielder == null && i.HoldingSlot == null && !LooksLikeCoins(i) && trade.GetItemSellPrice(i) > 0);
                    if (item == null) return "skip: nothing sellable in the party inventory";
                    trade.AddForSell(item, 1);
                    if (!trade.IsDealPossible) return "fail: the game says the deal is not possible with " + item.Blueprint.name + " on the sell table";
                    string name = item.Blueprint.name;
                    ui.Deal();
                    return "ok: pressed Deal with " + name + " on the sell table; gold " + gold + " -> " + game.Player.Money;
                }
                return usage;
            }
        }
#else
        string BotuiAction(string[] w, Session session) { return null; }
#endif
    }
}
