using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using KingmakerCoop.Net;
using UnityEngine;
#if !COOP_STUBS
using Kingmaker.Blueprints.Items.Components;
using Kingmaker.UnitLogic.Abilities.Blueprints;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "copyitem" part (issue #90, step 1 of #17; switch "copyitem"). Game-facing code lives in
    // src/Game/ and src/Main.cs; the "learned" list text is in the game-free src/Spelltag.cs (LearnedList).
    //
    // Copying a scroll into a spellbook, or learning a cooking recipe, is CopyItem.Copy(ItemEntity item,
    // UnitEntityData unit) (public, not virtual: one hook covers CopyScroll and CopyRecipe). It is no unit order, so
    // it stayed on the copy that clicked: the spell was lost with the host's next save and the scroll came back.
    // - Joined player (prefix on CopyItem.Copy): for an item of the party's inventory and, where the copy needs a
    //   character, one of this player's own, "item.copy" {unit, item} goes to the host and the game's own copy is
    //   skipped here. Nothing changes on this copy until the host answers.
    // - Host (ApplyItemCopy): from the character's owner only; the first item of that blueprint in the party's
    //   inventory; the game's own CanCopy, then Copy (which also decides whether the scroll is used up: CopyScroll's
    //   RemoveItem can roll for it). The spells the character's books gained are sent to everyone as "item.copied"
    //   {player, unit, item, ok, reason, learned}.
    // - Every joined copy: adds the learned spells to the same books with Spellbook.AddKnown(level, spell, false).
    //   The scroll leaves through the belongings sync; a learned recipe is the host's (cooking is on the host) and
    //   reaches this copy with the host's next save. The asking player gets a line on screen when the host refused.
    // Off (either side): the joined copy copies for itself as before; a host that has it off answers with a refusal.
    //
    // Game members used (2.1.7b, member lists, parameter names and IL): CopyItem.Copy / CanCopy(ItemEntity item,
    // UnitEntityData unit) (public), CopyItem.NeedsUnit (public), BlueprintExtenstions.GetComponent<T>,
    // ItemEntity.Collection, Player.Inventory, Spellbook.GetKnownSpells(int), IsKnown(BlueprintAbility),
    // AddKnown(int spellLevel, BlueprintAbility spell, bool isCopy). Nothing here has run in the game.
    public partial class GameBridge
    {
#if !COOP_STUBS
        const int CopyitemLevels = 10;   // spell levels 0-9
        string _copyitemLastKey; float _copyitemLastAt;
        int _copyitemAsked, _copyitemDone, _copyitemRefused;

        static bool CopyitemOn { get { return FeatureSwitches.On(FeatureSwitches.CopyItem); } }

        /// <summary>
        /// Hook, prefix on CopyItem.Copy(ItemEntity item, UnitEntityData unit). False skips the game's own copy (the
        /// host does it); <paramref name="result"/> is then what the caller is told (true, as for a used-up scroll).
        /// </summary>
        public bool OnCopyItem(object component, ItemEntity item, UnitEntityData unit, out bool result)
        {
            result = true;
            if (ApplyingRemote || !CopyitemOn || !IsWelcomedClient || item == null || item.Blueprint == null) return true;
            if (!ReferenceEquals(item.Collection, Game.Instance.Player.Inventory)) return true;   // the game refuses it anyway
            string unitId = unit != null ? HostId(unit) : "";
            if (unit != null && Session.OwnerOf(unitId) != Session.LocalId) return true;   // another player's character: as before (not relayed)
            NoteBlocked(item);   // Harmony 2 runs every other prefix on a blocked call (#19): they can ask WasBlocked(item)
            string key = item.Blueprint.AssetGuid + "|" + unitId;
            float now = Time.realtimeSinceStartup;
            if (key == _copyitemLastKey && now - _copyitemLastAt < 2f) return false;   // a double click: asked once
            _copyitemLastKey = key; _copyitemLastAt = now;
            SendRequest("item.copy", "item.copy:" + key, "copying " + item.Blueprint.name, 20, new Dictionary<string, string> { { "unit", unitId }, { "item", item.Blueprint.AssetGuid } });   // #430 step 4: tracked
            _copyitemAsked++;
            Log("Co-op: copy: asked the host to copy " + item.Blueprint.name + (unit != null ? " for " + unit.CharacterName : "") + " (the host's game does it; the spell comes back from the host)");
            return false;
        }

        bool CopyitemMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic == "item.copy") { if (Session.Mode == SessionMode.Host) ApplyItemCopy(v, fromPlayer); return true; }
            if (topic == "item.copied") { if (Session.Mode == SessionMode.Client) CopyitemDone(v); return true; }
            return false;
        }

        void CopyitemAnswer(int player, string unitId, string itemGuid, bool ok, string reason, string learned)
        {
            if (!ok) { _copyitemRefused++; Once("copyitem-refused-" + reason, "Co-op: copy: a copy asked by player " + player + " was not done on the host: " + reason + " (said once per reason)"); }
            Session.SendGame("item.copied", new Dictionary<string, string> { { "player", player.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                { "unit", unitId }, { "item", itemGuid }, { "ok", ok ? "1" : "0" }, { "reason", reason ?? "" }, { "learned", learned ?? "" } });
        }

        static List<LearnedSpell> CopyitemKnown(UnitEntityData unit)
        {
            var known = new List<LearnedSpell>();
            if (unit == null) return known;
            foreach (Spellbook book in unit.Descriptor.Spellbooks)
            {
                if (book == null || book.Blueprint == null) continue;
                for (int level = 0; level < CopyitemLevels; level++)
                    foreach (AbilityData spell in book.GetKnownSpells(level))
                        if (spell != null && spell.Blueprint != null) known.Add(new LearnedSpell(book.Blueprint.AssetGuid, level, spell.Blueprint.AssetGuid));
            }
            return known;
        }

        /// <summary>Host: a player asked to copy a scroll or recipe from the party's inventory.</summary>
        void ApplyItemCopy(Dictionary<string, string> v, int fromPlayer)
        {
            string unitId = Value(v, "unit"), guid = Value(v, "item");
            if (!CopyitemOn) { CopyitemAnswer(fromPlayer, unitId, guid, false, "the host has copying on the host switched off", null); return; }
            if (!InGame) { CopyitemAnswer(fromPlayer, unitId, guid, false, "the host was saving or loading; try again", null); return; }
            UnitEntityData unit = null;
            if (unitId != "")
            {
                if (Session.OwnerOf(unitId) != fromPlayer) { CopyitemAnswer(fromPlayer, unitId, guid, false, "that character is not yours on the host (it may have just been handed over)", null); return; }   // #325: answered like the other refusals
                unit = FindUnit(unitId);
                if (unit == null) { CopyitemAnswer(fromPlayer, unitId, guid, false, "that character is not there on the host", null); return; }
            }
            ItemEntity found = null; CopyItem comp = null;
            foreach (ItemEntity item in Game.Instance.Player.Inventory.Items)
            {
                if (item == null || item.Blueprint == null || item.Blueprint.AssetGuid != guid) continue;
                comp = item.Blueprint.GetComponent<CopyItem>();
                if (comp != null) { found = item; break; }
            }
            if (found == null) { CopyitemAnswer(fromPlayer, unitId, guid, false, "the host's inventory has no such scroll or recipe", null); return; }
            if (unit == null && comp.NeedsUnit) { CopyitemAnswer(fromPlayer, unitId, guid, false, "no character was named for the copy", null); return; }
            if (!comp.CanCopy(found, unit)) { CopyitemAnswer(fromPlayer, unitId, guid, false, "it cannot be copied on the host (already known there, or not for this character)", null); return; }
            List<LearnedSpell> before = CopyitemKnown(unit);
            string name = found.Blueprint.name;
            ApplyingRemote = true;
            try { comp.Copy(found, unit); }
            catch (Exception ex) { CopyitemAnswer(fromPlayer, unitId, guid, false, "the host's game failed to copy it: " + ex.Message, null); return; }
            finally { ApplyingRemote = false; }
            List<LearnedSpell> learned = LearnedList.Added(before, CopyitemKnown(unit));
            _copyitemDone++;
            Log("Co-op: copy: copied " + name + " for player " + fromPlayer + (unit != null ? " (" + unit.CharacterName + ")" : "") + ": " + learned.Count + " spell(s) learned (" + _copyitemDone + " copies so far)");
            CopyitemAnswer(fromPlayer, unitId, guid, true, "", LearnedList.Encode(learned));
        }

        /// <summary>Joined copy: the host copied (or refused). Every joined copy learns the spells; the asker is told of a refusal.</summary>
        void CopyitemDone(Dictionary<string, string> v)
        {
            int player; int.TryParse(Value(v, "player"), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out player);
            bool mine = player == Session.LocalId;
            if (Value(v, "ok") != "1")
            {
                if (mine) { Log("Co-op: copy: the host did not copy " + Value(v, "item") + ": " + Value(v, "reason")); FeedbackShow("Co-op: not copied on the host - " + Value(v, "reason")); }
                return;
            }
            if (!InGame) return;   // the save that follows carries the host's spellbooks
            List<LearnedSpell> learned = LearnedList.Parse(Value(v, "learned"));
            if (learned == null) { Once("copyitem-bad-list", "Co-op: copy: the host's list of learned spells could not be read; the spell comes with the host's next save"); return; }
            UnitEntityData unit = Value(v, "unit") != "" ? FindUnit(Value(v, "unit")) : null;
            int added = 0;
            if (unit != null)
                foreach (LearnedSpell l in learned)
                {
                    BlueprintAbility spell = ResourcesLibrary.TryGetBlueprint<BlueprintAbility>(l.Spell);
                    if (spell == null) continue;
                    foreach (Spellbook book in unit.Descriptor.Spellbooks)
                    {
                        if (book == null || book.Blueprint == null || book.Blueprint.AssetGuid != l.Book || book.IsKnown(spell)) continue;
                        ApplyingRemote = true;
                        try { book.AddKnown(l.Level, spell, false); added++; }
                        catch (Exception ex) { Once("copyitem-add", "Co-op: copy: a spell the host learned could not be added here: " + ex.Message); }
                        finally { ApplyingRemote = false; }
                    }
                }
            if (mine || added > 0) Log("Co-op: copy: the host copied " + Value(v, "item") + (unit != null ? " for " + unit.CharacterName : "") + "; " + added + " spell(s) added here");
        }

        /// <summary>
        /// Test-bot actions (in a game):
        ///   copy-scroll &lt;member&gt; &lt;name part&gt;    copies the first scroll or recipe of the party's inventory whose name has
        ///                                      the part, as the inventory's "copy" does ("skip: ..." without one)
        ///   expect-known &lt;member&gt; &lt;spell part&gt;  ok when a spellbook of the member knows a spell with that name part
        ///   expect-count &lt;item part&gt; &lt;n&gt;        ok when the party's inventory holds n items with that name part
        /// </summary>
        string CopyitemBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "copy-scroll" && w[0] != "expect-known" && w[0] != "expect-count")) return null;
            if (!InGame) return "fail: not in a game";
            if (w.Length < 3) return "fail: " + w[0] + " needs two words after it";
            if (w[0] == "expect-count")
            {
                int want, have = 0;
                if (!int.TryParse(w[2], out want)) return "fail: expect-count needs a number";
                foreach (ItemEntity item in Game.Instance.Player.Inventory.Items)
                    if (item != null && item.Blueprint != null && item.Blueprint.name.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) >= 0) have += item.Count;
                return (have == want ? "ok: " : "fail: ") + have + " item(s) like '" + w[1] + "' in the inventory" + (have == want ? "" : ", expected " + want);
            }
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member " + w[1];
            if (w[0] == "expect-known")
            {
                foreach (Spellbook book in unit.Descriptor.Spellbooks)
                    for (int level = 0; book != null && level < CopyitemLevels; level++)
                        foreach (AbilityData spell in book.GetKnownSpells(level))
                            if (spell != null && spell.Blueprint != null && spell.Blueprint.name.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) >= 0)
                                return "ok: " + unit.CharacterName + " knows " + spell.Blueprint.name + " (level " + level + ")";
                return "fail: " + unit.CharacterName + " knows no spell like '" + w[2] + "'";
            }
            bool any = false;
            foreach (ItemEntity item in Game.Instance.Player.Inventory.Items)
            {
                if (item == null || item.Blueprint == null || item.Blueprint.name.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) < 0) continue;
                CopyItem comp = item.Blueprint.GetComponent<CopyItem>();
                if (comp == null) continue;
                any = true;
                if (!comp.CanCopy(item, unit)) continue;
                string name = item.Blueprint.name;
                bool returned = comp.Copy(item, unit);
                return "ok: " + unit.CharacterName + " copied " + name + " (returned " + returned + ")" + (session != null && session.Mode == SessionMode.Client ? "; asked the host (" + _copyitemAsked + " asked)" : "");
            }
            return "skip: " + (any ? unit.CharacterName + " cannot copy the item(s) like '" + w[2] + "' (already known, or not for this character)" : "no scroll or recipe like '" + w[2] + "' in the inventory");
        }
#else
        bool CopyitemMessage(string topic, Dictionary<string, string> v, int fromPlayer) { return false; }
        string CopyitemBotAction(string[] w, Session session) { return null; }
#endif
    }
}
