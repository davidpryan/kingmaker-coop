using System;
using System.Collections.Generic;
using System.Linq;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Mechanics;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "combatcheck" part (step 1 of #368, #324 item 1, #216 step 3; switch "combatcheck", on
    // by default, report only). The texts are built by the game-free src/Combatprint.cs (formats there).
    //
    // The state summary gets:
    //   info.areas                  every live area effect in Game.State.AreaEffects: blueprint name, caster, end round,
    //                               units inside (#368: each copy spawns, times and fills its own)
    //   info.party.<who>.bufft      each party member's buffs (those MatchBuffs compares) with rank and end round
    //                               (#324 item 1: a buff both copies have keeps each copy's own rolled duration and stack)
    //   info.party.<who>.buffc      the same buffs with their caster (#324 item 1: a copied buff's caster is the target)
    //   info.party.<who>.stealth    UnitState.IsInStealth (#216 step 3: shows a difference with "stealthhost" off too)
    //   info.party.<who>.negl       negative levels, UnitPartNegativeLevels.Count (public get; #324 item 4: RuleDrainEnergy
    //                               rolls and adds them on each copy; measured here before anything is made the host's)
    // <who> as AuditPartyKeys builds it (CastcheckParty). "info." keys are listed with both values when they have
    // differed in two checks in a row, never counted as a difference, never corrected, never a reason to reload.
    // Unlike the casting keys they are not masked in combat: combat is when they matter, and end rounds (not the time
    // left) keep a value steady while it lasts. Cost: one pass over the party's buffs and the area effects per state
    // check (every 5 s); the texts list at most Combatprint.MaxShown entries per key (a hash covers the rest).
    //
    // Game members used (2.1.7b member lists and IL; nothing here has run in the game):
    // - PersistentState.AreaEffects (EntityPool<AreaEffectEntityData>, enumerable); AreaEffectEntityData public
    //   Blueprint, Context, IsEnded, UnitsInside; private m_CreationTime (TimeSpan) and m_Duration (TimeSpan?), read by
    //   reflection (owner "combatcheck"): AreaEffectsController.Spawn passes TimeController.GameTime as the creation
    //   time (IL), so creation + duration is the game time it ends; no duration: until its caster ends it ("perm").
    // - Buff.EndTime, IsPermanent, Context (MechanicsContext.MaybeCaster), Fact.GetRank(), Blueprint.
    // - UnitDescriptor.State.IsInStealth (public get).
    // GUESSED: that m_CreationTime is never changed after the constructor (only its constructor and the save write it,
    // as far as the member list shows).
    public partial class GameBridge
    {
#if !COOP_STUBS
        static System.Reflection.FieldInfo _combatcheckCreated, _combatcheckDuration;
        static bool _combatcheckLooked;

        static bool CombatcheckLookup()
        {
            if (!_combatcheckLooked)
            {
                _combatcheckLooked = true;
                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                _combatcheckCreated = typeof(AreaEffectEntityData).GetField("m_CreationTime", flags);
                _combatcheckDuration = typeof(AreaEffectEntityData).GetField("m_Duration", flags);
            }
            return _combatcheckCreated != null && _combatcheckDuration != null;
        }

        /// <summary>#324 item 2: early leaves of this joined copy (report only; see CombatLeaves).</summary>
        readonly CombatLeaves _combatLeaves2 = new CombatLeaves();

        /// <summary>From MatchCombat on a joined copy, before it corrects: counts and logs an early leave here.</summary>
        void CombatcheckLeave(UnitEntityData unit, string hostId, bool hostIn)
        {
            if (!FeatureSwitches.On(FeatureSwitches.CombatCheck) || Session == null || Session.Mode != SessionMode.Client) return;
            if (!_combatLeaves2.Note(hostId, hostIn, unit.IsInCombat)) return;
            if (_combatLeaves2.Early <= 20 || _combatLeaves2.Early % 100 == 0)
                Log("Co-op: combat check (report only): " + unit.CharacterName + " left the fight on this copy while the host still has it in combat; put back (" + _combatLeaves2.Early + " this session" + (unit.Descriptor.State.IsConscious ? "" : ", unconscious") + ")");
        }

        /// <summary>The state summary's combat keys (see the top of this file). Nothing when the switch is off.</summary>
        void CombatcheckDigestKeys(Dictionary<string, string> d)
        {
            if (!FeatureSwitches.On(FeatureSwitches.CombatCheck)) return;
            try { d[Combatprint.AreasKey] = Combatprint.Areas(CombatcheckAreas()); }
            catch (Exception ex) { Once("combatcheck-areas", "Co-op: area effects could not be read for the state check: " + ex.Message); }
            try
            {
                foreach (KeyValuePair<string, UnitEntityData> member in CastcheckParty())
                {
                    string key = Combatprint.PartyPrefix + member.Key;
                    UnitEntityData unit = member.Value;
                    d[key + Combatprint.StealthEnd] = Combatprint.Stealth(unit.Descriptor.State.IsInStealth);
                    var negative = unit.Get<Kingmaker.UnitLogic.Parts.UnitPartNegativeLevels>();   // #324 item 4, report only
                    d[key + Combatprint.NegLevelsEnd] = Combatprint.NegLevels(negative != null ? negative.Count : 0);
                    if (unit.Descriptor.State.IsDead) continue;   // the dead keep no buffs that corrections send
                    List<Combatprint.BuffEntry> buffs = CombatcheckBuffs(unit);
                    d[key + Combatprint.BuffEndsEnd] = Combatprint.BuffEnds(buffs);
                    d[key + Combatprint.BuffCastersEnd] = Combatprint.BuffCasters(buffs);
                }
            }
            catch (Exception ex) { Once("combatcheck-party", "Co-op: buffs and stealth could not be read for the state check: " + ex.Message); }
        }

        List<Combatprint.AreaEntry> CombatcheckAreas()
        {
            var list = new List<Combatprint.AreaEntry>();
            bool times = CombatcheckLookup();
            if (!times) Once("combatcheck-lookup", "Co-op: an area effect's end time cannot be read in this game version; area effects are compared without it");
            foreach (AreaEffectEntityData area in Game.Instance.State.AreaEffects)
            {
                if (area == null || area.IsEnded) continue;
                double end = -1;
                if (times)
                {
                    object created = _combatcheckCreated.GetValue(area), duration = _combatcheckDuration.GetValue(area);
                    if (created is TimeSpan && duration is TimeSpan) end = ((TimeSpan)created + (TimeSpan)duration).TotalSeconds;   // a null TimeSpan? boxes to null: "perm"
                }
                MechanicsContext context = area.Context;
                list.Add(new Combatprint.AreaEntry
                {
                    Name = area.Blueprint != null ? area.Blueprint.name : "",
                    Caster = context != null && context.MaybeCaster != null ? AuditBlueprintName(context.MaybeCaster) : "",
                    EndSeconds = end,
                    Inside = area.UnitsInside.Count(),
                });
            }
            return list;
        }

        /// <summary>The member's buffs MatchBuffs compares (SkipBuff left out), with rank, end and caster.</summary>
        static List<Combatprint.BuffEntry> CombatcheckBuffs(UnitEntityData unit)
        {
            var list = new List<Combatprint.BuffEntry>();
            foreach (Buff buff in unit.Descriptor.Buffs.Enumerable)
            {
                if (buff == null || buff.Blueprint == null || SkipBuff(buff.Blueprint)) continue;
                UnitEntityData caster = buff.Context != null ? buff.Context.MaybeCaster : null;
                list.Add(new Combatprint.BuffEntry
                {
                    Name = buff.Blueprint.name,
                    Rank = buff.GetRank(),
                    EndSeconds = buff.IsPermanent ? -1 : buff.EndTime.TotalSeconds,
                    Caster = caster == null ? Combatprint.NoCaster : caster == unit ? Combatprint.Self : AuditBlueprintName(caster),
                });
            }
            return list;
        }

        /// <summary>
        /// Test-bot actions (in a game):
        ///   combat-print areas | &lt;member&gt;   ok: the texts this copy puts in the state check (for "expect-same"):
        ///                                     areas: "areas &lt;text&gt;"; a member: "stealth &lt;s&gt; bufft &lt;text&gt; | buffc &lt;text&gt;"
        ///   combat-notes                      the newest state check's notes for these keys, per kind, with how many
        ///                                     differ only by a round of clock ("ok:" always: it measures, it does not judge)
        /// </summary>
        string CombatcheckBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "combat-print" && w[0] != "combat-notes")) return null;
            if (!InGame) return "fail: not in a game";
            if (w[0] == "combat-notes")
            {
                if (session == null || session.Mode != SessionMode.Client) return "skip: combat-notes reads a joined copy's state check";
                return "ok: " + Combatprint.Summary(session.LastStateNotes) + " | early leaves here " + _combatLeaves2.Early;
            }
            if (w.Length < 2) return "fail: combat-print needs areas or a party member";
            if (w[1] == "areas")
            {
                List<Combatprint.AreaEntry> areas = CombatcheckAreas();
                return "ok: areas " + Combatprint.Areas(areas) + " | " + areas.Count + " live";
            }
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member " + w[1];
            List<Combatprint.BuffEntry> buffs = CombatcheckBuffs(unit);
            var negative = unit.Get<Kingmaker.UnitLogic.Parts.UnitPartNegativeLevels>();
            return "ok: stealth " + Combatprint.Stealth(unit.Descriptor.State.IsInStealth) + " negl " + Combatprint.NegLevels(negative != null ? negative.Count : 0) + " bufft " + Combatprint.BuffEnds(buffs) + " | buffc " + Combatprint.BuffCasters(buffs);
        }
#else
        string CombatcheckBotAction(string[] w, Session session) { return null; }
        void CombatcheckLeave(Kingmaker.EntitySystem.Entities.UnitEntityData unit, string hostId, bool hostIn) { }
#endif
    }
}
