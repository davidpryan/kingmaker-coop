using System;
using System.Collections.Generic;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using KingmakerCoop.Net;
using UnityEngine;
#if !COOP_STUBS
using Kingmaker.UI.UnitSettings;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "ownlayout" part (issue #383). Game-facing code lives in src/Game/ and src/Main.cs; the
    // book and the rearranging rule are game-free in src/PartyMemory.cs (PartyMemory.LayoutBook).
    //
    // A joined player's action bar order, helmet and backpack visibility (UnitDescriptor.UISettings) and formation
    // (Player.CurrentFormationIndex) are in the save, so every host save they load put back the host's copy of them.
    // Behind the opt-in switch "ownlayout", on a joined copy only:
    // - just before a load (prefix on Game.LoadGame, the existing core hook), the copy writes down, for each party
    //   member it owns, a key per action bar slot (slot kind + blueprint guid), ShowHelm and ShowBackpack, and the
    //   formation index;
    // - 2 s after the copy is back in a game, it puts them back: the slots the loaded save brought are rearranged into
    //   the remembered order (the same slot objects, only moved, so nothing of the old world is kept), then
    //   UISettings.SetDirty(); a slot gained since keeps a free place. Nothing is sent: the host's copy keeps its own.
    // Members read (2.1.7b member lists): UnitUISettings.Slots (public field, MechanicActionBarSlot[]), ShowHelm and
    // ShowBackpack (public get/set), SetDirty() (public); MechanicActionBarSlotAbility.Ability,
    // MechanicActionBarSlotActivableAbility.ActivatableAbility, MechanicActionBarSlotSpontaneusSpell.Spell,
    // MechanicActionBarSlotSpontaneusConvertedSpell.Spell (public fields), MechanicActionBarSlotItem.Item and
    // MechanicActionBarSlotMemorizedSpell.SpellSlot (public properties), SpellSlot.Spell (public field), and
    // Player.CurrentFormationIndex (public get/set). Guessed: that the action bar shows the new order without a
    // reselect, and that the game's own automatic additions after a load do not undo it. Nothing has run in the game.
    public partial class GameBridge
    {
        readonly PartyMemory.LayoutBook _layouts = new PartyMemory.LayoutBook();
        double _layoutsBackAt = -1;
        string _layoutsLast = "";

        static bool OwnlayoutOn { get { return FeatureSwitches.On(FeatureSwitches.OwnLayout); } }

        /// <summary>From OnGameLoad on a joined copy: write down this player's own layouts before the world is replaced.</summary>
        void OwnlayoutBeforeLoad()
        {
            if (!OwnlayoutOn || Session == null || Session.Mode != SessionMode.Client || !Session.Welcomed || !InGame) return;
            try
            {
                int units = 0;
                foreach (UnitEntityData u in Game.Instance.Player.Party)
                {
                    if (u == null || Session.OwnerOf(u.UniqueId) != Session.LocalId) continue;
                    PartyMemory.LayoutBook.Unit l = OwnlayoutRead(u);
                    if (l == null) continue;
                    _layouts.Remember(u.UniqueId, l);
                    units++;
                }
                _layouts.Formation = OwnlayoutFormation();
                _layouts.MarkPending();
                _layoutsBackAt = -1;
                Log("Co-op: own layout written down for " + units + " character(s) before the load (formation " + _layouts.Formation + ")");
            }
            catch (Exception ex) { Once("ownlayout-read", "Co-op: own action bar layout not written down: " + ex.Message); }
        }

        /// <summary>Every frame: 2 s after a load that was written down, put the layouts back.</summary>
        void OwnlayoutTick(Session session)
        {
            if (!_layouts.Pending) return;
            if (session == null || session.Mode != SessionMode.Client || !OwnlayoutOn) { _layouts.Forget(); return; }
            if (!InGame) { _layoutsBackAt = -1; return; }
            double now = Time.realtimeSinceStartup;
            if (_layoutsBackAt < 0) { _layoutsBackAt = now + 2; return; }
            if (now < _layoutsBackAt) return;
            _layouts.Done();
            try { _layoutsLast = OwnlayoutPutBack(session); Log("Co-op: " + _layoutsLast); }
            catch (Exception ex) { _layoutsLast = "failed: " + ex.Message; Once("ownlayout-back", "Co-op: own action bar layout not put back: " + ex.Message); }
        }

#if !COOP_STUBS
        /// <summary>The key of one slot: kind and blueprint ("" empty or unknown kind).</summary>
        static string OwnlayoutKey(MechanicActionBarSlot s)
        {
            if (s == null || s is MechanicActionBarSlotEmpty) return "";
            string guid = null, kind = s.GetType().Name.Replace("MechanicActionBarSlot", "");
            var ab = s as MechanicActionBarSlotAbility;
            if (ab != null && ab.Ability != null && ab.Ability.Blueprint != null) guid = ab.Ability.Blueprint.AssetGuid;
            var act = s as MechanicActionBarSlotActivableAbility;
            if (act != null && act.ActivatableAbility != null && act.ActivatableAbility.Blueprint != null) guid = act.ActivatableAbility.Blueprint.AssetGuid;
            var item = s as MechanicActionBarSlotItem;
            if (item != null && item.Item != null && item.Item.Blueprint != null) guid = item.Item.Blueprint.AssetGuid;
            var mem = s as MechanicActionBarSlotMemorizedSpell;
            if (mem != null && mem.SpellSlot != null && mem.SpellSlot.Spell != null && mem.SpellSlot.Spell.Blueprint != null) guid = mem.SpellSlot.Spell.Blueprint.AssetGuid + "@" + mem.SpellSlot.SpellLevel;
            var spo = s as MechanicActionBarSlotSpontaneusSpell;
            if (spo != null && spo.Spell != null && spo.Spell.Blueprint != null) guid = spo.Spell.Blueprint.AssetGuid;
            var conv = s as MechanicActionBarSlotSpontaneusConvertedSpell;
            if (conv != null && conv.Spell != null && conv.Spell.Blueprint != null) guid = conv.Spell.Blueprint.AssetGuid;
            return guid == null ? kind + ":?" : kind + ":" + guid;
        }

        /// <summary>UnitUISettings.Slots is null until the game first asks for a slot (UnitUISettings.GetSlot, IL: it
        /// allocates 0x8c entries then); a member whose bar was never shown has none yet. Do what the game does.</summary>
        static MechanicActionBarSlot[] OwnlayoutSlots(UnitUISettings ui)
        {
            if (ui == null) return null;
            if (ui.Slots == null) ui.Slots = new MechanicActionBarSlot[0x8c];
            return ui.Slots;
        }

        static PartyMemory.LayoutBook.Unit OwnlayoutRead(UnitEntityData u)
        {
            UnitUISettings ui = u.Descriptor != null ? u.Descriptor.UISettings : null;
            if (ui == null || OwnlayoutSlots(ui) == null) return null;
            var keys = new string[ui.Slots.Length];
            for (int i = 0; i < keys.Length; i++) keys[i] = OwnlayoutKey(ui.Slots[i]);
            return new PartyMemory.LayoutBook.Unit { Slots = keys, ShowHelm = ui.ShowHelm, ShowBackpack = ui.ShowBackpack };
        }

        string OwnlayoutPutBack(Session session)
        {
            int units = 0, moved = 0, kept = 0;
            foreach (UnitEntityData u in Game.Instance.Player.Party)
            {
                if (u == null || session.OwnerOf(u.UniqueId) != session.LocalId) continue;
                PartyMemory.LayoutBook.Unit want = _layouts.Find(u.UniqueId);
                UnitUISettings ui = u.Descriptor != null ? u.Descriptor.UISettings : null;
                if (want == null || OwnlayoutSlots(ui) == null) continue;
                units++;
                if (ui.ShowHelm != want.ShowHelm) ui.ShowHelm = want.ShowHelm;
                if (ui.ShowBackpack != want.ShowBackpack) ui.ShowBackpack = want.ShowBackpack;
                MechanicActionBarSlot[] slots = ui.Slots;
                var current = new string[slots.Length];
                for (int i = 0; i < slots.Length; i++) current[i] = OwnlayoutKey(slots[i]);
                int dropped;
                int[] order = PartyMemory.LayoutBook.Arrange(want.Slots, current, out dropped);
                if (dropped > 0 || PartyMemory.LayoutBook.Unchanged(order, current)) { kept++; continue; }
                var before = (MechanicActionBarSlot[])slots.Clone();
                for (int i = 0; i < slots.Length; i++)
                    slots[i] = order[i] >= 0 ? before[order[i]] : (before[i] is MechanicActionBarSlotEmpty ? before[i] : new MechanicActionBarSlotEmpty());
                // An empty slot object taken from another place is never shared between two positions.
                var seen = new HashSet<MechanicActionBarSlot>();
                for (int i = 0; i < slots.Length; i++) if (!seen.Add(slots[i])) slots[i] = new MechanicActionBarSlotEmpty();
                ui.SetDirty();
                moved++;
            }
            if (_layouts.Formation >= 0 && Game.Instance.Player.CurrentFormationIndex != _layouts.Formation && _layouts.Formation < Game.Instance.Player.FormationSetCount)
                Game.Instance.Player.CurrentFormationIndex = _layouts.Formation;
            return "own layout put back after the load: " + units + " character(s), " + moved + " action bar(s) rearranged, " + kept + " left as loaded; formation " + Game.Instance.Player.CurrentFormationIndex;
        }
        static int OwnlayoutFormation() { return Game.Instance.Player.CurrentFormationIndex; }
#else
        static int OwnlayoutFormation() { return -1; }
        static PartyMemory.LayoutBook.Unit OwnlayoutRead(UnitEntityData u) { return null; }
        string OwnlayoutPutBack(Session session) { return "not in the stand-in game"; }
#endif

        /// <summary>Bot: "layout-print &lt;member&gt;" (the action bar keys, helmet, backpack and formation here),
        /// "layout-swap &lt;member&gt; &lt;a&gt; &lt;b&gt;" (swaps two action bar slots and flips the helmet, as a player would),
        /// "layout-note" (the newest put-back line).</summary>
        string OwnlayoutBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "layout-print" && w[0] != "layout-swap" && w[0] != "layout-note" && w[0] != "layout-fill")) return null;
            if (w[0] == "layout-note") return "ok: written down " + _layouts.Count + ", put back " + _layouts.Restores + (_layoutsLast != "" ? ", newest '" + _layoutsLast + "'" : "");
