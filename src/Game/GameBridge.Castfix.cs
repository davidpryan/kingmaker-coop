using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "castfix" part (issue #208, step 2 of #18; switch "castfix", opt-in, off by default).
    // Game-facing code lives in src/Game/ and src/Main.cs; the texts, what to change and when to ask are in the
    // game-free src/Castfix.cs.
    //
    // Step 1 (#89, GameBridge.Castcheck.cs) only lists where a party member's ability uses and spell slots differ
    // from the host's. With this switch on, a joined copy sets its OWN characters to the host's figures:
    // - Joined copy (CastfixTick, once a second): when the state check has listed an "info.party.<who>.res" or
    //   ".slots.<book>" note for one of this player's characters for Castfix.StayFor seconds, out of combat, it
    //   sends "castfix.ask" {unit} to the host; at most once per character in Castfix.AskEvery seconds.
    // - Host (CastfixAnswer; needs no switch: it only reads): from the character's owner only, in a game and out
    //   of combat, it answers the asker with "castfix.state" {unit, res, n, b<i>, sp<i>, mem<i>}: ability uses per
    //   resource, and per spellbook the spontaneous casts left per level or the prepared slots with what is in each
    //   and whether it is ready. Otherwise it does not answer; the joined copy asks again later.
    // - Joined copy (CastfixApply, under ApplyingRemote, out of combat, from the host only, own characters only):
    //   uses with UnitAbilityResourceCollection.Spend / Restore(blueprint, amount); a prepared slot's Available,
    //   only where the same spell is in the same slot on both copies (preparation is #15's business); spontaneous
    //   casts up with Spellbook.RestoreSpontaneousSlots(level, count), down with the book's own Spend of a known
    //   spell of that level (for a spontaneous book that is one decrement of the level's count: IL of
    //   Spellbook.SpendInternal; #459: of the level GetSpellLevel gives the spell, so only a spell recorded at that
    //   level is used). So no private field is touched and no reflection lookup is needed (the plan on
    //   #18 expected one for lowering). Whatever one copy lacks is left alone and counted in the log line.
    // Known spells are not corrected here (#17 carries them).
    //
    // Game members used (2.1.7b, member lists, parameter names and IL): UnitDescriptor.Resources with
    // GetEnumerator(), GetResourceAmount(blueprint), Spend(blueprint, int amount), Restore(blueprint, int amount)
    // (adds, clamped at the maximum); Spellbook.GetSpontaneousSlots(int level), RestoreSpontaneousSlots(int level,
    // int count) (adds, clamped at spells per day), Spend(AbilityData spell, bool excludeSpecial),
    // GetMemorizedSpellSlots(int), GetKnownSpells(int); SpellSlot public fields SpellLevel, Type, Index, Spell,
    // Available; Player.IsInCombat. No hooks. Nothing here has run in the game.
    public partial class GameBridge
    {
#if !COOP_STUBS
        const int CastfixLevels = 10;   // spell levels 0-9
        readonly Castfix.Watch _castfixWatch = new Castfix.Watch();
        float _castfixNext;
        int _castfixAsked, _castfixAnswered, _castfixSet, _castfixChanges;

        static bool CastfixOn { get { return FeatureSwitches.On(FeatureSwitches.CastFix); } }

        /// <summary>Tick, every frame; works once a second on a joined copy with the switch on.</summary>
        void CastfixTick(Session session)
        {
            float now = Time.realtimeSinceStartup;
            if (now < _castfixNext) return;
            _castfixNext = now + 1f;
            if (!CastfixOn || !IsWelcomedClient) { _castfixWatch.Clear(); return; }
            if (!InGame) return;
            bool quiet = !Game.Instance.Player.IsInCombat;
            List<string> noted = Castfix.NotedMembers(session.LastStateNotes);
            foreach (KeyValuePair<string, UnitEntityData> member in CastcheckParty())
            {
                string unitId = HostId(member.Value);
                bool mine = session.OwnerOf(unitId) == session.LocalId;
                if (!_castfixWatch.Tick(member.Key, mine && noted.Contains(member.Key), quiet, now)) continue;
                session.SendGame("castfix.ask", new Dictionary<string, string> { { "unit", unitId } });
                if (_castfixAsked++ == 0) Log("Co-op: casting: " + member.Value.CharacterName + "'s ability uses or spell slots have differed from the host's for " + (int)Castfix.StayFor + " s; asked the host for its figures (first time)");
            }
        }

        /// <summary>From OnGameMessage: true for the "castfix." topics.</summary>
        bool CastfixMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic == "castfix.ask") { if (Session.Mode == SessionMode.Host) CastfixAnswer(v, fromPlayer); return true; }
            if (topic == "castfix.state") { if (fromPlayer == Session.HostId) CastfixApply(v); return true; }
            return false;
        }

        static Dictionary<string, int> CastfixCounts(UnitEntityData unit, Dictionary<string, BlueprintScriptableObject> blueprints)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            UnitAbilityResourceCollection resources = unit.Descriptor.Resources;
            if (resources == null) return counts;
            foreach (BlueprintScriptableObject bp in resources)
            {
                if (bp == null || string.IsNullOrEmpty(bp.AssetGuid) || counts.ContainsKey(bp.AssetGuid)) continue;
                counts[bp.AssetGuid] = resources.GetResourceAmount(bp);
                if (blueprints != null) blueprints[bp.AssetGuid] = bp;
            }
            return counts;
        }

        static int[] CastfixLevelsLeft(Spellbook book)
        {
            var left = new int[CastfixLevels];
            for (int level = 1; level < CastfixLevels; level++) left[level] = book.GetSpontaneousSlots(level);
            return left;
        }

        static Dictionary<SlotAddr, Castfix.SlotState> CastfixSlots(Spellbook book, Dictionary<SlotAddr, SpellSlot> found)
        {
            var slots = new Dictionary<SlotAddr, Castfix.SlotState>();
            for (int level = 0; level < CastfixLevels; level++)
            {
                IEnumerable<SpellSlot> list = book.GetMemorizedSpellSlots(level);
                if (list == null) continue;
                foreach (SpellSlot slot in list)
                {
                    if (slot == null) continue;
                    var addr = new SlotAddr(slot.SpellLevel, (int)slot.Type, slot.Index);
                    if (slots.ContainsKey(addr)) continue;
                    bool filled = slot.Spell != null && slot.Spell.Blueprint != null;
                    slots[addr] = new Castfix.SlotState(filled ? SpellcastRef(slot.Spell) : null, filled && slot.Available);
                    if (found != null) found[addr] = slot;
                }
            }
            return slots;
        }

        /// <summary>Host: a player asked for one of their characters' figures.</summary>
        void CastfixAnswer(Dictionary<string, string> v, int fromPlayer)
        {
            string unitId = Value(v, "unit");
            if (unitId == "" || Session.OwnerOf(unitId) != fromPlayer) { Once("castfix-owner-" + unitId, "Co-op: casting: a request for " + unitId + "'s figures from player " + fromPlayer + " was not answered: not that player's character"); return; }
            if (!InGame || Game.Instance.Player.IsInCombat) return;   // asked again later
            UnitEntityData unit = FindUnit(unitId);
            if (unit == null) return;
            var answer = new Dictionary<string, string> { { "unit", unitId }, { "res", Castfix.EncodeCounts(CastfixCounts(unit, null)) } };
            int n = 0;
            foreach (Spellbook book in unit.Descriptor.Spellbooks)
            {
                if (book == null || book.Blueprint == null) continue;
                string i = n.ToString(System.Globalization.CultureInfo.InvariantCulture);
                answer["b" + i] = book.Blueprint.AssetGuid;
                if (book.Blueprint.Spontaneous) answer["sp" + i] = Castfix.EncodeLevels(CastfixLevelsLeft(book));
                else answer["mem" + i] = Castfix.EncodeSlots(CastfixSlots(book, null));
                n++;
            }
            answer["n"] = n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Session.SendGameTo(fromPlayer, "castfix.state", answer);
            if (_castfixAnswered++ == 0) Log("Co-op: casting: sent " + unit.CharacterName + "'s ability uses and spell slots to player " + fromPlayer + ", who asked for them (first time)");
        }

        /// <summary>Joined copy: the host's figures for one of this player's characters.</summary>
        void CastfixApply(Dictionary<string, string> v)
        {
            string unitId = Value(v, "unit");
            if (!CastfixOn || !IsWelcomedClient || !InGame || unitId == "" || Session.OwnerOf(unitId) != Session.LocalId) return;
            if (Game.Instance.Player.IsInCombat) return;   // a fight began since the ask: the note is watched again
            UnitEntityData unit = FindUnit(unitId);
            if (unit == null) return;
            int uses = 0, prepared = 0, casts = 0, left = 0;
            ApplyingRemote = true;
            try
            {
                var blueprints = new Dictionary<string, BlueprintScriptableObject>(StringComparer.Ordinal);
                Dictionary<string, int> here = CastfixCounts(unit, blueprints), host = Castfix.ParseCounts(Value(v, "res"));
                int oneSided;
                foreach (KeyValuePair<string, int> change in Castfix.CountChanges(host, here, out oneSided))
                {
                    if (change.Value > 0) unit.Descriptor.Resources.Restore(blueprints[change.Key], change.Value);
                    else unit.Descriptor.Resources.Spend(blueprints[change.Key], -change.Value);
                    uses++;
                }
                left += oneSided;

                int n; if (!int.TryParse(Value(v, "n"), out n) || n < 0 || n > 32) n = 0;
                for (int b = 0; b < n; b++)
                {
                    string i = b.ToString(System.Globalization.CultureInfo.InvariantCulture), guid = Value(v, "b" + i);
                    Spellbook book = null;
                    foreach (Spellbook candidate in unit.Descriptor.Spellbooks)
                        if (candidate != null && candidate.Blueprint != null && candidate.Blueprint.AssetGuid == guid) { book = candidate; break; }
                    if (book == null) { left++; continue; }
                    if (book.Blueprint.Spontaneous)
                    {
                        int[] delta = Castfix.LevelChanges(Castfix.ParseLevels(Value(v, "sp" + i)), CastfixLevelsLeft(book));
                        if (delta == null) { left++; continue; }
                        for (int level = 1; level < CastfixLevels && level < delta.Length; level++)
                        {
                            if (delta[level] == 0) continue;
                            if (delta[level] > 0) book.RestoreSpontaneousSlots(level, delta[level]);
                            else
                            {
                                AbilityData any = null;
                                // #459: Spend lowers the level the book records for the spell (GetSpellLevel), not this one:
                                // only a known spell recorded at this level lowers this level.
                                foreach (AbilityData known in book.GetKnownSpells(level))
                                {
                                    if (known == null || known.Blueprint == null) continue;
                                    var candidate = new AbilityData(known.Blueprint, book);
                                    if (book.GetSpellLevel(candidate) == level) { any = candidate; break; }
                                }
                                for (int k = 0; any != null && k < -delta[level]; k++) if (!book.Spend(any, false)) break;
                            }
                            casts++;
                        }
                        int[] after = Castfix.LevelChanges(Castfix.ParseLevels(Value(v, "sp" + i)), CastfixLevelsLeft(book));
                        if (after != null) for (int level = 1; level < after.Length; level++) if (after[level] != 0) left++;
                    }
                    else
                    {
                        var found = new Dictionary<SlotAddr, SpellSlot>();
                        Dictionary<SlotAddr, Castfix.SlotState> mine = CastfixSlots(book, found);
                        int other;
                        foreach (KeyValuePair<SlotAddr, bool> change in Castfix.SlotChanges(Castfix.ParseSlots(Value(v, "mem" + i)), mine, out other))
                        {
                            found[change.Key].Available = change.Value;
                            prepared++;
                        }
                        left += other;
                    }
                }
            }
            finally { ApplyingRemote = false; }
            if (uses + prepared + casts == 0 && left == 0) return;
            _castfixSet++; _castfixChanges += uses + prepared + casts;
            Log("Co-op: casting: " + unit.CharacterName + " set to the host's figures: " + uses + " ability use count(s), " + prepared + " prepared slot(s), " + casts + " level(s) of spontaneous casts"
                + (left > 0 ? "; " + left + " left alone (only on one copy, another spell in the slot, or the game did not take the change)" : ""));
        }

        /// <summary>Test-bot action (in a game): castfix-stats — ok: castfix asked N answered N set N changes N (this copy's counts since start).</summary>
        string CastfixBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "castfix-stats") return null;
            return "ok: castfix " + (CastfixOn ? "on" : "off") + " asked " + _castfixAsked + " answered " + _castfixAnswered + " set " + _castfixSet + " changes " + _castfixChanges;
        }
#else
        void CastfixTick(Session session) { }
        bool CastfixMessage(string topic, Dictionary<string, string> v, int fromPlayer) { return false; }
        string CastfixBotAction(string[] w, Session session) { return null; }
#endif
    }
}
