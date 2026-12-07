using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop.Net;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Facts;
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Items.Components;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.Designers.EventConditionActionSystem.Events;
using Kingmaker.ElementsSystem;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: test-bot actions that reach switches no scenario could reach before (run C gaps list). Bot
    // only; nothing here runs for players, sends a message or installs a hook. NOT COMPILED OR RUN YET: written in a
    // cloud container without the game's dlls (2026-12-07); the first Mac build is the first check. The game-free
    // actions of the same list (disk-free, disk-notice, ack-mute, memory-reset, owner-is) are in src/Botswitches.cs.
    //
    //   stop <unit> | hold <unit>      "stophold": THIS copy: selects only that unit and calls SelectionManagerBase.Stop() /
    //                                  .Hold() as the key or the menu-bar button does, then gives the selection back.
    //   hold-is <unit> on|off          "stophold": ok when the unit's HoldState is so on this copy (retry on the other copy)
    //   requests-pending [n]           "requestwait": ok when this joined copy has n (default 1) requests waiting for the host
    //   give-ring                      host: one ring of the cheapest ring blueprint in the party inventory
    //   wear-same <unit>               "wearer": THIS copy: that ring (the cheapest ring blueprint, loose in the party
    //                                  inventory) goes into an empty slot of the unit. "H wear-same {a}" then "C wear-same {b}"
    //                                  puts the one ring on two characters in the same second.
    //   ring-wearers <n>               ok when n characters of the party wear that ring on this copy
    //   unwear-same <unit>             THIS copy: takes the ring off the unit again (tidy-up, host or joined copy)
    //   dlc-item-add host|standin      "dlcitems", joined copy: an item with a DLC restriction is added to the party
    //                                  inventory as if this copy lacked the DLC; "host" fails unless the host's item itself
    //                                  came, "standin" unless the game's stand-in did (the switch off). The item is removed again.
    //   healthtrig-hit [n|half]        "healthtrig", host: the game's own RuleDealDamage on the unit that owns the first
    //                                  health trigger found among the IDamageHandler subscribers (n hit points, or half of
    //                                  what it has left); "skip:" when this area has none
    //   healthtrig-state <counter> [n] (in GameBridge.Healthtrig.cs) with a counter name: fails unless it is at least n (default 1)
    //
    // Game members used (2.1.7b; the first five from this repository's own code, the rest guessed from the member lists):
    // SelectionManagerBase.Instance/.SelectedUnits (List)/.Stop()/.Hold(), UnitEntityData.HoldState, ItemSlot.MaybeItem/
    // .InsertItem/.RemoveItem, ItemsCollection.Add/.Remove, ResourcesLibrary.GetBlueprints, ItemDlcRestriction (Dlc, ChangeTo,
    // IsRestricted), RuleDealDamage(initiator, target, DamageBundle), DamageDescription.CreateDamage() [guess],
    // BlueprintItemEquipmentRing [guess].
    public partial class GameBridge
    {
#if !COOP_STUBS
        string BotswitchesAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            switch (w[0])
            {
                case "stop": case "hold": return BotswitchesStopHold(w);
                case "hold-is": return BotswitchesHoldIs(w);
                case "requests-pending":
                {
                    int n = 1;
                    if (w.Length > 1 && !int.TryParse(w[1], out n)) return "fail: requests-pending [n]";
                    return _requests.Count == n ? "ok: " + n + " request(s) wait for the host" : "fail: " + _requests.Count + " request(s) wait for the host, wanted " + n;
                }
                case "give-ring": return BotswitchesGiveRing(session);
                case "wear-same": return BotswitchesWear(w, true);
                case "unwear-same": return BotswitchesWear(w, false);
                case "ring-wearers":
                {
                    int n;
                    if (w.Length != 2 || !int.TryParse(w[1], out n)) return "fail: ring-wearers <n>";
                    if (!InGame) return "fail: not in a game";
                    BlueprintItem ring = BotswitchesRing();
                    if (ring == null) return "skip: no ring blueprint in the game's data";
                    List<string> names = Game.Instance.Player.AllCharacters.Where(u => u != null && u.Body.AllSlots.Any(sl => sl.MaybeItem != null && sl.MaybeItem.Blueprint == ring)).Select(u => u.CharacterName).ToList();
                    return (names.Count == n ? "ok: " : "fail: wanted " + n + ", ") + names.Count + " character(s) wear " + ring.name + (names.Count > 0 ? " (" + string.Join(", ", names.ToArray()) + ")" : "") + " on this copy";
                }
                case "dlc-item-add": return BotswitchesDlcItem(w, session);
                case "healthtrig-hit": return BotswitchesHealthHit(w, session);
            }
            return null;
        }

        string BotswitchesStopHold(string[] w)
        {
            if (w.Length != 2) return "fail: " + w[0] + " <unit>";
            if (!InGame) return "fail: not in a game";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            SelectionManagerBase selection = SelectionManagerBase.Instance;
            if (selection == null || selection.SelectedUnits == null) return "fail: the game has no selection manager here";
            List<UnitEntityData> before = selection.SelectedUnits.ToList();
            try
            {
                selection.SelectedUnits.Clear();
                selection.SelectedUnits.Add(unit);
                if (w[0] == "hold") selection.Hold(); else selection.Stop();
            }
            finally
            {
                selection.SelectedUnits.Clear();
                foreach (UnitEntityData u in before) selection.SelectedUnits.Add(u);
            }
            return "ok: " + unit.CharacterName + " " + (w[0] == "hold" ? "held" : "stopped") + " here as the key does it (hold state " + (unit.HoldState ? "on" : "off") + ")";
        }

        string BotswitchesHoldIs(string[] w)
        {
            if (w.Length != 3 || (w[2] != "on" && w[2] != "off")) return "fail: hold-is <unit> on|off";
            if (!InGame) return "fail: not in a game";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            bool want = w[2] == "on";
            return unit.HoldState == want ? "ok: " + unit.CharacterName + " hold state is " + w[2] : "fail: " + unit.CharacterName + " hold state is " + (unit.HoldState ? "on" : "off") + ", wanted " + w[2];
        }

        /// <summary>The cheapest ring blueprint (cost, then guid: the same on every copy).</summary>
        static BlueprintItem BotswitchesRing()
        {
            return ResourcesLibrary.GetBlueprints<BlueprintItemEquipmentRing>()
                .Where(b => b != null && b.Cost > 0)
                .OrderBy(b => b.Cost).ThenBy(b => b.AssetGuid, StringComparer.Ordinal)
                .Cast<BlueprintItem>().FirstOrDefault();
        }

        string BotswitchesGiveRing(Session session)
        {
            if (!InGame) return "fail: not in a game";
            if (session != null && session.Mode == SessionMode.Client) return "fail: only the host makes items (the joined copy gets them with the belongings copy)";
            BlueprintItem ring = BotswitchesRing();
            if (ring == null) return "skip: no ring blueprint in the game's data";
            Game.Instance.Player.Inventory.Add(ring, 1);
            return "ok: one " + ring.name + " is in the party inventory (the joined copy gets it with the belongings copy)";
        }

        string BotswitchesWear(string[] w, bool put)
        {
            if (w.Length != 2) return "fail: " + w[0] + " <unit>";
            if (!InGame) return "fail: not in a game";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            BlueprintItem ring = BotswitchesRing();
            if (ring == null) return "skip: no ring blueprint in the game's data";
            if (!put)
            {
                foreach (ItemSlot slot in unit.Body.AllSlots)
                {
                    ItemEntity worn = slot.MaybeItem;
                    if (worn == null || worn.Blueprint != ring) continue;
                    slot.RemoveItem();
                    if (slot.MaybeItem == null) return "ok: took " + ring.name + " off " + unit.CharacterName;
                }
                return "ok: " + unit.CharacterName + " wears no " + ring.name;
            }
            ItemEntity loose = Game.Instance.Player.Inventory.Items.FirstOrDefault(i => i != null && i.Blueprint == ring && i.HoldingSlot == null);
            if (loose == null) return "skip: no loose " + ring.name + " in the party inventory on this copy (give-ring first, and wait for the belongings copy)";
            foreach (ItemSlot slot in unit.Body.AllSlots)
            {
                if (slot.MaybeItem != null) continue;
                slot.InsertItem(loose);
                if (slot.MaybeItem == loose) return "ok: " + unit.CharacterName + " now wears " + ring.name + " on this copy";
            }
            return "skip: " + unit.CharacterName + " has no empty slot that takes " + ring.name;
        }

        string BotswitchesDlcItem(string[] w, Session session)
        {
            if (w.Length != 2 || (w[1] != "host" && w[1] != "standin")) return "fail: dlc-item-add host|standin";
            if (!InGame) return "fail: not in a game";
            if (session == null || session.Mode != SessionMode.Client) return "skip: dlc-item-add is for a joined copy";
            if (DlcsaveEnabledField == null) return "skip: this game build has no m_Enabled cache on DlcData";
            BlueprintItem bp = null; ItemDlcRestriction restriction = null;
            foreach (BlueprintItem candidate in ResourcesLibrary.GetBlueprints<BlueprintItem>().Where(b => b != null).OrderBy(b => b.AssetGuid, StringComparer.Ordinal))
            {
                ItemDlcRestriction r = null;
                try { r = candidate.GetComponent<ItemDlcRestriction>(); } catch (Exception) { }
                if (r == null || r.ChangeTo == null) continue;
                DlcRoot.DlcData d = BlueprintRoot.Instance.DlcSettings.Get(r.Dlc);
                if (d == null || d == DlcRoot.DlcData.None) continue;
                bp = candidate; restriction = r; break;
            }
            if (bp == null) return "skip: no item with a DLC restriction in the game's data";
            DlcRoot.DlcData data = BlueprintRoot.Instance.DlcSettings.Get(restriction.Dlc);
            ItemsCollection inventory = Game.Instance.Player.Inventory;
            var known = new HashSet<ItemEntity>(inventory.Items);
            object was = DlcsaveEnabledField.GetValue(data);
            DlcsaveEnabledField.SetValue(data, (bool?)false);   // this copy "lacks" the DLC for the call
            List<ItemEntity> added;
            try { DlcsaveAdd(inventory, bp, 1); added = inventory.Items.Where(i => i != null && !known.Contains(i)).ToList(); }
            finally { DlcsaveEnabledField.SetValue(data, was); }
            bool host = added.Any(i => i.Blueprint == bp);
            string what = added.Count == 0 ? "nothing" : string.Join(", ", added.Select(i => i.Blueprint.name).ToArray());
            foreach (ItemEntity i in added) inventory.Remove(i);
            bool good = w[1] == "host" ? host : (!host && added.Count > 0);
            return (good ? "ok: " : "fail: wanted " + (w[1] == "host" ? "the host's item" : "the stand-in") + ", got ") + what + " for " + bp.name + " (" + restriction.Dlc + ", switch dlcitems "
                + (FeatureSwitches.On(FeatureSwitches.DlcItems) ? "on" : "off") + "); removed again";
        }

        string BotswitchesHealthHit(string[] w, Session session)
        {
            if (!InGame) return "fail: not in a game";
            if (session == null || session.Mode == SessionMode.Client) return "fail: healthtrig-hit is for the host (a joined copy deals no damage of its own)";
            var picker = new BotswitchesTriggerPicker();
            EventBus.RaiseEvent<IDamageHandler>(new Action<IDamageHandler>(picker.Look));
            UnitEntityData target = picker.Owner;
            if (target == null) return "skip: this area has no health trigger with a living owner listening (needs a save in an area that has one)";
            int amount = 1;
            bool half = w.Length < 2 || w[1] == "half";
            if (half) amount = Math.Max(1, target.HPLeft / 2);
            else if (!int.TryParse(w[1], out amount) || amount < 1 || amount > 100000) return "fail: healthtrig-hit [n|half]";
            var description = new DamageDescription { TypeDescription = new DamageTypeDescription { Type = Kingmaker.Enums.Damage.DamageType.Direct }, Dice = new DiceFormula(0, DiceType.Zero), Bonus = amount };
            var rule = new RuleDealDamage(target, target, new DamageBundle(description.CreateDamage()));
            Rulebook.Trigger(rule);
            return "ok: " + amount + " damage to " + target.CharacterName + " (a " + picker.Kind + " listens on it); hit points left " + target.HPLeft;
        }

        /// <summary>Finds the first unit-health trigger with a living owner among the IDamageHandler subscribers (a class of its own: no game type in GameBridge's fields).</summary>
        sealed class BotswitchesTriggerPicker
        {
            public UnitEntityData Owner;
            public string Kind = "";

            public void Look(IDamageHandler h)
            {
                if (Owner != null || h == null) return;
                try
                {
                    GameLogicComponent c = h as GameLogicComponent;
                    if (c == null) return;
                    string kind = c is UnitHealthTrigger ? "UnitHealthTrigger" : c is EvaluatedUnitHealthTrigger ? "EvaluatedUnitHealthTrigger" : null;
                    if (kind == null) return;
                    UnitEntityData owner = c.GetSubscribingUnit();
                    if (owner == null || !owner.IsInGame || owner.HPLeft <= 1) return;
                    Owner = owner; Kind = kind;
                }
                catch (Exception) { }   // one odd subscriber does not stop the search
            }
        }
#else
        string BotswitchesAction(string[] w, Session session) { return null; }
#endif
    }
}
