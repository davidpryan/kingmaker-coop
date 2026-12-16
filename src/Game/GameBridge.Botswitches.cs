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
using Kingmaker.Items.Slots;
using Kingmaker.UnitLogic.Buffs;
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
    //   hold-key on|off                "holdslow": THIS copy tells the others it holds the hold-to-play key (as the key does)
    //   hold-slow <n>                  "holdslow": ok when n other players hold the key and this copy runs at the slowed speed (n > 0) or normal (0)
    //   autosave-skipped mark|[n]      "skipautosave": ok when n more of the game's autosaves were skipped on this copy since the mark
    //   buff-end <unit> <name> <s>     "buffends": THIS copy's buff ends in s seconds (the host's end is left alone)
    //   buff-left <unit> <name> <s>    "buffends": ok when this copy's buff has at least s seconds left
    //   healthtrig-hit [n|half|cross]  "healthtrig", host: the game's own RuleDealDamage on a living unit of the blueprint the
    //                                  first health trigger among the IDamageHandler subscribers names (n hit points, half of
    //                                  what it has left, or "cross": just past its next threshold, src/Healthcross.cs); "skip:" when none;
    //                                  "cross" hits again (at most 6 hits) while the unit stays over the threshold and fails when
    //                                  it never crosses (PC job 2026-12-16-r15-rerun: 35 of 52 landed, nothing fired, step said ok)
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
                case "wear-same": return BotswitchesWear(w, true, session);
                case "unwear-same": return BotswitchesWear(w, false, session);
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
                case "hold-key": return BotswitchesHoldKey(w);
                case "hold-slow": return BotswitchesHoldSlow(w, session);
                case "autosave-skipped": return BotswitchesAutosaveSkipped(w);
                case "buff-end": case "buff-left": return BotswitchesBuff(w);
            }
            return null;
        }

        /// <summary>"holdslow": this copy reports the hold-to-play key as held (HoldslowTick reads it).</summary>
        internal static bool BotswitchesHoldKeyOn;

        string BotswitchesHoldKey(string[] w)
        {
            if (w.Length != 2 || (w[1] != "on" && w[1] != "off")) return "fail: hold-key on|off";
            BotswitchesHoldKeyOn = w[1] == "on";
            return "ok: this copy " + (BotswitchesHoldKeyOn ? "tells the others it holds" : "no longer holds") + " the hold-to-play key";
        }

        string BotswitchesHoldSlow(string[] w, Session session)
        {
            int n;
            if (w.Length != 2 || !int.TryParse(w[1], out n)) return "fail: hold-slow <players holding the key besides this one>";
            if (!InGame || session == null) return "fail: not in a game";
            float scale = Game.Instance.TimeController != null ? Game.Instance.TimeController.PlayerTimeScale : -1f;
            bool slowed = Math.Abs(scale - HoldSlow.Scale) < 0.02f;
            bool good = session.HoldersNow == n && slowed == (n > 0);
            return (good ? "ok: " : "fail: wanted " + n + " holder(s) and " + (n > 0 ? "slowed" : "normal") + " speed, ") + session.HoldersNow + " other player(s) hold the key, player time scale " + scale.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ", ticks run slowed here " + HoldslowApplied;
        }

        static int _botswitchesSkipMark;

        /// <summary>"skipautosave": "autosave-skipped mark" remembers the count; "autosave-skipped [n]" is ok when n (default 1) more autosaves were skipped since.</summary>
        string BotswitchesAutosaveSkipped(string[] w)
        {
            if (w.Length > 1 && w[1] == "mark") { _botswitchesSkipMark = _ownsaveSkipped; return "ok: " + _ownsaveSkipped + " autosave(s) skipped on this copy so far"; }
            int n = 1;
            if (w.Length > 1 && !int.TryParse(w[1], out n)) return "fail: autosave-skipped [mark|n]";
            int got = _ownsaveSkipped - _botswitchesSkipMark;
            return (got >= n ? "ok: " : "fail: wanted " + n + ", ") + got + " autosave(s) skipped since the mark (switch skipautosave " + (FeatureSwitches.On(FeatureSwitches.SkipAutosave) ? "on" : "off") + ")";
        }

        /// <summary>
        /// "buffends": "buff-end &lt;unit&gt; &lt;name part&gt; &lt;seconds&gt;" sets THIS copy's buff to end after that long (Buff.RemoveAfterDelay, the call the part itself
        /// uses), so the copy's end differs from the host's on purpose; "buff-left &lt;unit&gt; &lt;name part&gt; &lt;min&gt;" is ok when this copy's buff has at least that many seconds left.
        /// </summary>
        string BotswitchesBuff(string[] w)
        {
            double seconds;
            if (w.Length != 4 || !double.TryParse(w[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out seconds) || seconds < 0 || seconds > 100000) return "fail: " + w[0] + " <unit> <buff name part> <seconds>";
            if (!InGame) return "fail: not in a game";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            Buff buff = unit.Descriptor.Buffs.Enumerable.FirstOrDefault(b => b != null && b.Blueprint != null && b.Blueprint.name.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) >= 0);
            if (buff == null) return "fail: " + unit.CharacterName + " has no buff named like '" + w[2] + "' on this copy";
            if (w[0] == "buff-end")
            {
                buff.RemoveAfterDelay(TimeSpan.FromSeconds(seconds));
                return "ok: " + buff.Blueprint.name + " on " + unit.CharacterName + " ends in " + seconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " s on this copy";
            }
            double left = buff.IsPermanent ? -1 : buff.TimeLeft.TotalSeconds;
            return (left >= seconds ? "ok: " : "fail: wanted at least " + seconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " s left, ") + buff.Blueprint.name + " on " + unit.CharacterName + " has " + left.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " s left on this copy";
        }

        string BotswitchesStopHold(string[] w)
        {
            if (w.Length != 2) return "fail: " + w[0] + " <unit>";
            if (!InGame) return "fail: not in a game";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            // 2.1.7b IL: nothing ever assigns SelectionManagerBase.Instance; the game reads Kingmaker.UI.Selection.SelectionManager.Instance
            SelectionManagerBase selection = Kingmaker.UI.Selection.SelectionManager.Instance;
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
            // A loop, not Linq: mcs would cache the lambdas' game types in GameBridge's fields (tools/coretypes).
            BlueprintItemEquipmentRing best = null;
            foreach (BlueprintItemEquipmentRing b in ResourcesLibrary.GetBlueprints<BlueprintItemEquipmentRing>())
                if (b != null && b.Cost > 0 && (best == null || b.Cost < best.Cost || (b.Cost == best.Cost && string.CompareOrdinal(b.AssetGuid, best.AssetGuid) < 0))) best = b;
            return best;
        }

        static List<BlueprintItem> BotswitchesItemsByGuid()
        {
            var list = new List<BlueprintItem>();
            foreach (BlueprintItem b in ResourcesLibrary.GetBlueprints<BlueprintItem>()) if (b != null) list.Add(b);
            list.Sort(new Comparison<BlueprintItem>(BotswitchesByGuid));
            return list;
        }
        static int BotswitchesByGuid(BlueprintItem x, BlueprintItem y) { return string.CompareOrdinal(x.AssetGuid, y.AssetGuid); }

        string BotswitchesGiveRing(Session session)
        {
            if (!InGame) return "fail: not in a game";
            if (session != null && session.Mode == SessionMode.Client) return "fail: only the host makes items (the joined copy gets them with the belongings copy)";
            BlueprintItem ring = BotswitchesRing();
            if (ring == null) return "skip: no ring blueprint in the game's data";
            Game.Instance.Player.Inventory.Add(ring, 1);
            return "ok: one " + ring.name + " is in the party inventory (the joined copy gets it with the belongings copy)";
        }

        string BotswitchesWear(string[] w, bool put, Session session)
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
            if (loose == null) return (session != null && session.Mode == SessionMode.Client ? "fail: no loose " + ring.name + " in the party inventory on this joined copy (the host gave it: the belongings copy did not bring it)" : "skip: no loose " + ring.name + " in the party inventory on this copy (give-ring first)");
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
            foreach (BlueprintItem candidate in BotswitchesItemsByGuid())
            {
                ItemDlcRestriction r = null;
                try { r = candidate.GetComponent<ItemDlcRestriction>(); } catch (Exception) { }
                if (r == null || r.ChangeTo == null) continue;
                DlcRoot.DlcData d = BlueprintRoot.Instance.DlcSettings.Get(r.Dlc);
                if (d == null || d == DlcRoot.DlcData.None) continue;
                bp = candidate; restriction = r; break;
            }
            // PC job 2026-12-16 hollow68: "no item with a DLC restriction in the game's data" on 2.1.7b (the game's own scan of
            // every item). Then the bot lends one item a restriction for this call only, as the data would have it: a fresh
            // ItemDlcRestriction (Dlc: the first DLC with data, ChangeTo: another item) appended to its ComponentsArray and taken
            // off again below. [IL 2.1.7b] ItemsEntityFactory.CreateEntity reads it through BlueprintExtenstions.GetComponent,
            // which walks ComponentsArray with no cache, and IsRestricted reads DlcSettings.Get(Dlc).Enabled.
            BlueprintComponent[] lentFrom = null;
            if (bp == null)
            {
                List<BlueprintItem> all = BotswitchesItemsByGuid();
                DlcType dlc = DlcType.None;
                foreach (DlcType t in Enum.GetValues(typeof(DlcType)))
                {
                    DlcRoot.DlcData d = t == DlcType.None ? null : BlueprintRoot.Instance.DlcSettings.Get(t);
                    if (d != null && d != DlcRoot.DlcData.None) { dlc = t; break; }
                }
                if (all.Count < 2 || dlc == DlcType.None) return "skip: no item with a DLC restriction in the game's data, and none could be lent one (items " + all.Count + ", DLC " + dlc + ")";
                bp = all[0];
                restriction = UnityEngine.ScriptableObject.CreateInstance<ItemDlcRestriction>();
                restriction.Dlc = dlc; restriction.ChangeTo = all[1];
                lentFrom = bp.ComponentsArray;
                var with = new List<BlueprintComponent>(lentFrom); with.Add(restriction);
                bp.ComponentsArray = with.ToArray();
            }
            try { return BotswitchesDlcItemAdd(w, bp, restriction) + (lentFrom != null ? " (restriction lent for this call: the game's data has none)" : ""); }
            finally { if (lentFrom != null) bp.ComponentsArray = lentFrom; }
        }

        string BotswitchesDlcItemAdd(string[] w, BlueprintItem bp, ItemDlcRestriction restriction)
        {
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
            picker.FindOwner();
            UnitEntityData target = picker.Owner;
            if (target == null) return "skip: this area has no health trigger with a living owner listening (" + picker.Seen + " trigger(s) here, none with a living unit of its blueprint; needs a save in an area that has one, or a spawn of its unit)";
            int amount = 1;
            string note = "";
            int crossPct = -1;
            bool half = w.Length < 2 || w[1] == "half";
            if (half) amount = Math.Max(1, target.HPLeft / 2);
            else if (w[1] == "cross")
            {
                // src/Healthcross.cs: the least damage that crosses the highest threshold this unit is still at or above
                int crossed; string why;
                amount = Healthcross.CrossAmount(target.HPLeft, target.MaxHP, picker.Percentages, out crossed, out why);
                if (amount < 1) return "fail: healthtrig-hit cross on " + target.CharacterName + ": " + why;
                note = ", crossing " + crossed + " %"; crossPct = crossed;
            }
            else if (!int.TryParse(w[1], out amount) || amount < 1 || amount > 100000) return "fail: healthtrig-hit [n|half|cross]";
            if (w.Length > 1 && w[1] == "cross")
            {
                // PC job 2026-12-16-r15-rerun healthtrig: the unit took 35 of 52 and stayed over 80 %; hit again until it crosses
                // (src/Healthcross.cs NextAsk), and fail when it never does.
                int pct = crossPct;
                int askedAll = 0, dealtAll = 0, hits = 0, ask = amount;
                while (hits < Healthcross.MaxHits && ask > 0)
                {
                    int before = target.HPLeft;
                    HealthHitOnce(target, ask);
                    int dealt = Math.Max(0, before - target.HPLeft);
                    hits++; askedAll += ask; dealtAll += dealt;
                    if (target.HPLeft < Healthcross.Threshold(pct, target.MaxHP) || target.Descriptor.State.IsDead) break;
                    int c2; string why2;
                    int need = Healthcross.CrossAmount(target.HPLeft, target.MaxHP, new[] { pct }, out c2, out why2);
                    ask = Healthcross.NextAsk(need, ask, dealt);   // what landed: the hit points it took (HPLeft before - after)
                }
                bool crossedNow = target.HPLeft < Healthcross.Threshold(pct, target.MaxHP);
                return Healthcross.HitAnswer(target.CharacterName, askedAll, dealtAll, hits, crossedNow, pct, target.HPLeft, target.MaxHP)
                    + " (a " + picker.Kind + " at " + string.Join("/", picker.Percentages.Select(p => p.ToString()).ToArray()) + " % listens on it)";
            }
            HealthHitOnce(target, amount);
            return "ok: " + amount + " damage to " + target.CharacterName + note + " (a " + picker.Kind + " at " + string.Join("/", picker.Percentages.Select(p => p.ToString()).ToArray()) + " % listens on it); hit points left " + target.HPLeft + " of " + target.MaxHP;
        }

        /// <summary>One hit of Direct damage from the unit on itself, as before (RuleDealDamage through Rulebook.Trigger).</summary>
        static RuleDealDamage HealthHitOnce(UnitEntityData target, int amount)
        {
            var description = new DamageDescription { TypeDescription = new DamageTypeDescription { Type = DamageType.Direct }, Dice = new DiceFormula(0, DiceType.Zero), Bonus = amount };
            var rule = new RuleDealDamage(target, target, new DamageBundle(description.CreateDamage()));
            Rulebook.Trigger(rule);
            return rule;
        }

        /// <summary>
        /// Finds a unit-health trigger among the IDamageHandler subscribers and a living unit it listens to (a class of its own:
        /// no game type in GameBridge's fields). PC run 2026-12-16 hollow68: the old picker asked GetSubscribingUnit(), which is
        /// null for these area components [IL 2.1.7b], so it never found one. UnitHealthTrigger.Unit (BlueprintUnit) names the
        /// blueprint [IL]; EvaluatedUnitHealthTrigger.Unit is a UnitEvaluator (GetValue(), may throw outside its context).
        /// </summary>
        sealed class BotswitchesTriggerPicker
        {
            public UnitEntityData Owner;
            public string Kind = "";
            public int Seen;
            public readonly List<int> Percentages = new List<int>();
            readonly List<GameLogicComponent> _found = new List<GameLogicComponent>();

            public void Look(IDamageHandler h)
            {
                GameLogicComponent c = h as GameLogicComponent;
                if (c != null && (c is UnitHealthTrigger || c is EvaluatedUnitHealthTrigger)) { _found.Add(c); Seen++; }
            }

            public void FindOwner()
            {
                foreach (GameLogicComponent c in _found)
                {
                    try
                    {
                        UnitEntityData u = null;
                        var plain = c as UnitHealthTrigger;
                        if (plain != null && plain.Unit != null)
                        {
                            foreach (UnitEntityData x in Game.Instance.State.Units)
                                if (x != null && x.IsInGame && x.Blueprint == plain.Unit && !x.Descriptor.State.IsDead && x.HPLeft > 1) { u = x; break; }
                        }
                        var evaluated = c as EvaluatedUnitHealthTrigger;
                        if (evaluated != null && evaluated.Unit != null) u = evaluated.Unit.GetValue();
                        if (u == null || !u.IsInGame || u.Descriptor.State.IsDead || u.HPLeft <= 1) continue;
                        if (Owner == null) { Owner = u; Kind = plain != null ? "UnitHealthTrigger" : "EvaluatedUnitHealthTrigger"; }
                        if (u == Owner) Percentages.Add(plain != null ? plain.Percentage : evaluated.Percentage);
                    }
                    catch (Exception) { }   // an evaluator that cannot run here (no context) is passed over
                }
            }
        }
#else
        string BotswitchesAction(string[] w, Session session) { return null; }
#endif
    }
}
