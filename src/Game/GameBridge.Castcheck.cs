using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    // Part of GameBridge: the "castcheck" part (issue #89, step 1 of #18). Game-facing code lives in src/Game/ and
    // src/Main.cs; the texts are built by the game-free src/Castprint.cs.
    //
    // Report only. The state summary gets, per party member, three kinds of "info." keys:
    //   info.party.<who>.res            ability uses left (UnitDescriptor.Resources: channel energy, rage rounds, ki, ...)
    //   info.party.<who>.slots.<book>   spell slots left, per spellbook (spontaneous casts left, or prepared slots ready/filled)
    //   info.party.<who>.known.<book>   known spells, per spellbook (count and hash)
    // <who> is built exactly as AuditPartyKeys builds it (blueprint name, plus a part of the unit id for doubles).
    // "info." keys are compared and listed with both values as a note; they are never a difference, never corrected
    // and never a reason to reload (Session.IsReportOnly). They show how far a cast or ability that ran on one copy
    // and was refused or differed on the host leaves the copies apart (#14 to #17), and so whether step 2 of #18
    // (correcting) is needed at all.
    //
    // While the party is in combat every value is the word "combat": report-only keys skip the "still settling"
    // filter, so a cast in flight would otherwise be noted on every check.
    //
    // Game members used (2.1.7b, read from the member lists and IL): UnitDescriptor.Resources (public field) with
    // public GetEnumerator() over BlueprintScriptableObject, GetResourceAmount(bp) and Spend(bp, int);
    // UnitDescriptor.Spellbooks; Spellbook.Blueprint (BlueprintSpellbook, public bool Spontaneous),
    // GetSpontaneousSlots(int) (a plain array read, 10 entries), GetMemorizedSpellSlots(int) (the level's own list,
    // 10 lists, never null), GetKnownSpells(int); SpellSlot public fields Spell, Available, SpellLevel.
    // No hooks and no reflection lookups: nothing to add to the hook inventory.
    public partial class GameBridge
    {
#if !COOP_STUBS
        const int CastcheckLevels = 10;   // spell levels 0-9: the size of every per-level array in Spellbook (its constructor)

        /// <summary>The state summary's casting keys (see the top of this file). Nothing when the switch is off.</summary>
        void CastcheckDigestKeys(Dictionary<string, string> d)
        {
            if (!FeatureSwitches.On(FeatureSwitches.CastCheck)) return;
            try
            {
                bool combat = Game.Instance.Player.IsInCombat;
                foreach (KeyValuePair<string, UnitEntityData> member in CastcheckParty())
                {
                    string key = "info.party." + member.Key + ".";
                    var slots = new List<KeyValuePair<string, string>>(); var known = new List<KeyValuePair<string, string>>();
                    string res = CastcheckValues(member.Value, combat, slots, known);
                    d[key + "res"] = res;
                    foreach (KeyValuePair<string, string> kv in slots) d[key + "slots." + kv.Key] = kv.Value;
                    foreach (KeyValuePair<string, string> kv in known) d[key + "known." + kv.Key] = kv.Value;
                }
            }
            catch (Exception ex) { Once("castcheck-keys", "Co-op: spell slots and ability uses could not be read for the state check: " + ex.Message); }
        }

        /// <summary>The party with the names AuditPartyKeys gives its members (blueprint name; "~" and a part of the id for doubles).</summary>
        List<KeyValuePair<string, UnitEntityData>> CastcheckParty()
        {
            List<UnitEntityData> party = Game.Instance.Player.ControllableCharacters.ToList();
            var named = new Dictionary<string, int>();
            foreach (UnitEntityData unit in party)
            {
                string n = AuditBlueprintName(unit);
                int c; named.TryGetValue(n, out c); named[n] = c + 1;
            }
            var list = new List<KeyValuePair<string, UnitEntityData>>();
            foreach (UnitEntityData unit in party)
            {
                string who = AuditBlueprintName(unit);
                if (named[who] > 1) who += "~" + (unit.UniqueId.Length > 8 ? unit.UniqueId.Substring(0, 8) : unit.UniqueId);
                list.Add(new KeyValuePair<string, UnitEntityData>(who, unit));
            }
            return list;
        }

        /// <summary>One member: returns the "res" text and fills slots and known with (book name, text). In combat every text is "combat".</summary>
        string CastcheckValues(UnitEntityData unit, bool combat, List<KeyValuePair<string, string>> slots, List<KeyValuePair<string, string>> known)
        {
            string res = Castprint.Combat;
            if (!combat)
            {
                var amounts = new List<KeyValuePair<string, int>>();
                UnitAbilityResourceCollection resources = unit.Descriptor.Resources;
                if (resources != null)
                    foreach (BlueprintScriptableObject bp in resources)
                        if (bp != null) amounts.Add(new KeyValuePair<string, int>(bp.name ?? "", resources.GetResourceAmount(bp)));
                res = Castprint.Resources(amounts);
            }
            foreach (Spellbook book in unit.Descriptor.Spellbooks)
            {
                if (book == null || book.Blueprint == null) continue;
                string name = string.IsNullOrEmpty(book.Blueprint.name) ? "book" : book.Blueprint.name;
                if (combat)
                {
                    slots.Add(new KeyValuePair<string, string>(name, Castprint.Combat));
                    known.Add(new KeyValuePair<string, string>(name, Castprint.Combat));
                    continue;
                }
                slots.Add(new KeyValuePair<string, string>(name, CastcheckSlots(book)));
                var bag = new Castprint.Bag();
                for (int level = 0; level < CastcheckLevels; level++)
                    foreach (AbilityData spell in book.GetKnownSpells(level))
                        if (spell != null && spell.Blueprint != null) bag.Add(level, spell.Blueprint.AssetGuid);
                known.Add(new KeyValuePair<string, string>(name, Castprint.Known(bag)));
            }
            return res;
        }

        static string CastcheckSlots(Spellbook book)
        {
            if (book.Blueprint.Spontaneous)
            {
                var left = new int[CastcheckLevels];
                for (int level = 1; level < CastcheckLevels; level++) left[level] = book.GetSpontaneousSlots(level);
                return Castprint.Spontaneous(left);
            }
            var ready = new int[CastcheckLevels]; var filled = new int[CastcheckLevels];
            var prepared = new Castprint.Bag();
            for (int level = 1; level < CastcheckLevels; level++)
            {
                IEnumerable<SpellSlot> list = book.GetMemorizedSpellSlots(level);
                if (list == null) continue;
                foreach (SpellSlot slot in list)
                {
                    if (slot == null || slot.Spell == null || slot.Spell.Blueprint == null) continue;   // an empty slot
                    filled[level]++;
                    if (slot.Available) ready[level]++;
                    prepared.Add(level, slot.Spell.Blueprint.AssetGuid, slot.Available ? 1 : 0);
                }
            }
            return Castprint.Memorized(ready, filled, prepared);
        }

        /// <summary>
        /// Test-bot actions (in a game):
        ///   casting-print &lt;member&gt;    ok: res &lt;hash&gt; slots &lt;hash&gt; known &lt;hash&gt; | the values   (for "expect-same res 5")
        ///   drift-resource &lt;member&gt;   client only: spends one use of the member's first ability resource on this
        ///                             copy alone, to prove that the state check then lists info.party.&lt;who&gt;.res
        ///                             ("skip: ..." when the member has no resource with a use left)
        /// </summary>
        string CastcheckBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "casting-print" && w[0] != "drift-resource")) return null;
            if (!InGame) return "fail: not in a game";
            if (w.Length < 2) return "fail: " + w[0] + " needs a party member";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member " + w[1];
            if (w[0] == "casting-print")
            {
                var slots = new List<KeyValuePair<string, string>>(); var known = new List<KeyValuePair<string, string>>();
                string res = CastcheckValues(unit, false, slots, known);   // the bot asks at a quiet moment; combat is not masked here
                slots.Sort((x, y) => string.CompareOrdinal(x.Key, y.Key)); known.Sort((x, y) => string.CompareOrdinal(x.Key, y.Key));
                var slotTexts = new List<string>(); var knownTexts = new List<string>(); var shown = new List<string>();
                foreach (KeyValuePair<string, string> kv in slots) { slotTexts.Add(kv.Key + "=" + kv.Value); shown.Add("slots." + kv.Key + " " + kv.Value); }
                foreach (KeyValuePair<string, string> kv in known) { knownTexts.Add(kv.Key + "=" + kv.Value); shown.Add("known." + kv.Key + " " + kv.Value); }
                return "ok: " + Castprint.Print(res, slotTexts, knownTexts) + " | " + AuditBlueprintName(unit) + ": " + res + (shown.Count > 0 ? "; " + string.Join("; ", shown.ToArray()) : "");
            }
            if (session == null || session.Mode != SessionMode.Client) return "fail: drift-resource is for the joined player's copy only";
            UnitAbilityResourceCollection resources = unit.Descriptor.Resources;
            BlueprintScriptableObject pick = null;
            if (resources != null)
                foreach (BlueprintScriptableObject bp in resources)
                    if (bp != null && resources.GetResourceAmount(bp) > 0 && (pick == null || string.CompareOrdinal(bp.name, pick.name) < 0)) pick = bp;
            if (pick == null) return "skip: " + AuditBlueprintName(unit) + " has no ability resource with a use left";   // the save has nothing to act on: the rest of the scenario is skipped, not failed
            int before = resources.GetResourceAmount(pick);
            resources.Spend(pick, 1);
            int after = resources.GetResourceAmount(pick);
            Log("Co-op: test bot spent one use of " + pick.name + " on this copy only (" + before + " -> " + after + ")");
            return after == before - 1 ? "ok: " + pick.name + " " + before + " -> " + after + " on this copy only" : "fail: " + pick.name + " stayed at " + after;
        }
#else
        string CastcheckBotAction(string[] w, Session session) { return null; }
#endif
    }
}