#if !COOP_STUBS
            if (!InGame) return "fail: not in a game";
            if (w.Length < 2) return "fail: " + w[0] + " <member>" + (w[0] == "layout-swap" ? " <a> <b>" : "");
            UnitEntityData u = BotUnit(w[1]);
            if (u == null) return "fail: no party member " + w[1];
            UnitUISettings ui = u.Descriptor.UISettings;
            if (w[0] == "layout-print")
            {
                PartyMemory.LayoutBook.Unit l = OwnlayoutRead(u);
                if (l == null) return "fail: no action bar";
                var shown = new List<string>();
                for (int i = 0; i < l.Slots.Length; i++) if (l.Slots[i] != "") shown.Add(i + "=" + l.Slots[i]);
                return "ok: " + u.CharacterName + " bar " + string.Join(" ", shown.ToArray()) + "; helm " + (l.ShowHelm ? "shown" : "hidden") + "; backpack " + (l.ShowBackpack ? "shown" : "hidden")
                    + "; formation " + Game.Instance.Player.CurrentFormationIndex;
            }
            if (w[0] == "layout-fill") return OwnlayoutFill(u, ui, w);
            int a, b;
            OwnlayoutSlots(ui);
            if (w.Length < 4 || !int.TryParse(w[2], out a) || !int.TryParse(w[3], out b) || a < 0 || b < 0 || a >= ui.Slots.Length || b >= ui.Slots.Length || a == b) return "fail: layout-swap <member> <a> <b> (two different slot numbers below " + ui.Slots.Length + ")";
            if (OwnlayoutKey(ui.Slots[a]) == "" && OwnlayoutKey(ui.Slots[b]) == "") return "skip: slots " + a + " and " + b + " are both empty";
            MechanicActionBarSlot t = ui.Slots[a]; ui.Slots[a] = ui.Slots[b]; ui.Slots[b] = t;
            ui.ShowHelm = !ui.ShowHelm;
            ui.SetDirty();
            return "ok: " + u.CharacterName + " slots " + a + " and " + b + " swapped (now " + OwnlayoutKey(ui.Slots[a]) + " / " + OwnlayoutKey(ui.Slots[b]) + "), helm " + (ui.ShowHelm ? "shown" : "hidden");
