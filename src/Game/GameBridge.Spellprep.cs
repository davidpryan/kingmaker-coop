using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.Utility;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "spellprep" part (issue #198, step 1 of #15; switch "spellprep"). Game-facing code lives
    // in src/Game/ and src/Main.cs; the table text (PrepTable, SlotAddr, CustomList, SlotList) and the quiet-period
    // timer (PrepDebounce) are in the game-free src/Spelltag.cs.
    //
    // What a player prepares in the spellbook window (memorize, forget, drag to another slot, write or remove a
    // metamagic spell) is no unit order: the window calls the Spellbook directly, so it stayed on that player's copy.
    // Step 1 is REPORT ONLY:
    // - Joined copy (postfixes on Spellbook.Memorize / ForgetMemorized / SwapSlots / AddCustomSpell /
    //   RemoveCustomSpell): for a book of one of this player's own characters, and not while the host's changes are
    //   being applied, the book is marked. One second after the last change the book's WHOLE prepared table goes to
    //   the host: "spellprep.book" {unit, book, prep, linked, custom, seq}. The table is read from the real party
    //   member at that moment (not from the hooked object), so a preview character of the level-up window can at
    //   worst cause one identical table. Whole tables are idempotent: the game's own callers of Memorize (level-up,
    //   recruiting) that run on every copy cost one message and no difference.
    // - Host: only from the character's owner; compares with its own table (PrepTable.Diff), logs one line, and
    //   answers that player with "spellprep.seen" {unit, book, differ, first, seq}. Nothing in its game changes.
    //
    // Game members used (2.1.7b, member lists, real parameter names and IL):
    //   Spellbook.Memorize(AbilityData data, SpellSlot slot) : bool (fills the slot, Available = false),
    //   ForgetMemorized(SpellSlot spell), SwapSlots(SpellSlot s1, SpellSlot s2), AddCustomSpell(AbilityData abilityData),
    //   RemoveCustomSpell(AbilityData abilityData), PosibleMemorize(AbilityData data, SpellSlot slot),
    //   GetMemorizedSpellSlots(int) (the level's whole slot list, empty slots included), GetCustomSpells(int),
    //   GetKnownSpells(int), Owner (UnitDescriptor, public field), Blueprint; UnitDescriptor.Unit;
    //   SpellSlot public fields SpellLevel, Type, Index (unique per level and type), Spell, Available; IsMainSlot.
    // Nothing here has run in the game.
    public partial class GameBridge
    {
#if !COOP_STUBS
        readonly PrepDebounce _spellprepDirty = new PrepDebounce();
        readonly Dictionary<string, int> _spellprepSeq = new Dictionary<string, int>();   // key -> seq of the newest table sent
        int _spellprepSent, _spellprepSeen, _spellprepCompared;
        int _spellprepLastDiffer = -1;        // joined copy: the newest "differ" the host answered (-1: none yet)
        string _spellprepLastAnswer = "";     // joined copy: the newest answer, for the bot

        static bool SpellprepOn { get { return FeatureSwitches.On(FeatureSwitches.SpellPrep); } }

        static string SpellprepKey(string unitId, string bookGuid) { return unitId + "|" + bookGuid; }

        /// <summary>Hook (postfix on the five Spellbook methods): this copy changed what a spellbook has prepared or written.</summary>
        public void OnSpellbookChanged(Spellbook book)
        {
            if (ApplyingRemote || book == null || book.Blueprint == null || book.Owner == null || !SpellprepOn || !IsWelcomedClient) return;
            UnitEntityData unit = book.Owner.Unit;
            if (unit == null) return;
            string id = HostId(unit);
            if (string.IsNullOrEmpty(id) || Session.OwnerOf(id) != Session.LocalId) return;   // another player's character: the host does not take it from us
            _spellprepDirty.Touch(SpellprepKey(id, book.Blueprint.AssetGuid), Time.realtimeSinceStartup);
        }

        static Spellbook SpellprepBook(UnitEntityData unit, string bookGuid)
        {
            if (unit == null) return null;
            foreach (Spellbook b in unit.Descriptor.Spellbooks)
                if (b != null && b.Blueprint != null && b.Blueprint.AssetGuid == bookGuid) return b;
            return null;
        }

        /// <summary>The book's slots by address. <paramref name="linked"/> gets the second slots of two-slot spells; <paramref name="slots"/> (may be null) the game's objects.</summary>
        static Dictionary<SlotAddr, SpellRef> SpellprepTable(Spellbook book, List<SlotAddr> linked, Dictionary<SlotAddr, SpellSlot> slots)
        {
            var table = new Dictionary<SlotAddr, SpellRef>();
            if (book == null || book.Blueprint == null || book.Blueprint.Spontaneous) return table;
            for (int level = 0; level < SpellcastLevels; level++)
            {
                IEnumerable<SpellSlot> list = null;
                try { list = book.GetMemorizedSpellSlots(level); } catch (Exception) { }
                if (list == null) continue;
                foreach (SpellSlot slot in list)
                {
                    if (slot == null) continue;
                    var addr = new SlotAddr(slot.SpellLevel, (int)slot.Type, slot.Index);
                    if (table.ContainsKey(addr)) continue;   // not expected: Index is unique per level and type
                    table[addr] = slot.Spell != null && slot.Spell.Blueprint != null ? SpellcastRef(slot.Spell) : null;
                    if (slots != null) slots[addr] = slot;
                    if (linked != null && slot.Spell != null && !slot.IsMainSlot) linked.Add(addr);
                }
            }
            return table;
        }

        static string SpellprepCustom(Spellbook book)
        {
            var list = new List<KeyValuePair<int, SpellRef>>();
            for (int level = 0; level < SpellcastLevels; level++)
            {
                IEnumerable<AbilityData> customs = null;
                try { customs = book.GetCustomSpells(level); } catch (Exception) { }
                if (customs == null) continue;
                foreach (AbilityData custom in customs)
                    if (custom != null && custom.Blueprint != null) list.Add(new KeyValuePair<int, SpellRef>(level, SpellcastRef(custom)));
            }
            return CustomList.Encode(list);
        }

        /// <summary>Every frame: sends the tables of the books that have been quiet for a second.</summary>
        void SpellprepTick(Session session)
        {
            if (_spellprepDirty.Count == 0) return;
            if (!IsWelcomedClient || !SpellprepOn) { _spellprepDirty.Clear(); return; }
            List<string> due = _spellprepDirty.Due(Time.realtimeSinceStartup);
            if (due.Count == 0) return;
            if (!InGame) return;   // loading: the save that arrives carries the host's preparation
            foreach (string key in due)
            {
                int bar = key.IndexOf('|');
                string unitId = key.Substring(0, bar), bookGuid = key.Substring(bar + 1);
                UnitEntityData unit = FindUnit(unitId);
                Spellbook book = SpellprepBook(unit, bookGuid);
                if (book == null || session.OwnerOf(unitId) != session.LocalId) continue;
                var linked = new List<SlotAddr>();
                Dictionary<SlotAddr, SpellRef> table = SpellprepTable(book, linked, null);
                int seq; _spellprepSeq.TryGetValue(key, out seq); _spellprepSeq[key] = ++seq;
                session.SendGame("spellprep.book", new Dictionary<string, string> { { "unit", unitId }, { "book", bookGuid }, { "prep", PrepTable.Encode(table) },
                    { "linked", SlotList.Encode(linked) }, { "custom", SpellprepCustom(book) }, { "seq", seq.ToString(System.Globalization.CultureInfo.InvariantCulture) } });
                if (_spellprepSent++ == 0)
                    Log("Co-op: spellprep: what you prepare for your own characters is sent to the host (first: " + unit.CharacterName + " " + book.Blueprint.name + ", " + table.Count + " slot(s), " + table.Count(kv => kv.Value != null) + " filled)");
            }
        }

        bool SpellprepMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic == "spellprep.book") { if (Session.Mode == SessionMode.Host) SpellprepFromPlayer(v, fromPlayer); return true; }
            if (topic == "spellprep.seen") { if (Session.Mode == SessionMode.Client) SpellprepAnswered(v); return true; }
            return false;
        }

        /// <summary>Host: a player's prepared table for one book. Step 1: compared and logged, nothing changed.</summary>
        void SpellprepFromPlayer(Dictionary<string, string> v, int fromPlayer)
        {
            if (!SpellprepOn) return;
            string unitId = Value(v, "unit"), bookGuid = Value(v, "book");
            if (Session.OwnerOf(unitId) != fromPlayer) { Once("spellprep-owner-" + unitId + "-" + fromPlayer, "Co-op: spellprep: a prepared table for " + unitId + " from player " + fromPlayer + " was not looked at: not that player's character"); return; }
            if (!InGame) return;
            UnitEntityData unit = FindUnit(unitId);
            Spellbook book = SpellprepBook(unit, bookGuid);
            Dictionary<SlotAddr, SpellRef> theirs = PrepTable.Parse(Value(v, "prep"));
            if (book == null || theirs == null) { Once("spellprep-unread-" + unitId, "Co-op: spellprep: a prepared table from player " + fromPlayer + " could not be compared (" + (theirs == null ? "the table could not be read" : "no such character or spellbook on the host") + ")"); return; }
            Dictionary<SlotAddr, SpellRef> mine = SpellprepTable(book, null, null);
            List<SlotAddr> differ = PrepTable.Diff(mine, theirs);
            string first = "";
            if (differ.Count > 0)
            {
                SpellRef h, p; mine.TryGetValue(differ[0], out h); theirs.TryGetValue(differ[0], out p);
                first = differ[0].Encode() + " host=" + (mine.ContainsKey(differ[0]) ? SpellRef.EncodeOrNone(h) : "no slot") + " player=" + (theirs.ContainsKey(differ[0]) ? SpellRef.EncodeOrNone(p) : "no slot");
            }
            _spellprepCompared++;
            if (_spellprepCompared == 1) Log("Co-op: spellprep: first prepared table from a player: " + unit.CharacterName + " " + book.Blueprint.name + ", the host has " + mine.Count + " slot(s), " + mine.Count(kv => kv.Value != null) + " filled; the player " + theirs.Count + " slot(s)");
            SpellprepSay("spellprep-differ-" + unitId, 5f, "Co-op: spellprep: " + unit.CharacterName + " " + book.Blueprint.name + ": " + differ.Count + " slot(s) differ" + (differ.Count > 0 ? " (first: " + first + ")" : "") + " (report only)");
            Session.SendGameTo(fromPlayer, "spellprep.seen", new Dictionary<string, string> { { "unit", unitId }, { "book", bookGuid },
                { "differ", differ.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) }, { "first", first }, { "seq", Value(v, "seq") } });
        }

        /// <summary>Joined copy: the host compared a table this copy sent.</summary>
        void SpellprepAnswered(Dictionary<string, string> v)
        {
            int differ;
            if (!int.TryParse(Value(v, "differ"), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out differ)) return;
            _spellprepSeen++;
            _spellprepLastDiffer = differ;
            _spellprepLastAnswer = differ + " slot(s) differ on the host" + (Value(v, "first") != "" ? " (first: " + Value(v, "first") + ")" : "");
            if (differ > 0) SpellprepSay("spellprep-seen-" + Value(v, "unit"), 5f, "Co-op: spellprep: the host's copy of " + Value(v, "unit") + " has another preparation: " + _spellprepLastAnswer + " (report only: the host's is what counts until it applies yours)");
        }

        readonly Dictionary<string, float> _spellprepSaidAt = new Dictionary<string, float>();
        /// <summary>One line per key at most every <paramref name="seconds"/>.</summary>
        void SpellprepSay(string key, float seconds, string text)
        {
            float now = Time.realtimeSinceStartup, at;
            if (_spellprepSaidAt.TryGetValue(key, out at) && now - at < seconds && now >= at) return;
            if (_spellprepSaidAt.Count > 200) _spellprepSaidAt.Clear();
            _spellprepSaidAt[key] = now;
            Log(text);
        }

        string _spellprepBotBook; SlotAddr _spellprepBotAddr;   // the bot's last memorize

        static string SpellprepPrint(Spellbook book)
        {
            return book.Blueprint.name + ":" + PrepTable.Encode(SpellprepTable(book, null, null));
        }

        /// <summary>
        /// Test-bot actions (in a game):
        ///   prep-need &lt;member&gt;                 ok when the member has a spellbook that prepares spells (and, on a joined
        ///                                      copy, is this player's own); else "skip: ..." (a bard or sorcerer has none)
        ///   memorize &lt;member&gt; &lt;name part&gt;     prepares a known spell whose name has the part in the first free slot that
        ///                                      takes it, with the game's own Memorize, as the spellbook window does
        ///   forget &lt;member&gt; &lt;name part&gt;       empties the first slot holding such a spell (ForgetMemorized)
        ///   prep-print &lt;member&gt;                ok: prep &lt;hash&gt; | per book, the prepared table (for "expect-same prep")
        ///   prep-diff &lt;n&gt;                      joined copy: ok when the host's newest answer said n slots differ
        /// </summary>
        string SpellprepBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "prep-need" && w[0] != "memorize" && w[0] != "forget" && w[0] != "prep-print" && w[0] != "prep-diff")) return null;
            if (!InGame) return "fail: not in a game";
            if (w[0] == "prep-diff")
            {
                int want;
                if (w.Length < 2 || !int.TryParse(w[1], out want)) return "fail: prep-diff needs the number of differing slots to expect";
                if (_spellprepLastDiffer < 0) return "fail: the host has not answered a prepared table yet (" + _spellprepSent + " sent)";
                return (_spellprepLastDiffer == want ? "ok: " : "fail: expected " + want + ", but ") + _spellprepLastAnswer + " (" + _spellprepSent + " sent, " + _spellprepSeen + " answered)";
            }
            if (w.Length < 2) return "fail: " + w[0] + " needs a party member";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member " + w[1];
            var books = new List<Spellbook>();
            foreach (Spellbook b in unit.Descriptor.Spellbooks)
                if (b != null && b.Blueprint != null && !b.Blueprint.Spontaneous) books.Add(b);
            if (w[0] == "prep-print")
            {
                var texts = new List<string>();
                foreach (Spellbook b in books) texts.Add(SpellprepPrint(b));
                texts.Sort(string.CompareOrdinal);
                return "ok: prep " + Castprint.Hash(texts) + " | " + unit.CharacterName + ": " + (texts.Count > 0 ? string.Join("; ", texts.ToArray()) : "no spellbook that prepares spells");
            }
            if (books.Count == 0) return "skip: " + unit.CharacterName + " has no spellbook that prepares spells (a bard or sorcerer casts without preparing)";
            bool joined = session != null && session.Mode == SessionMode.Client;
            if (w[0] == "prep-need")
            {
                if (joined && session.OwnerOf(HostId(unit)) != session.LocalId) return "skip: " + unit.CharacterName + " is not controlled by this player (only a player's own characters are sent)";
                return "ok: " + unit.CharacterName + " prepares spells (" + books[0].Blueprint.name + ", " + SpellprepTable(books[0], null, null).Count + " slot(s))";
            }
            string part = w.Length > 2 ? w[2] : "";
            foreach (Spellbook book in books)
            {
                var slots = new Dictionary<SlotAddr, SpellSlot>();
                SpellprepTable(book, null, slots);
                var addrs = new List<SlotAddr>(slots.Keys);
                addrs.Sort();
                if (w[0] == "forget")
                {
                    // the slot this bot's last memorize filled comes first, so memorize + forget is a round trip
                    if (_spellprepBotBook == book.Blueprint.AssetGuid && addrs.Remove(_spellprepBotAddr)) addrs.Insert(0, _spellprepBotAddr);
                    foreach (SlotAddr a in addrs)
                    {
                        SpellSlot slot = slots[a];
                        if (slot.Spell == null || slot.Spell.Blueprint == null || slot.Spell.Blueprint.name.IndexOf(part, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        string name = slot.Spell.Blueprint.name;
                        book.ForgetMemorized(slot);
                        return "ok: " + unit.CharacterName + " forgot " + name + " in slot " + a.Encode() + (joined ? "; the table goes to the host in a second" : "");
                    }
                    continue;
                }
                for (int level = 0; level < SpellcastLevels; level++)
                    foreach (AbilityData known in book.GetKnownSpells(level))
                    {
                        if (known == null || known.Blueprint == null || known.Blueprint.name.IndexOf(part, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        foreach (SlotAddr a in addrs)
                        {
                            SpellSlot slot = slots[a];
                            if (a.Level != level || slot.Spell != null) continue;
                            var data = new AbilityData(known.Blueprint, book);
                            if (!book.PosibleMemorize(data, slot) || !book.Memorize(data, slot)) continue;
                            _spellprepBotBook = book.Blueprint.AssetGuid; _spellprepBotAddr = a;
                            return "ok: " + unit.CharacterName + " prepared " + known.Blueprint.name + " in slot " + a.Encode() + (joined ? "; the table goes to the host in a second" : "");
                        }
                    }
            }
            return "skip: " + unit.CharacterName + (w[0] == "forget" ? " has no prepared spell with a name like '" + part + "'" : " has no known spell with a name like '" + part + "' and a free slot of its level");
        }
#else
        void SpellprepTick(Session session) { }
        bool SpellprepMessage(string topic, Dictionary<string, string> v, int fromPlayer) { return false; }
        string SpellprepBotAction(string[] w, Session session) { return null; }
#endif
    }
}
