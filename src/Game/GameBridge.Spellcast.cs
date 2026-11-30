using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.Utility;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    // Part of GameBridge: the "spellcast" part (issue #163, step 2 of #16; switch "spellcast"). Game-facing code lives
    // in src/Game/ and src/Main.cs; the text format and the choice among a book's spells are in the game-free
    // src/Spelltag.cs (SpellRef, the "spell:" cast tag, SpellPick).
    //
    // A relayed cast used to name only the spell's blueprint and its spellbook, and every replaying copy rebuilt a
    // plain copy of the known spell: a prepared Empowered spell was cast plain and another slot (or none) was spent.
    // - Sender (Describe, any copy that sends an order): a spellbook spell whose MetamagicData has a mask, a cost or
    //   a heighten level, and no ConvertedFrom, puts "spell:<book>:<mask>*<cost>*<heighten>:-" into
    //   CommandMsg.SpellbookGuid. Every other cast sends exactly what it sent before (SpellPick.CastField).
    // - Every copy that replays (FindAbility): a "spell:" tag is resolved by SpellFromRef: the prepared slot that is
    //   not spent and holds that spell with the same metamagic numbers (the slot's own AbilityData, so the game's
    //   Spellbook.SpendInternal, which compares by AbilityData.Equals, spends exactly that slot); else the custom
    //   spell with the same numbers (what a spontaneous book casts); else, without metamagic, the known spell.
    //   A cast from a prepared book needs the slot; without one the order is refused with a reason that says so.
    // - Switch off on the replaying copy: the tag's book is used as the bare guid was (the plain cast of before).
    // Variants and spontaneous conversion (ConvertedFrom) are step 3 of #16: such a cast is not tagged here.
    // A metamagic rod is a toggle (#14): its metamagic is added at rule time on the copy that has the buff and is
    // not expected on the order's spell (guessed, see #16).
    //
    // Game members used (2.1.7b, member lists and IL): AbilityData.MetamagicData (public get/set), ConvertedFrom,
    // Spellbook, Blueprint; MetamagicData.MetamagicMask / SpellLevelCost / HeightenLevel (public getters);
    // Spellbook.GetMemorizedSpellSlots(int spellLevel), GetCustomSpells(int spellLevel) (m_CustomSpells[level], filled
    // by AddCustomSpell at GetSpellLevel(AbilityData) = known level + SpellLevelCost), GetKnownSpells(int),
    // GetSpontaneousSlots(int), Blueprint.Spontaneous; SpellSlot public fields Spell, Available.
    // No hooks and no reflection lookups: nothing to add to the hook inventory. Nothing here has run in the game.
    public partial class GameBridge
    {
#if !COOP_STUBS
        const int SpellcastLevels = 10;   // spell levels 0-9, the size of the per-level arrays in Spellbook
        static string _spellcastWhy;      // why the last tagged cast was not found on this copy (null: found, or no tag)
        static int _spellcastTagged, _spellcastFound;

        static bool SpellcastOn { get { return FeatureSwitches.On(FeatureSwitches.SpellCast); } }

        static SpellRef SpellcastRef(AbilityData spell)
        {
            MetamagicData m = spell.MetamagicData;
            return new SpellRef(spell.Blueprint.AssetGuid, m == null ? 0 : (int)m.MetamagicMask, m == null ? 0 : m.SpellLevelCost, m == null ? 0 : m.HeightenLevel);
        }

        /// <summary>Describe: the spellbook field for this cast. <paramref name="plain"/> is what was sent before this part (the book's guid, or "").</summary>
        static string SpellcastField(AbilityData spell, string plain)
        {
            try
            {
                if (spell == null || spell.Spellbook == null || spell.Blueprint == null || string.IsNullOrEmpty(plain)) return plain;
                SpellRef r = SpellcastRef(spell);
                if (!r.HasMetamagic) return plain;
                string field = SpellPick.CastField(plain, r.Mask, r.Cost, r.Heighten, spell.ConvertedFrom != null, SpellcastOn);
                if (field != plain && _spellcastTagged++ == 0) Main.Bridge.Log("Co-op: spell casts with metamagic name their metamagic to the other copies (first: " + spell.Blueprint.name + " " + r.Mask + "*" + r.Cost + "*" + r.Heighten + ")");
                return field;
            }
            catch (Exception) { return plain; }
        }

        /// <summary>
        /// FindAbility: true when the field was a "spell:" tag and this part answered it (<paramref name="found"/>, or
        /// null with a reason kept for SpellcastRefusal). False for anything else; with the switch off a tag is
        /// replaced by its bare book guid, so the caller goes on as it did before this part.
        /// </summary>
        static bool SpellcastFind(UnitEntityData unit, string abilityGuid, ref string spellbookField, out AbilityData found)
        {
            found = null; _spellcastWhy = null;
            if (!Spelltag.IsSpellTag(spellbookField)) return false;
            CastTag tag;
            if (!Spelltag.TryParseCastTag(spellbookField, out tag)) { _spellcastWhy = "the cast's spell tag could not be read"; return true; }
            if (!SpellcastOn || tag.Book.Length == 0) { spellbookField = tag.Book; return false; }
            if (tag.From != null) { _spellcastWhy = "a converted spell or a variant is not carried to the host yet"; return true; }
            var want = new SpellRef(abilityGuid, tag.Mask, tag.Cost, tag.Heighten);
            Spellbook book = null;
            foreach (Spellbook b in unit.Descriptor.Spellbooks)
                if (b != null && b.Blueprint != null && b.Blueprint.AssetGuid == tag.Book) { book = b; break; }
            if (book == null) { _spellcastWhy = "that spellbook is not on the host's character"; return true; }
            string why;
            found = SpellFromRef(book, want, true, out why);
            if (found == null) _spellcastWhy = why;
            else if (_spellcastFound++ == 0) Main.Bridge.Log("Co-op: a relayed cast with metamagic was matched to this copy's own spell (first: " + unit.CharacterName + " " + found.Blueprint.name + " " + want.Mask + "*" + want.Cost + "*" + want.Heighten + ")");
            return true;
        }

        /// <summary>Execute: the refusal text for the tagged cast FindAbility just failed to find, or null (not a tagged cast).</summary>
        string SpellcastRefusal(UnitEntityData unit, string abilityGuid)
        {
            string why = _spellcastWhy;
            _spellcastWhy = null;
            if (why == null) return null;
            Once("spellcast-refused-" + why, "Co-op: spell cast: " + unit.CharacterName + "'s cast of " + abilityGuid + " with metamagic was not done on this copy: " + why + " (said once per reason)");
            return unit.CharacterName + " cannot cast that on the host: " + why;
        }

        /// <summary>
        /// The shared builder (#15 uses it too): this copy's own spell for a SpellRef. A prepared slot that is not
        /// spent, else a custom spell with the same metamagic, else (no metamagic) a fresh copy of the known spell;
        /// null when the book has none of them.
        /// </summary>
        static AbilityData SpellFromRef(Spellbook book, SpellRef r)
        {
            string why;
            return SpellFromRef(book, r, false, out why);
        }

        /// <summary>As above; <paramref name="forCast"/>: a metamagic spell of a book that prepares its spells must be in a ready slot.</summary>
        static AbilityData SpellFromRef(Spellbook book, SpellRef r, bool forCast, out string why)
        {
            why = null;
            if (book == null || book.Blueprint == null || r == null) { why = "no spellbook or spell named"; return null; }
            bool spontaneous = book.Blueprint.Spontaneous;
            var candidates = new List<SpellCandidate>(); var spells = new List<AbilityData>();
            for (int level = 0; level < SpellcastLevels; level++)
            {
                if (!spontaneous)
                {
                    IEnumerable<SpellSlot> slots = book.GetMemorizedSpellSlots(level);
                    if (slots != null)
                        foreach (SpellSlot slot in slots)
                        {
                            if (slot == null || slot.Spell == null || slot.Spell.Blueprint == null || slot.Spell.Blueprint.AssetGuid != r.Guid) continue;
                            candidates.Add(new SpellCandidate(SpellcastRef(slot.Spell), SpellPick.Slot, slot.Available)); spells.Add(slot.Spell);
                        }
                }
                IEnumerable<AbilityData> customs = null;
                try { customs = book.GetCustomSpells(level); } catch (Exception) { }
                if (customs != null)
                    foreach (AbilityData custom in customs)
                    {
                        if (custom == null || custom.Blueprint == null || custom.Blueprint.AssetGuid != r.Guid) continue;
                        candidates.Add(new SpellCandidate(SpellcastRef(custom), SpellPick.Custom)); spells.Add(custom);
                    }
                foreach (AbilityData known in book.GetKnownSpells(level))
                {
                    if (known == null || known.Blueprint == null || known.Blueprint.AssetGuid != r.Guid) continue;
                    candidates.Add(new SpellCandidate(new SpellRef(r.Guid), SpellPick.Known)); spells.Add(known);
                }
            }
            int index = SpellPick.Choose(candidates, r, forCast, spontaneous, out why);
            if (index < 0) return null;
            return candidates[index].Source == SpellPick.Known ? new AbilityData(spells[index].Blueprint, book) : spells[index];
        }

        /// <summary>One book's ready spells as a text that is the same on two copies in the same state.</summary>
        static string SpellcastSlotsText(Spellbook book)
        {
            var parts = new List<string>();
            if (book.Blueprint.Spontaneous)
            {
                for (int level = 1; level < SpellcastLevels; level++)
                {
                    int left = book.GetSpontaneousSlots(level);
                    if (left > 0) parts.Add("L" + level + "=" + left);
                }
                return book.Blueprint.name + ":left " + (parts.Count > 0 ? string.Join(",", parts.ToArray()) : "none");
            }
            for (int level = 0; level < SpellcastLevels; level++)
            {
                IEnumerable<SpellSlot> slots = book.GetMemorizedSpellSlots(level);
                if (slots == null) continue;
                foreach (SpellSlot slot in slots)
                    if (slot != null && slot.Available && slot.Spell != null && slot.Spell.Blueprint != null) parts.Add(level + "=" + SpellcastRef(slot.Spell).Encode());
            }
            parts.Sort(string.CompareOrdinal);
            return book.Blueprint.name + ":ready " + (parts.Count > 0 ? string.Join(",", parts.ToArray()) : "none");
        }

        /// <summary>
        /// Test-bot actions (in a game):
        ///   spell-slots &lt;member&gt;              ok: slots &lt;hash&gt; | per book, what is ready (for "expect-same slots")
        ///   cast-spell &lt;member&gt; &lt;name part&gt;   orders a spellbook spell whose name has the part, as a click would; of
        ///                                     the ready ones it prefers one with metamagic. "skip: ..." when the
        ///                                     member has no such spell ready or nobody to cast it on.
        /// </summary>
        string SpellcastBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "spell-slots" && w[0] != "cast-spell")) return null;
            if (!InGame) return "fail: not in a game";
            if (w.Length < 2) return "fail: " + w[0] + " needs a party member";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member " + w[1];
            if (w[0] == "spell-slots")
            {
                var texts = new List<string>();
                foreach (Spellbook book in unit.Descriptor.Spellbooks)
                    if (book != null && book.Blueprint != null) texts.Add(SpellcastSlotsText(book));
                texts.Sort(string.CompareOrdinal);
                return "ok: slots " + Castprint.Hash(texts) + " | " + unit.CharacterName + ": " + (texts.Count > 0 ? string.Join("; ", texts.ToArray()) : "no spellbook");
            }
            string part = w.Length > 2 ? w[2] : "";
            UnitEntityData enemy = Nearest(unit, u => !u.Descriptor.State.IsDead && unit.IsEnemy(u), 120f);
            AbilityData pick = null; UnitEntityData pickOn = null; bool seen = false;
            foreach (Spellbook book in unit.Descriptor.Spellbooks)
            {
                if (book == null || book.Blueprint == null) continue;
                var ready = new List<AbilityData>();
                for (int level = 0; level < SpellcastLevels; level++)
                {
                    IEnumerable<SpellSlot> slots = book.Blueprint.Spontaneous ? null : book.GetMemorizedSpellSlots(level);
                    if (slots != null) foreach (SpellSlot slot in slots) if (slot != null && slot.Available && slot.Spell != null) ready.Add(slot.Spell);
                    if (!book.Blueprint.Spontaneous) continue;
                    IEnumerable<AbilityData> customs = null;
                    try { customs = book.GetCustomSpells(level); } catch (Exception) { }
                    if (customs != null) foreach (AbilityData custom in customs) if (custom != null) ready.Add(custom);   // no lambda here: a cached delegate would put AbilityData into GameBridge's fields (tools/coretypes)
                    foreach (AbilityData known in book.GetKnownSpells(level)) if (known != null && known.Blueprint != null) ready.Add(new AbilityData(known.Blueprint, book));
                }
                foreach (AbilityData data in ready)
                {
                    if (data.Blueprint == null || data.Blueprint.name.IndexOf(part, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    seen = true;
                    if (!data.IsAvailableForCast) continue;
                    UnitEntityData on = data.Blueprint.CanTargetEnemies && enemy != null ? enemy : data.Blueprint.CanTargetSelf ? unit : null;
                    if (on == null) continue;
                    bool meta = SpellcastRef(data).HasMetamagic;
                    if (pick == null || (meta && !SpellcastRef(pick).HasMetamagic)) { pick = data; pickOn = on; }
                }
            }
            if (pick == null) return "skip: " + unit.CharacterName + (seen ? " has a spell like '" + part + "' but it is not ready, or there is nobody to cast it on" : " has no spellbook spell ready with a name like '" + part + "'");
            SpellRef r = SpellcastRef(pick);
            unit.Commands.Run(new UnitUseAbility(pick, new TargetWrapper(pickOn)));
            return "ok: " + unit.CharacterName + " ordered to cast " + pick.Blueprint.name + (r.HasMetamagic ? " with metamagic " + r.Mask + "*" + r.Cost + "*" + r.Heighten : " (plain: no metamagic version ready)") + " on " + pickOn.CharacterName
                + (session != null && session.Mode == SessionMode.Client ? "; sent to the host" : "");
        }
#else
        string SpellcastRefusal(UnitEntityData unit, string abilityGuid) { return null; }
        string SpellcastBotAction(string[] w, Session session) { return null; }
#endif
    }
}
