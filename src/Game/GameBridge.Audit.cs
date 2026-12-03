using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
#if !COOP_STUBS
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.UnitLogic.Class.LevelUp;
#endif
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;
using Kingmaker.View.MapObjects;
using KingmakerCoop.Net;
using UnityEngine;
using UnityModManagerNet;
#if !COOP_STUBS
using Kingmaker.AreaLogic.Cutscenes;
using Kingmaker.Controllers.Rest;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using CultureInfo = System.Globalization.CultureInfo;
using NumberStyles = System.Globalization.NumberStyles;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "audit" part (see the region comments). Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
        #region audit
        // ================================================================ state check audit
        //
        // Each digest key compares only what a live correction can make equal. What no correction can reach is
        // either substituted by the host's own value (a host unit this copy does not have; a buff the game refuses
        // here) and named in an "info." key, or sent as an "info." key outright. Session never counts "info." keys
        // as differences: they are logged once with both values and never fail a check or ask for a save.

        List<UnitSnapshot> _auditHostUnits;
        string _auditHostArea = "";
        float _auditHostUnitsAt = -1000f;
        const float AuditSnapshotMaxAge = 10f;

        /// <summary>Client, from ApplySnapshot: the host's units as the latest correction listed them.</summary>
        void AuditNoteHostUnits(List<UnitSnapshot> units)
        {
            _auditHostUnits = units;
            _auditHostArea = AreaId;
            _auditHostUnitsAt = Time.realtimeSinceStartup;
        }

        /// <summary>The host's units from a recent correction in this area, on a joined client; else null.</summary>
        List<UnitSnapshot> AuditHostUnits()
        {
            if (Session == null || !Session.HostDecidesOutcomes || _auditHostUnits == null) return null;
            if (_auditHostArea != AreaId || Time.realtimeSinceStartup - _auditHostUnitsAt > AuditSnapshotMaxAge) return null;
            return _auditHostUnits;
        }

        UnitEntityData AuditLocalFor(string hostId, Dictionary<string, UnitEntityData> byId)
        {
            UnitEntityData unit;
            if (_aliasToLocal.TryGetValue(hostId, out unit)) return unit;
            return byId.TryGetValue(hostId, out unit) ? unit : null;
        }

        /// <summary>
        /// units.dead, units.inCombat, units.combatDamage. On a client they count the host's units only: a unit
        /// this copy also has counts with this copy's state (the corrections make it equal); a unit only the host
        /// has counts with the host's state (nothing here can be corrected); a unit only this copy has is left out.
        /// Damage rather than hit points left: the correction copies Damage, while maximum hit points follow
        /// buffs and levels on each copy. Unit totals and the one-sided counts are info.* (report only).
        /// </summary>
        void AuditUnitKeys(Dictionary<string, string> d)
        {
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            int inGame = 0, dead = 0, combat = 0;
            long damage = 0;
            var byId = new Dictionary<string, UnitEntityData>();
            foreach (UnitEntityData unit in Game.Instance.State.Units)
            {
                if (unit == null || !unit.IsInGame) continue;
                inGame++;
                byId[unit.UniqueId] = unit;
            }
            List<UnitSnapshot> host = AuditHostUnits();
            if (host == null)
            {
                foreach (UnitEntityData unit in byId.Values)
                {
                    if (unit.Descriptor.State.IsDead) dead++;
                    else if (unit.IsInCombat) { combat++; damage += unit.Damage; }
                }
            }
            else
            {
                int onlyHost = 0;
                var oneSided = new List<OnesidedUnit>();   // #194
                var matched = new HashSet<UnitEntityData>();
                foreach (UnitSnapshot s in host)
                {
                    UnitEntityData unit = AuditLocalFor(s.UnitId, byId);
                    if (unit != null && unit.IsInGame && matched.Add(unit))
                    {
                        if (unit.Descriptor.State.IsDead) dead++;
                        else if (unit.IsInCombat) { combat++; damage += unit.Damage; }
                    }
                    else
                    {
                        onlyHost++;
                        if (!s.Dead) oneSided.Add(OnesidedHostUnit(s));
                        if (s.Dead) dead++;
                        else if (s.InCombat) { combat++; damage += s.Damage; }
                    }
                }
                d["info.units.onlyHost"] = onlyHost.ToString(invariant);
                d["info.units.onlyHere"] = (byId.Count - matched.Count).ToString(invariant);
                OnesidedKeys(d, oneSided, byId, matched);
            }
            if (host == null) OnesidedNoPicture(d);
            d["info.units.inGame"] = inGame.ToString(invariant);
            d["units.dead"] = dead.ToString(invariant);
            d["units.inCombat"] = combat.ToString(invariant);
            d["units.combatDamage"] = damage.ToString(invariant);
        }

        /// <summary>
        /// party.&lt;who&gt;.*: keyed by blueprint name (not the shown name, which follows each copy's game language),
        /// with a part of the unit id when two members share a blueprint (mercenaries). For a dead member only
        /// "dead" and the level: corrections leave the dead where they lie and send no buffs for them.
        /// </summary>
        void AuditPartyKeys(Dictionary<string, string> d)
        {
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            List<UnitEntityData> party = Game.Instance.Player.ControllableCharacters.ToList();
            var named = new Dictionary<string, int>();
            foreach (UnitEntityData unit in party)
            {
                string n = AuditBlueprintName(unit);
                int c; named.TryGetValue(n, out c); named[n] = c + 1;
            }
            List<UnitSnapshot> host = AuditHostUnits();
            foreach (UnitEntityData unit in party)
            {
                string who = AuditBlueprintName(unit);
                if (named[who] > 1) who += "~" + (unit.UniqueId.Length > 8 ? unit.UniqueId.Substring(0, 8) : unit.UniqueId);
                string key = "party." + who + ".";
                bool dead = unit.Descriptor.State.IsDead;
                d[key + "dead"] = dead.ToString();
                d[key + "level"] = unit.Descriptor.Progression.CharacterLevel.ToString(invariant);
                d[key + "xp"] = unit.Descriptor.Progression.Experience.ToString(invariant);   // #432: report-only while "partyxp" is off
                d[key + "pos"] = dead ? "dead" : unit.Position.x.ToString("0.0", invariant) + "," + unit.Position.z.ToString("0.0", invariant);
                d[key + "damage"] = dead ? "dead" : unit.Damage.ToString(invariant);
                d["info." + key + "maxHp"] = unit.MaxHP.ToString(invariant);
#if !COOP_STUBS
                d[key + "door"] = DoorKey(unit);   // thread "door" (#220): the death's door mark; report-only while "deathdoor" is off
                d[key + "abil"] = AbilKey(unit);   // thread "abil" (#219): the six abilities' damage/drain; report-only while "statdamage" is off
#endif
                if (dead) d[key + "buffs"] = "dead";
                else if (!SyncBuffs) d[key + "buffs"] = "not copied";
                else
                {
                    var stuck = new List<string>();
                    List<string> kinds = AuditBuffKinds(unit, host, stuck);
                    d[key + "buffs"] = kinds.Count + (kinds.Count > 0 && kinds.Count <= 6 ? " (" + string.Join(",", kinds.ToArray()) + ")" : "");
                    if (stuck.Count > 0) d["info." + key + "buffsStuck"] = string.Join(",", stuck.ToArray());
                }
                var worn = new List<string>();
                int index = 0;
                foreach (ItemSlot slot in unit.Body.AllSlots)
                {
                    ItemEntity item = slot.MaybeItem;
                    if (item != null && item.Blueprint != null) worn.Add(index + "=" + item.Blueprint.name);
                    index++;
                }
                d[key + "equip"] = worn.Count == 0 ? "nothing" : string.Join(",", worn.ToArray());
            }
        }

        static string AuditBlueprintName(UnitEntityData unit)
        {
            return unit.Blueprint != null && !string.IsNullOrEmpty(unit.Blueprint.name) ? unit.Blueprint.name : "unit";
        }

        /// <summary>
        /// Distinct buff kinds by name, as MatchBuffs matches them. On a client, a buff MatchBuffs has given up on
        /// counts as the host has it: one the host has that the game will not keep here is counted as present,
        /// one the game puts back here after every removal is left out. Those are named in `stuck`.
        /// </summary>
        List<string> AuditBuffKinds(UnitEntityData unit, List<UnitSnapshot> host, List<string> stuck)
        {
            string hostId = HostId(unit);
            var kinds = new HashSet<string>();
            foreach (Buff buff in unit.Descriptor.Buffs.Enumerable)
            {
                if (buff == null || buff.Blueprint == null || SkipBuff(buff.Blueprint)) continue;
                if (host != null && AuditStuck(hostId + "|-" + buff.Blueprint.AssetGuid)) { stuck.Add("-" + buff.Blueprint.name); continue; }
                kinds.Add(buff.Blueprint.name);
            }
            if (host != null)
                foreach (UnitSnapshot s in host)
                {
                    if (s.UnitId != hostId || !s.HasBuffs) continue;
                    foreach (BuffSnapshot b in s.Buffs)
                    {
                        if (!AuditStuck(hostId + "|+" + b.Guid)) continue;
                        BlueprintBuff blueprint = ResourcesLibrary.TryGetBlueprint<BlueprintBuff>(b.Guid);
                        string name = blueprint != null ? blueprint.name : b.Guid;
                        if (kinds.Add(name)) stuck.Add("+" + name);
                    }
                    break;
                }
            var list = kinds.ToList();
            list.Sort(StringComparer.Ordinal);
            stuck.Sort(StringComparer.Ordinal);
            return list;
        }

        // ---- how often a buff correction is tried before it is left alone for a while
        class AuditTry { public int Count; public float Last; public float GaveUpAt = -1f; }
        readonly Dictionary<string, AuditTry> _auditTries = new Dictionary<string, AuditTry>();
        const int AuditMaxTries = 5;
        /// <summary>A correction that held this long counts as having worked: the next need starts a fresh count.</summary>
        const float AuditQuietReset = 30f;
        /// <summary>After giving up, try again this much later (the game may accept it by then).</summary>
        const float AuditRetryAfter = 120f;

        /// <summary>
        /// MatchBuffs: may this add or removal be tried now? False after five tries close together (the game
        /// removes or re-adds it at once); then it is left as it is, named in the state check, and tried again
        /// two minutes later. Before, the count of adds never went back down, so after five ordinary adds of
        /// the same buff on the same unit (an enemy's spell, which only the host casts) it was never copied again,
        /// and removals were tried every half second for ever.
        /// </summary>
        bool AuditMayTry(string key, string what)
        {
            float now = Time.realtimeSinceStartup;
            AuditTry t;
            if (!_auditTries.TryGetValue(key, out t)) _auditTries[key] = t = new AuditTry();
            if (t.GaveUpAt >= 0f)
            {
                if (now - t.GaveUpAt < AuditRetryAfter) return false;
                t.GaveUpAt = -1f; t.Count = 0;
            }
            if (now - t.Last > AuditQuietReset) t.Count = 0;
            t.Last = now;
            if (++t.Count <= AuditMaxTries) return true;
            t.GaveUpAt = now;
            Once("audit-stuck-" + key, "Co-op: " + what + " (" + AuditMaxTries + " tries); left as it is, shown as a note in the state check, tried again every " + AuditRetryAfter + " s");
            return false;
        }

        bool AuditStuck(string key)
        {
            AuditTry t;
            return _auditTries.TryGetValue(key, out t) && t.GaveUpAt >= 0f && Time.realtimeSinceStartup - t.GaveUpAt < AuditRetryAfter;
        }

        // ---- worn items the host does not have
        readonly Dictionary<string, float> _auditWornSince = new Dictionary<string, float>();
        readonly HashSet<string> _auditWornSeen = new HashSet<string>();
        const float AuditWornGraceSeconds = 10f;

        /// <summary>
        /// Client, from ApplyInventory: `excess` copies of this item are here beyond the host's count, and all of
        /// them are worn, so ApplyInventory cannot take them. Worn by someone else's character they are undone by
        /// the equipment sync; worn by this player's own character nothing else ever would (the owner's equipment
        /// is what the others copy, and they cannot equip an item they do not have), so items.* and party.*.equip
        /// would differ for ever. After ten seconds the item is taken off this player's character; ApplyInventory
        /// then removes the loose copy on its next tick.
        /// </summary>
        void AuditWornSurplus(string guid, int excess)
        {
            if (excess <= 0 || Session == null || !Session.HostDecidesOutcomes) return;
            _auditWornSeen.Add(guid);
            float now = Time.realtimeSinceStartup, since;
            if (!_auditWornSince.TryGetValue(guid, out since)) { _auditWornSince[guid] = now; return; }
            if (now - since < AuditWornGraceSeconds) return;
            foreach (ItemEntity item in Game.Instance.Player.Inventory.Items.ToList())
            {
                if (excess <= 0) break;
                if (item == null || item.Blueprint == null || item.Blueprint.AssetGuid != guid || item.HoldingSlot == null) continue;
                UnitEntityData wearer = item.Wielder != null ? item.Wielder.Unit : null;
                if (wearer == null || Session.OwnerOf(wearer.UniqueId) != Session.LocalId) continue;
                string name = item.Blueprint.name;
                try
                {
                    item.HoldingSlot.RemoveItem();
                    excess -= Math.Max(1, item.Count);
                    Log("Co-op: took " + name + " off " + wearer.CharacterName + ": the host has no such item (worn here only for " + (now - since).ToString("0") + " s)");
                }
                catch (Exception ex) { Once("audit-unwear-" + guid, "Co-op: could not take " + name + " off " + wearer.CharacterName + ": " + ex.Message); }
            }
            _auditWornSince[guid] = now;   // give the next ApplyInventory tick time to remove it before trying again
        }

        /// <summary>End of ApplyInventory: forget items that are no longer worn beyond the host's count.</summary>
        void AuditWornSurplusDone()
        {
            foreach (string guid in _auditWornSince.Keys.Where(g => !_auditWornSeen.Contains(g)).ToList()) _auditWornSince.Remove(guid);
            _auditWornSeen.Clear();
        }

        /// <summary>
        /// info.items.charges: charges left on items that spend charges (wands and the like). InventoryState counts
        /// items, not charges, and nothing copies charges, so this is report only: it shows a wand that drifted.
        /// </summary>
        void AuditItemKeys(Dictionary<string, string> d)
        {
#if !COOP_STUBS
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            var per = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (ItemEntity item in Game.Instance.Player.Inventory.Items)
            {
                if (item == null || item.Blueprint == null || !item.IsSpendCharges) continue;
                int n; per.TryGetValue(item.Blueprint.AssetGuid, out n);
                per[item.Blueprint.AssetGuid] = n + item.Charges;
            }
            d["info.items.charges"] = per.Count + ":" + per.Values.Sum().ToString(invariant) + ":" + Fingerprint(per.Select(kv => kv.Key + "=" + kv.Value.ToString(invariant)));
#endif
        }

        /// <summary>
        /// story.kingdom as readable parts (turn, build points, unrest, ...) with fingerprints only for the long
        /// lists, so a difference says what differs. The kingdom's name is hashed (free text).
        /// </summary>
        static string AuditKingdomText(List<string> parts)
        {
            var plain = new List<string>();
            var leaders = new List<string>();
            foreach (string p in parts)
            {
                if (p.StartsWith("leader.", StringComparison.Ordinal)) leaders.Add(p);
                else if (p.StartsWith("name=", StringComparison.Ordinal)) plain.Add("name#" + Fingerprint(new[] { p }));
                else plain.Add(p);
            }
            leaders.Sort(StringComparer.Ordinal);
            plain.Add("leaders=" + leaders.Count + ":" + Fingerprint(leaders));
            return string.Join(";", plain.ToArray());
        }
        #endregion

    }
}