#else
            return "fail: not in the stand-in game";
#endif
        }

#if !COOP_STUBS
        readonly List<KeyValuePair<string, int>> _layoutFilled = new List<KeyValuePair<string, int>>();   // (unit id, slot) the bot filled

        /// <summary>
        /// Bot (hollow rerun 2026-12-16, layout-keep: "layout-swap ... slots 0 and 1 are both empty"): "layout-fill &lt;member&gt;
        /// &lt;slot&gt; ..." puts the member's own abilities, then its toggles, into those empty slots on this copy
        /// (PartyMemory.LayoutBook.FillPicks), as a player dragging them there would; a filled slot is left alone.
        /// "layout-fill &lt;member&gt; undo" empties the slots this copy's bot filled. Members (2.1.7b IL): UnitUISettings.SetSlot
        /// (slot, index), MechanicActionBarSlot.Unit, MechanicActionBarSlotAbility.Ability, MechanicActionBarSlotActivableAbility
        /// .ActivatableAbility (public fields), MechanicActionBarSlotEmpty.
        /// </summary>
        string OwnlayoutFill(UnitEntityData u, UnitUISettings ui, string[] w)
        {
            MechanicActionBarSlot[] slots = OwnlayoutSlots(ui);
            if (w.Length > 2 && w[2] == "undo")
            {
                int emptied = 0;
                foreach (KeyValuePair<string, int> f in _layoutFilled.ToArray())
                {
                    if (f.Key != u.UniqueId || f.Value >= slots.Length) continue;
                    ui.SetSlot(new MechanicActionBarSlotEmpty(), f.Value);
                    _layoutFilled.Remove(f); emptied++;
                }
                ui.SetDirty();
                return "ok: " + u.CharacterName + ": " + emptied + " slot(s) the bot filled emptied again";
            }
            var wanted = new List<int>();
            for (int i = 2; i < w.Length; i++) { int at; if (int.TryParse(w[i], out at) && at >= 0 && at < slots.Length) wanted.Add(at); else return "fail: layout-fill <member> <slot> [slot ...] | undo (slots below " + slots.Length + ")"; }
            if (wanted.Count == 0) return "fail: layout-fill <member> <slot> [slot ...] | undo";
            var made = new List<MechanicActionBarSlot>();
            foreach (Kingmaker.UnitLogic.Abilities.Ability fact in u.Descriptor.Abilities.Enumerable)
                if (fact != null && fact.Blueprint != null && fact.SourceItem == null) made.Add(new MechanicActionBarSlotAbility { Ability = fact.Data, Unit = u });
            foreach (Kingmaker.UnitLogic.ActivatableAbilities.ActivatableAbility t in u.Descriptor.ActivatableAbilities.Enumerable)
                if (t != null && t.Blueprint != null) made.Add(new MechanicActionBarSlotActivableAbility { ActivatableAbility = t, Unit = u });
            var keys = new List<string>(); foreach (MechanicActionBarSlot m in made) keys.Add(OwnlayoutKey(m));
            var bar = new List<string>(); foreach (MechanicActionBarSlot m in slots) bar.Add(OwnlayoutKey(m));
            int[] picks = PartyMemory.LayoutBook.FillPicks(keys, bar, wanted);
            var said = new List<string>();
            for (int i = 0; i < picks.Length; i++)
            {
                if (picks[i] < 0) { said.Add(wanted[i] + "=" + (bar[wanted[i]] != "" ? "kept " + bar[wanted[i]] : "none left")); continue; }
                ui.SetSlot(made[picks[i]], wanted[i]);
                _layoutFilled.Add(new KeyValuePair<string, int>(u.UniqueId, wanted[i]));
                said.Add(wanted[i] + "=" + keys[picks[i]]);
            }
            ui.SetDirty();
            bool any = false; foreach (int at in wanted) if (ui.Slots != null && at < ui.Slots.Length && OwnlayoutKey(ui.Slots[at]) != "") any = true;
            return (any ? "ok: " : "skip: ") + u.CharacterName + " bar " + string.Join(" ", said.ToArray()) + (any ? "" : " (no ability or toggle of its own to put there)");
        }
#endif
    }
}
