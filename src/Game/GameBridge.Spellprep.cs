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
    // Part of GameBridge: the "spellprep" part (issues #198, #199 and #223, steps 1 to 3 of #15; switches "spellprep" and
    // "spellprepfix"). Game-facing code lives in src/Game/ and src/Main.cs; the table text (PrepTable, SlotAddr,
    // CustomList, SlotList), the quiet-period timer (PrepDebounce), the steps that make one table match another and
    // the host's gate (PrepPlan) are in the game-free src/Spelltag.cs.
    //
    // What a player prepares in the spellbook window (memorize, forget, drag to another slot, write or remove a
    // metamagic spell) is no unit order: the window calls the Spellbook directly, so it stayed on that player's copy.
    // Step 1 (switch "spellprep") is report only:
    // - Joined copy (postfixes on Spellbook.Memorize / ForgetMemorized / SwapSlots / AddCustomSpell /
    //   RemoveCustomSpell): for a book of one of this player's own characters, and not while the host's changes are
    //   being applied, the book is marked. One second after the last change the book's WHOLE prepared table goes to
    //   the host: "spellprep.book" {unit, book, prep, linked, custom, seq}. The table is read from the real party
    //   member at that moment (not from the hooked object), so a preview character of the level-up window can at
    //   worst cause one identical table. Whole tables are idempotent: the game's own callers of Memorize (level-up,
    //   recruiting) that run on every copy cost one message and no difference.
    // - Host: only from the character's owner; compares with its own table (PrepTable.Diff), logs one line, and
    //   answers that player with "spellprep.seen" {unit, book, differ, first, seq}. Nothing in its game changes.
    // Step 2 (switch "spellprepfix"; with it off on the host everything stays as in step 1):
    // - Host: PrepPlan.Refusal decides (the sender must control the character; in a game; out of combat; a book
    //   that prepares spells). An identical table is answered and nothing is touched (PrepPlan.Make gives no step:
    //   memorizing again would spend a ready slot). Otherwise the steps are carried out with the game's own
    //   SwapSlots / ForgetMemorized / PosibleMemorize + Memorize under ApplyingRemote. The spell to memorize is the
    //   host book's own: the shared SpellFromRef (a custom spell with the same metamagic numbers, or the known
    //   spell), else a spell of the book's special lists (domain, school). A metamagic spell the host's book does
    //   not have written is skipped and counted (step 3 of #15 writes it). Slots only one copy has are not touched.
    //   Memorize leaves the slot not ready until the next rest, as it did on the player's copy.
    //   The host answers every copy with "spellprep.result" {player, unit, book, prep, linked, differ, applied,
    //   left, why, refused, seq}: its table after the steps.
    // - Joined copies (switch on there): make their book match the host's table the same way. The player who sent
    //   the table only when it has not changed the book again since (the newer table's answer is followed then).
    //   A refusal or a slot the host could not fill is said on that player's screen. After a refusal for combat or
    //   a save the same book is sent again every 10 s (5 minutes at most), so the fight's end brings it over.
    // Step 3 (same switch and the same gate as step 2; books that do not prepare, sorcerer and bard, included):
    // - Before the slots, the host makes the metamagic spells written in its book match the "custom" list the
    //   player sent (CustomPlan): RemoveCustomSpell for extras, AddCustomSpell for missing ones, built from a spell
    //   the HOST's book knows with a new MetamagicData (Add per mask bit, SpellLevelCost, HeightenLevel), and only
    //   when the host works out the same spell level. The result carries the host's list ("custom", "customdone",
    //   "customleft"); joined copies follow it when the result has one. The window's decoration of a written spell
    //   (colour, border) is not carried.
    //   Members (2.1.7b): MetamagicData() public ctor, Add(Metamagic) (ors the mask only), SpellLevelCost and
    //   HeightenLevel public setters; Spellbook.GetSpellLevel(AbilityData) = known level + SpellLevelCost;
    //   MetamagicHelper.DefaultCost(Metamagic) (the bot's write-metamagic).
    // - "spellprep.book" is in Session.HeldGameTopics (newest per unit and book), so a table sent while the host
    //   saves is applied when the save is done. The save the host sends after a camp then carries the preparation.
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
        static bool SpellprepFixOn { get { return FeatureSwitches.On(FeatureSwitches.SpellPrepFix); } }
        int _spellprepApplied, _spellprepFollowed;
        int _spellprepLastLeft = -1;          // joined copy: slots still different after the host applied (-1: no result yet)

        static string SpellprepKey(string unitId, string bookGuid) { return unitId + "|" + bookGuid; }

        /// <summary>Hook (postfix on the five Spellbook methods): this copy changed what a spellbook has prepared or written.</summary>
        public void OnSpellbookChanged(Spellbook book)
        {
            if (ApplyingRemote || book == null || book.Blueprint == null || book.Owner == null || !SpellprepOn || !IsWelcomedClient) return;
            UnitEntityData unit = book.Owner.Unit;
            if (unit == null) return;
            string id = HostId(unit);
            if (string.IsNullOrEmpty(id) || Session.OwnerOf(id) != Session.LocalId) return;   // another player's character: the host does not take it from us
            string key = SpellprepKey(id, book.Blueprint.AssetGuid);
            _spellprepRetries.Remove(key); _spellprepRetryAt.Remove(key);   // a new change: sent anyway, and the retries start over
            _spellprepDirty.Touch(key, Time.realtimeSinceStartup);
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

        /// <summary>The metamagic spells written in the book as (level, spell); <paramref name="objects"/> (may be null) gets the game's objects in the same order.</summary>
        static List<KeyValuePair<int, SpellRef>> SpellprepCustomList(Spellbook book, List<AbilityData> objects)
        {
            var list = new List<KeyValuePair<int, SpellRef>>();
            for (int level = 0; level < SpellcastLevels; level++)
            {
                IEnumerable<AbilityData> customs = null;
                try { customs = book.GetCustomSpells(level); } catch (Exception) { }
                if (customs == null) continue;
                foreach (AbilityData custom in customs)
                    if (custom != null && custom.Blueprint != null) { list.Add(new KeyValuePair<int, SpellRef>(level, SpellcastRef(custom))); if (objects != null) objects.Add(custom); }
            }
            return list;
        }

        static string SpellprepCustom(Spellbook book) { return CustomList.Encode(SpellprepCustomList(book, null)); }

        /// <summary>A new spell of this book with the metamagic numbers of <paramref name="r"/>, from a spell the book has (<paramref name="plain"/>).</summary>
        static AbilityData SpellprepMetamagic(Spellbook book, AbilityData plain, SpellRef r)
        {
            var meta = new MetamagicData();
            for (int bit = 0; bit < 16; bit++)
                if ((r.Mask & (1 << bit)) != 0) meta.Add((Metamagic)(1 << bit));
            meta.SpellLevelCost = r.Cost;
            meta.HeightenLevel = r.Heighten;
            return new AbilityData(plain.Blueprint, book) { MetamagicData = meta };
        }

        /// <summary>
        /// Makes the book's written metamagic spells match: removes and adds with the game's own methods, under
        /// ApplyingRemote. Returns the changes made. Only called for the host after PrepPlan.Refusal answered null,
        /// and on a joined copy for the host's result.
        /// </summary>
        int SpellprepWriteCustom(Spellbook book, List<KeyValuePair<int, SpellRef>> add, List<KeyValuePair<int, SpellRef>> remove, out int skipped, out string why)
        {
            skipped = 0; why = "";
            int done = 0;
            bool was = ApplyingRemote;
            ApplyingRemote = true;
            try
            {
                foreach (KeyValuePair<int, SpellRef> kv in remove)
                {
                    string stepWhy = null;
                    try
                    {
                        var objects = new List<AbilityData>();
                        List<KeyValuePair<int, SpellRef>> have = SpellprepCustomList(book, objects);
                        int at = have.FindIndex(x => x.Key == kv.Key && x.Value.Equals(kv.Value));
                        if (at < 0) stepWhy = "the written spell to remove is not in the book here";
                        else { book.RemoveCustomSpell(objects[at]); done++; }
                    }
                    catch (Exception ex) { stepWhy = "the game failed to remove a written spell: " + ex.Message; }
                    if (stepWhy != null) { skipped++; if (why == "") why = stepWhy; }
                }
                foreach (KeyValuePair<int, SpellRef> kv in add)
                {
                    string stepWhy = null;
                    try
                    {
                        AbilityData plain = CustomPlan.Sane(kv.Key, kv.Value) ? SpellprepSpell(book, new SpellRef(kv.Value.Guid), out stepWhy) : null;
                        if (plain == null) stepWhy = stepWhy ?? "a written spell's numbers are out of range";
                        else
                        {
                            AbilityData data = SpellprepMetamagic(book, plain, kv.Value);
                            int level = book.GetSpellLevel(data);
                            if (level != kv.Key) stepWhy = plain.Blueprint.name + " with that metamagic is level " + level + " here, not " + kv.Key;
                            else { book.AddCustomSpell(data); stepWhy = null; done++; }
                        }
                    }
                    catch (Exception ex) { stepWhy = "the game failed to write a metamagic spell: " + ex.Message; }
                    if (stepWhy != null) { skipped++; if (why == "") why = stepWhy; }
                }
            }
            finally { ApplyingRemote = was; }
            return done;
        }

        /// <summary>Every frame: sends the tables of the books that have been quiet for a second.</summary>
        void SpellprepTick(Session session)
        {
            if (_spellprepRetryAt.Count > 0)
            {
                float now = Time.realtimeSinceStartup;
                List<string> again = null;
                foreach (KeyValuePair<string, float> kv in _spellprepRetryAt)
                    if (now >= kv.Value || now < kv.Value - 2 * SpellprepRetrySeconds) (again ?? (again = new List<string>())).Add(kv.Key);
                if (again != null) foreach (string key in again) { _spellprepRetryAt.Remove(key); _spellprepDirty.Touch(key, now - PrepDebounce.QuietSeconds); }
            }
            if (_spellprepDirty.Count == 0) return;
            if (!IsWelcomedClient || !SpellprepOn) { _spellprepDirty.Clear(); _spellprepRetryAt.Clear(); _spellprepRetries.Clear(); return; }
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
            if (topic == "spellprep.result") { if (Session.Mode == SessionMode.Client) SpellprepResult(v); return true; }
            return false;
        }

        /// <summary>
        /// Host: a player's prepared table for one book. Compared and logged; with "spellprepfix" on and nothing
        /// against it (PrepPlan.Refusal) the host's book is made to match and the result is sent to every copy.
        /// </summary>
        void SpellprepFromPlayer(Dictionary<string, string> v, int fromPlayer)
        {
            if (!SpellprepOn) return;
            string unitId = Value(v, "unit"), bookGuid = Value(v, "book");
            int owner = Session.OwnerOf(unitId);
            if (!PrepPlan.SenderOwns(owner, fromPlayer)) { Once("spellprep-owner-" + unitId + "-" + fromPlayer, "Co-op: spellprep: a prepared table for " + unitId + " from player " + fromPlayer + " was not looked at: not that player's character"); return; }
            bool fix = SpellprepFixOn, inGame = InGame;
            UnitEntityData unit = inGame ? FindUnit(unitId) : null;
            Spellbook book = SpellprepBook(unit, bookGuid);
            Dictionary<SlotAddr, SpellRef> theirs = PrepTable.Parse(Value(v, "prep"));
            HashSet<SlotAddr> theirLinked = SlotList.Parse(Value(v, "linked"));
            bool found = book != null && theirs != null && theirLinked != null;
            if (!found || !inGame)
            {
                if (inGame) Once("spellprep-unread-" + unitId, "Co-op: spellprep: a prepared table from player " + fromPlayer + " could not be compared (" + (book == null ? "no such character or spellbook on the host" : "the table could not be read") + ")");
                if (fix) SpellprepRefuse(fromPlayer, v, PrepPlan.Refusal(owner, fromPlayer, true, inGame, found, false, false), !inGame);   // saving or loading: the player's copy sends it again
                return;
            }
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
            SpellprepSay("spellprep-differ-" + unitId, 5f, "Co-op: spellprep: " + unit.CharacterName + " " + book.Blueprint.name + ": " + differ.Count + " slot(s) differ" + (differ.Count > 0 ? " (first: " + first + ")" : "") + (fix ? "" : " (report only)"));
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (!fix)
            {
                Session.SendGameTo(fromPlayer, "spellprep.seen", new Dictionary<string, string> { { "unit", unitId }, { "book", bookGuid },
                    { "differ", differ.Count.ToString(inv) }, { "first", first }, { "seq", Value(v, "seq") } });
                return;
            }
            bool inCombat = unit.IsInCombat || Game.Instance.Player.IsInCombat;
            // A book that does not prepare (sorcerer, bard) sends an empty table when a metamagic spell is written in it:
            // nothing to do and nothing to refuse (step 3 of #15 carries the written spells). Only slots sent for it are refused.
            bool notPreparing = book.Blueprint.Spontaneous && theirs.Count > 0;
            // step 3 (#223): the metamagic spells written in the book. An unreadable or absurdly long list is left alone.
            var customAdd = new List<KeyValuePair<int, SpellRef>>(); var customRemove = new List<KeyValuePair<int, SpellRef>>();
            List<KeyValuePair<int, SpellRef>> theirCustom = v.ContainsKey("custom") ? CustomList.Parse(Value(v, "custom")) : null;
            if (theirCustom != null && theirCustom.Count <= CustomPlan.MaxEntries) CustomPlan.Make(SpellprepCustomList(book, null), theirCustom, customAdd, customRemove);
            int customPlanned = customAdd.Count + customRemove.Count;
            string refusal = PrepPlan.Refusal(owner, fromPlayer, fix, inGame, found, notPreparing, inCombat && (differ.Count > 0 || customPlanned > 0));
            if (refusal != null) { SpellprepRefuse(fromPlayer, v, refusal, inCombat && !notPreparing); return; }   // in combat: sent again later
            int customDone = 0, customSkipped = 0; string customWhy = "";
            if (customPlanned > 0)   // before the slots: a slot prepared with a metamagic spell needs it written here
            {
                customDone = SpellprepWriteCustom(book, customAdd, customRemove, out customSkipped, out customWhy);
                Log("Co-op: spellprep: " + unit.CharacterName + " " + book.Blueprint.name + ": metamagic spells written as player " + fromPlayer + " has them: " + customDone + " change(s) made (" + customAdd.Count + " to write, " + customRemove.Count + " to remove), "
                    + customSkipped + " not possible" + (customWhy != "" ? " (" + customWhy + ")" : ""));
            }
            int oneSided, done = 0, skipped = 0; string why = "";
            List<PrepStep> steps = PrepPlan.Make(mine, theirs, theirLinked, out oneSided);
            if (steps.Count > 0)   // an identical table: no step, the host's book is not touched
            {
                done = SpellprepCarryOut(book, steps, out skipped, out why);
            }
            var hostLinked = new List<SlotAddr>();
            mine = SpellprepTable(book, hostLinked, null);
            int left = PrepTable.Diff(mine, theirs).Count;
            if (steps.Count > 0)
            {
                _spellprepApplied++;
                Log("Co-op: spellprep: " + unit.CharacterName + " " + book.Blueprint.name + ": prepared as player " + fromPlayer + " has it: " + done + " change(s) made, " + skipped + " not possible" + (why != "" ? " (" + why + ")" : "")
                    + ", " + left + " slot(s) still differ" + (oneSided > 0 ? " (" + oneSided + " slot(s) only one copy has)" : "") + " (" + _spellprepApplied + " tables applied so far)");
            }
            var result = new Dictionary<string, string> { { "player", fromPlayer.ToString(inv) }, { "unit", unitId }, { "book", bookGuid }, { "prep", PrepTable.Encode(mine) }, { "linked", SlotList.Encode(hostLinked) },
                { "differ", differ.Count.ToString(inv) }, { "applied", done.ToString(inv) }, { "left", left.ToString(inv) }, { "why", why != "" ? why : customWhy }, { "refused", "" }, { "seq", Value(v, "seq") },
                { "custom", SpellprepCustom(book) }, { "customdone", customDone.ToString(inv) }, { "customleft", customSkipped.ToString(inv) } };
            if (steps.Count > 0 || customDone > 0) Session.SendGame("spellprep.result", result);   // every joined copy follows
            else Session.SendGameTo(fromPlayer, "spellprep.result", result);    // nothing changed: only the asker needs the answer
        }

        void SpellprepRefuse(int player, Dictionary<string, string> v, string reason, bool retry = false)
        {
            Once("spellprep-refused-" + reason, "Co-op: spellprep: a prepared table from player " + player + " was not applied on the host: " + reason + " (said once per reason)");
            Session.SendGameTo(player, "spellprep.result", new Dictionary<string, string> { { "player", player.ToString(System.Globalization.CultureInfo.InvariantCulture) }, { "unit", Value(v, "unit") }, { "book", Value(v, "book") },
                { "refused", reason ?? "refused" }, { "retry", retry ? "1" : "0" }, { "seq", Value(v, "seq") } });
        }

        /// <summary>This copy's own spell to put into a slot: the shared SpellFromRef, else (no metamagic) a spell of the book's special lists.</summary>
        static AbilityData SpellprepSpell(Spellbook book, SpellRef r, out string why)
        {
            AbilityData data = SpellFromRef(book, r, false, out why);
            if (data != null || r.HasMetamagic) return data;
            for (int level = 0; level < SpellcastLevels; level++)
            {
                IEnumerable<AbilityData> special = null;
                try { special = book.GetSpecialSpells(level); } catch (Exception) { }
                if (special == null) continue;
                foreach (AbilityData s in special)
                    if (s != null && s.Blueprint != null && s.Blueprint.AssetGuid == r.Guid) { why = null; return new AbilityData(s.Blueprint, book); }
            }
            return null;
        }

        /// <summary>
        /// Carries the steps out on this copy's book with the game's own methods, under ApplyingRemote (so this
        /// part's hooks do not send the change back). Returns the changes made; <paramref name="skipped"/> counts
        /// the steps the game or the book did not allow, <paramref name="why"/> names the first reason.
        /// Only called for the host after PrepPlan.Refusal answered null, and on a joined copy for the host's result.
        /// </summary>
        int SpellprepCarryOut(Spellbook book, List<PrepStep> steps, out int skipped, out string why)
        {
            skipped = 0; why = "";
            int done = 0;
            var slots = new Dictionary<SlotAddr, SpellSlot>();
            SpellprepTable(book, null, slots);
            bool was = ApplyingRemote;
            ApplyingRemote = true;
            try
            {
                foreach (PrepStep step in steps)
                {
                    string stepWhy = null;
                    try
                    {
                        SpellSlot a, b;
                        if (!slots.TryGetValue(step.A, out a)) stepWhy = "no slot " + step.A.Encode();
                        else if (step.Kind == PrepStep.Swap)
                        {
                            if (!slots.TryGetValue(step.B, out b)) stepWhy = "no slot " + step.B.Encode();
                            else { book.SwapSlots(a, b); done++; }
                        }
                        else if (step.Kind == PrepStep.Forget)
                        {
                            // already empty: a two-slot spell's other slot was forgotten. A second slot is never emptied by
                            // itself: the game would empty the first slot with it, which the other copy may well still hold.
                            if (a.Spell != null && a.IsMainSlot) { book.ForgetMemorized(a); done++; }
                        }
                        else if (a.Spell != null)
                        {
                            // filled since the plan was made (the game put a two-slot spell here): fine if it is the wanted spell
                            if (a.Spell.Blueprint == null || !SpellcastRef(a.Spell).Equals(step.Spell)) stepWhy = "slot " + step.A.Encode() + " was taken by a two-slot spell";
                        }
                        else
                        {
                            AbilityData data = SpellprepSpell(book, step.Spell, out stepWhy);
                            if (data == null) stepWhy = stepWhy ?? "that spell is not in the spellbook here";
                            else if (!book.PosibleMemorize(data, a) || !book.Memorize(data, a)) stepWhy = "the game does not take " + data.Blueprint.name + " in slot " + step.A.Encode();
                            else { stepWhy = null; done++; }
                        }
                    }
                    catch (Exception ex) { stepWhy = "the game failed at '" + step + "': " + ex.Message; }
                    if (stepWhy != null) { skipped++; if (why == "") why = stepWhy; }
                }
            }
            finally { ApplyingRemote = was; }
            return done;
        }

        /// <summary>Joined copy: the host applied (or refused) a player's table. This copy's book follows the host's.</summary>
        void SpellprepResult(Dictionary<string, string> v)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            int player; int.TryParse(Value(v, "player"), System.Globalization.NumberStyles.Integer, inv, out player);
            bool mine = player == Session.LocalId;
            string unitId = Value(v, "unit"), bookGuid = Value(v, "book"), key = SpellprepKey(unitId, bookGuid);
            if (Value(v, "refused") != "")
            {
                if (!mine) return;
                _spellprepSeen++;
                _spellprepLastAnswer = "refused: " + Value(v, "refused");
                SpellprepSay("spellprep-refused-" + Value(v, "refused"), 20f, "Co-op: spellprep: the host did not take over your preparation: " + Value(v, "refused") + " (the host's copy is what counts; yours is replaced by its next save)");
                if (_spellprepRefusalShown != Value(v, "refused")) { _spellprepRefusalShown = Value(v, "refused"); FeedbackShow("Co-op: spell preparation not taken over by the host - " + Value(v, "refused")); }
                if (Value(v, "retry") == "1")
                {
                    // the host was in combat, saving or loading: the same book is sent again every 10 s, for 5 minutes at most
                    int tries; _spellprepRetries.TryGetValue(key, out tries);
                    if (tries < SpellprepMaxRetries) { _spellprepRetries[key] = tries + 1; _spellprepRetryAt[key] = Time.realtimeSinceStartup + SpellprepRetrySeconds; }
                }
                return;
            }
            int differ, left;
            int.TryParse(Value(v, "differ"), System.Globalization.NumberStyles.Integer, inv, out differ);
            int.TryParse(Value(v, "left"), System.Globalization.NumberStyles.Integer, inv, out left);
            if (mine)
            {
                _spellprepSeen++; _spellprepRefusalShown = null; _spellprepRetries.Remove(key);
                _spellprepLastDiffer = differ; _spellprepLastLeft = left;
                int customLeft; int.TryParse(Value(v, "customleft"), System.Globalization.NumberStyles.Integer, inv, out customLeft);
                _spellprepLastCustomLeft = v.ContainsKey("customleft") ? customLeft : -1;
                _spellprepLastAnswer = differ + " slot(s) differed on the host, " + Value(v, "applied") + " change(s) made there, " + left + " still differ" + (Value(v, "why") != "" ? " (" + Value(v, "why") + ")" : "")
                    + (v.ContainsKey("customdone") ? "; written metamagic spells: " + Value(v, "customdone") + " change(s), " + customLeft + " not possible" : "");
                if (left == 0 && customLeft > 0)
                {
                    SpellprepSay("spellprep-customleft-" + unitId, 5f, "Co-op: spellprep: the host could not write every metamagic spell as you have it: " + _spellprepLastAnswer);
                    if (Value(v, "why") != "") FeedbackShow("Co-op: the host could not write " + customLeft + " metamagic spell(s) as you did - " + Value(v, "why"));
                }
                if (left > 0)
                {
                    SpellprepSay("spellprep-left-" + unitId, 5f, "Co-op: spellprep: the host could not prepare everything as you have it: " + _spellprepLastAnswer);
                    if (Value(v, "why") != "") FeedbackShow("Co-op: the host could not prepare " + left + " slot(s) as you did - " + Value(v, "why"));
                }
            }
            if (!SpellprepFixOn || !InGame) return;   // not in a game: the save that arrives carries the host's preparation
            if (mine)
            {
                int seq, sent;
                int.TryParse(Value(v, "seq"), System.Globalization.NumberStyles.Integer, inv, out seq);
                _spellprepSeq.TryGetValue(key, out sent);
                if (_spellprepDirty.Pending(key) || seq != sent) return;   // changed again since: the newer table's answer is the one to follow
            }
            UnitEntityData unit = FindUnit(unitId);
            Spellbook book = SpellprepBook(unit, bookGuid);
            Dictionary<SlotAddr, SpellRef> hosts = PrepTable.Parse(Value(v, "prep"));
            HashSet<SlotAddr> hostLinked = SlotList.Parse(Value(v, "linked"));
            if (book == null) return;
            int oneSided, skipped; string why;
            // step 3 (#223): the written metamagic spells first (only a result that has the list: an older host sends none)
            List<KeyValuePair<int, SpellRef>> hostCustom = v.ContainsKey("custom") ? CustomList.Parse(Value(v, "custom")) : null;
            if (hostCustom != null && hostCustom.Count <= CustomPlan.MaxEntries)
            {
                var add = new List<KeyValuePair<int, SpellRef>>(); var remove = new List<KeyValuePair<int, SpellRef>>();
                CustomPlan.Make(SpellprepCustomList(book, null), hostCustom, add, remove);
                if (add.Count + remove.Count > 0)
                {
                    int wrote = SpellprepWriteCustom(book, add, remove, out skipped, out why);
                    SpellprepSay("spellprep-follow-custom-" + unitId, 5f, "Co-op: spellprep: " + unit.CharacterName + " " + book.Blueprint.name + " now has the metamagic spells the host's book has: " + wrote + " change(s) here, " + skipped + " not possible" + (why != "" ? " (" + why + ")" : ""));
                }
            }
            if (hosts == null || hostLinked == null || book.Blueprint.Spontaneous) return;
            List<PrepStep> steps = PrepPlan.Make(SpellprepTable(book, null, null), hosts, hostLinked, out oneSided);
            if (steps.Count == 0) return;   // the usual case: this copy already has what the host now has
            int done = SpellprepCarryOut(book, steps, out skipped, out why);
            _spellprepFollowed++;
            SpellprepSay("spellprep-follow-" + unitId, 5f, "Co-op: spellprep: " + unit.CharacterName + " " + book.Blueprint.name + " now follows the host's preparation: " + done + " change(s) here, " + skipped + " not possible" + (why != "" ? " (" + why + ")" : "")
                + " (" + _spellprepFollowed + " time(s) so far)");
        }
        string _spellprepRefusalShown;
        int _spellprepLastCustomLeft = -1;    // joined copy: written spells the host could not match in its newest result (-1: none yet)
        const int SpellprepMaxRetries = 30; const float SpellprepRetrySeconds = 10f;
        readonly Dictionary<string, int> _spellprepRetries = new Dictionary<string, int>();
        readonly Dictionary<string, float> _spellprepRetryAt = new Dictionary<string, float>();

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

        static Dictionary<SlotAddr, SpellSlot> SpellprepSlots(Spellbook book)
        {
            var slots = new Dictionary<SlotAddr, SpellSlot>();
            SpellprepTable(book, null, slots);
            return slots;
        }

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
        ///   prep-diff &lt;n&gt;                      joined copy: ok when the host's newest answer said n slots differ (before it applied anything)
        ///   prep-left &lt;n&gt;                      joined copy: ok when the host's newest result said n slots still differ after it applied the table
        ///   expect-prepared &lt;member&gt; &lt;name part&gt; [0]   ok when a slot holds such a spell (with 0: when none does)
        ///   write-metamagic &lt;member&gt; &lt;name part&gt; &lt;mask&gt;   writes a known spell with that metamagic (1 Empower, 2 Maximize,
        ///                                      4 Quicken, 8 Extend, 32 Reach; the game's default costs) into the book with
        ///                                      AddCustomSpell, as the metamagic window does (the bot does not ask for the feat)
        ///   remove-metamagic &lt;member&gt; &lt;name part&gt;   removes the first written spell with such a name (RemoveCustomSpell)
        ///   custom-print &lt;member&gt;              ok: custom &lt;hash&gt; | per book, the written spells (for "expect-same custom")
        ///   custom-left &lt;n&gt;                    joined copy: ok when the host's newest result said n written spells could not be matched
        /// </summary>
        string SpellprepBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "prep-need" && w[0] != "memorize" && w[0] != "forget" && w[0] != "prep-print" && w[0] != "prep-diff" && w[0] != "prep-left" && w[0] != "expect-prepared"
                && w[0] != "write-metamagic" && w[0] != "remove-metamagic" && w[0] != "custom-print" && w[0] != "custom-left")) return null;
            if (!InGame) return "fail: not in a game";
            if (w[0] == "prep-diff")
            {
                int want;
                if (w.Length < 2 || !int.TryParse(w[1], out want)) return "fail: prep-diff needs the number of differing slots to expect";
                if (_spellprepLastDiffer < 0) return "fail: the host has not answered a prepared table yet (" + _spellprepSent + " sent)";
                return (_spellprepLastDiffer == want ? "ok: " : "fail: expected " + want + ", but ") + _spellprepLastAnswer + " (" + _spellprepSent + " sent, " + _spellprepSeen + " answered)";
            }
            if (w[0] == "prep-left")
            {
                int want;
                if (w.Length < 2 || !int.TryParse(w[1], out want)) return "fail: prep-left needs the number of slots expected to still differ";
                if (_spellprepLastAnswer.StartsWith("refused", StringComparison.Ordinal)) return "fail: the host " + _spellprepLastAnswer;
                if (_spellprepLastLeft < 0) return (FeatureSwitches.On(FeatureSwitches.SpellPrepFix) ? "fail" : "skip") + ": the host has not applied a prepared table yet (" + _spellprepSent + " sent, " + _spellprepSeen + " answered; 'Host applies your spell preparation' must be on on the host)";
                return (_spellprepLastLeft == want ? "ok: " : "fail: expected " + want + " left, but ") + _spellprepLastAnswer;
            }
            if (w[0] == "custom-left")
            {
                int want;
                if (w.Length < 2 || !int.TryParse(w[1], out want)) return "fail: custom-left needs the number of written spells expected not to match";
                if (_spellprepLastAnswer.StartsWith("refused", StringComparison.Ordinal)) return "fail: the host " + _spellprepLastAnswer;
                if (_spellprepLastCustomLeft < 0) return (FeatureSwitches.On(FeatureSwitches.SpellPrepFix) ? "fail" : "skip") + ": the host has not answered with its written spells yet (" + _spellprepSent + " sent, " + _spellprepSeen + " answered; 'Host applies your spell preparation' must be on on the host)";
                return (_spellprepLastCustomLeft == want ? "ok: " : "fail: expected " + want + ", but ") + _spellprepLastAnswer;
            }
            if (w.Length < 2) return "fail: " + w[0] + " needs a party member";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member " + w[1];
            var books = new List<Spellbook>();
            foreach (Spellbook b in unit.Descriptor.Spellbooks)
                if (b != null && b.Blueprint != null && !b.Blueprint.Spontaneous) books.Add(b);
            if (w[0] == "write-metamagic" || w[0] == "remove-metamagic" || w[0] == "custom-print")
            {
                string like = w.Length > 2 ? w[2] : "";
                var all = new List<Spellbook>();
                foreach (Spellbook b in unit.Descriptor.Spellbooks) if (b != null && b.Blueprint != null) all.Add(b);
                if (w[0] == "custom-print")
                {
                    var lists = new List<string>();
                    foreach (Spellbook b in all) lists.Add(b.Blueprint.name + ":" + SpellprepCustom(b));
                    lists.Sort(string.CompareOrdinal);
                    return "ok: custom " + Castprint.Hash(lists) + " | " + unit.CharacterName + ": " + (lists.Count > 0 ? string.Join("; ", lists.ToArray()) : "no spellbook");
                }
                if (all.Count == 0) return "skip: " + unit.CharacterName + " has no spellbook";
                bool own = session == null || session.Mode != SessionMode.Client || session.OwnerOf(HostId(unit)) == session.LocalId;
                if (!own) return "skip: " + unit.CharacterName + " is not controlled by this player (only a player's own characters are sent)";
                if (w[0] == "remove-metamagic")
                {
                    foreach (Spellbook b in all)
                    {
                        var objects = new List<AbilityData>();
                        SpellprepCustomList(b, objects);
                        foreach (AbilityData custom in objects)
                        {
                            if (custom.Blueprint.name.IndexOf(like, StringComparison.OrdinalIgnoreCase) < 0) continue;
                            string text = custom.Blueprint.name + " " + SpellcastRef(custom).Encode();
                            b.RemoveCustomSpell(custom);
                            return "ok: " + unit.CharacterName + " no longer has " + text + " written in " + b.Blueprint.name;
                        }
                    }
                    return "skip: " + unit.CharacterName + " has no written metamagic spell with a name like '" + like + "'";
                }
                int mask;
                if (w.Length < 4 || !int.TryParse(w[3], out mask) || mask <= 0 || mask >= 64 || (mask & 16) != 0) return "fail: write-metamagic needs a member, a name part and a mask (1 Empower, 2 Maximize, 4 Quicken, 8 Extend, 32 Reach; sums allowed, not 16 Heighten)";
                int cost = 0;
                for (int bit = 0; bit < 6; bit++) if ((mask & (1 << bit)) != 0) cost += MetamagicHelper.DefaultCost((Metamagic)(1 << bit));
                foreach (Spellbook b in all)
                    for (int level = 1; level + cost < SpellcastLevels; level++)
                        foreach (AbilityData known in b.GetKnownSpells(level))
                        {
                            if (known == null || known.Blueprint == null || known.Blueprint.name.IndexOf(like, StringComparison.OrdinalIgnoreCase) < 0) continue;
                            var r = new SpellRef(known.Blueprint.AssetGuid, mask, cost, 0);
                            AbilityData data = SpellprepMetamagic(b, known, r);
                            b.AddCustomSpell(data);
                            return "ok: " + unit.CharacterName + " wrote " + known.Blueprint.name + " " + r.Encode() + " into " + b.Blueprint.name + " at level " + b.GetSpellLevel(data);
                        }
                return "skip: " + unit.CharacterName + " knows no spell of level 1 or higher with a name like '" + like + "' that stays within level 9 with that metamagic (+" + cost + ")";
            }
            if (w[0] == "prep-print")
            {
                var texts = new List<string>();
                foreach (Spellbook b in books) texts.Add(SpellprepPrint(b));
                texts.Sort(string.CompareOrdinal);
                return "ok: prep " + Castprint.Hash(texts) + " | " + unit.CharacterName + ": " + (texts.Count > 0 ? string.Join("; ", texts.ToArray()) : "no spellbook that prepares spells");
            }
            if (w[0] == "expect-prepared")
            {
                string like = w.Length > 2 ? w[2] : "";
                bool wantNone = w.Length > 3 && w[3] == "0";
                var held = new List<string>();
                foreach (Spellbook b in books)
                    foreach (KeyValuePair<SlotAddr, SpellSlot> kv in SpellprepSlots(b))
                        if (kv.Value.Spell != null && kv.Value.Spell.Blueprint != null && kv.Value.Spell.Blueprint.name.IndexOf(like, StringComparison.OrdinalIgnoreCase) >= 0) held.Add(kv.Key.Encode() + " " + kv.Value.Spell.Blueprint.name + (kv.Value.Available ? " (ready)" : " (not ready)"));
                held.Sort(string.CompareOrdinal);
                return ((held.Count > 0) != wantNone ? "ok: " : "fail: ") + unit.CharacterName + " has " + held.Count + " slot(s) with a spell like '" + like + "'" + (held.Count > 0 ? ": " + string.Join(", ", held.Take(4).ToArray()) : "");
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
