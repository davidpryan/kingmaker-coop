using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop.Net;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botcurse" part (docs/risks/COVERAGE.md "curse tiers on d20 rolls", walkthrough-late item 7).
    // Test bot only: nothing here runs for players, sends a message or installs a hook. Compiled against the 2.1.7b dlls
    // in a cloud container; NEVER RUN IN THE GAME.
    //
    //   buff-apply <unit> <blueprint name> [dc <n>]   host: gives the unit the buff of exactly that blueprint name (as the
    //                                        game's own AddBuff does, no caster, permanent), e.g. LanternKingCurseBuffStack1;
    //                                        its DC is 11 (AbilityParams.Empty) unless "dc n": then it is added under a
    //                                        context whose Params.DC is n (a buff's own round save, src/Buffapply.cs)
    //   buff-drop <unit> <name part|guid>    host: removes the first buff whose name has that part (or of that guid)
    //   buff-list <unit> [name part]         THIS copy: the unit's buffs by name, sorted (only those with the part, if given)
    //
    // The wiki's chapter-7 curse (10-40% of your d20 rolls come up 1, tiers by objective) is the Lantern King's curse:
    // LanternKingCursePartyEffectBuffStack1..4 (ModifyD20 and the damage, BAB, save, HP and spell-level changes) and
    // LanternKingCurseEnemiesEffectBuffStack1..4 (ModifyD20, a chance of a 20), read from the blueprint dump of 2026-12-08.
    // The scenario gives a member those buffs and checks that both copies list the same.
    public partial class GameBridge
    {
#if !COOP_STUBS
        string BotcurseAction(string[] w, Session session)
        {
            if (w[0] != "buff-apply" && w[0] != "buff-drop" && w[0] != "buff-list") return null;
            if (w.Length < 2 || w[0] != "buff-list" && w.Length < 3) return "fail: " + w[0] + " <unit> " + (w[0] == "buff-list" ? "[name part]" : w[0] == "buff-apply" ? "<blueprint name>" : "<name part>");
            if (!InGame) return "fail: not in a game";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            try
            {
                if (w[0] == "buff-list") return BotcurseList(unit, w.Length > 2 ? w[2] : null);
                if (session == null || session.Mode != SessionMode.Host) return "fail: " + w[0] + " is for the host";
                if (w[0] == "buff-apply")
                {
                    Buffapply.Words words = Buffapply.Read(w);
                    return words.Error ?? BotcurseApply(unit, words.Name, words.Dc);
                }
                return BotcurseDrop(unit, w[2]);
            }
            catch (Exception ex)
            {
                Log("Co-op: test bot: " + w[0] + " threw " + ex);
                return "fail: " + w[0] + " threw " + ex.GetType().Name + ": " + ex.Message;
            }
        }

        static string BotcurseList(UnitEntityData unit, string part)
        {
            var names = new List<string>();
            foreach (Buff b in unit.Descriptor.Buffs.Enumerable)
                if (b != null && b.Blueprint != null && (part == null || b.Blueprint.name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0)) names.Add(b.Blueprint.name);
            names.Sort(StringComparer.Ordinal);
            return "ok: " + unit.CharacterName + " buffs " + (names.Count == 0 ? "none" : string.Join(" ", names.ToArray()));
        }

        string BotcurseApply(UnitEntityData unit, string name, int dc)
        {
            BlueprintBuff found = null;
            foreach (BlueprintBuff b in ResourcesLibrary.GetBlueprints<BlueprintBuff>())
                if (b != null && b.name == name) { found = b; break; }
            if (found == null) return "fail: no buff blueprint named '" + name + "'";
            Buff added;
            if (dc > 0)
            {
                // as BuffparamsAdd: a parent context carrying the numbers; the buff's context takes its Params from it
                if (!BuffparamsLookup()) return "fail: this game build has no MechanicsContext.m_Params/SpellLevel; buff-apply cannot set a dc";
                var parent = new Kingmaker.UnitLogic.Mechanics.MechanicsContext(unit, unit.Descriptor, found, null, null);
                _buffparamsParamsField.SetValue(parent, new Kingmaker.UnitLogic.Abilities.AbilityParams { DC = dc });
                added = unit.Descriptor.Buffs.AddBuff(found, parent, (TimeSpan?)null);
            }
            else added = unit.Descriptor.Buffs.AddBuff(found, unit, (TimeSpan?)null, (Kingmaker.UnitLogic.Abilities.AbilityParams)null);
            Session.MarkStoryChanged();
            if (added == null) return "skip: the game gave " + unit.CharacterName + " no " + name + " (immune or refused)";
            int hasDc = added.Context != null && added.Context.Params != null ? added.Context.Params.DC : -1;
            return (dc > 0 && hasDc != dc ? "fail: " : "ok: ") + unit.CharacterName + " now has " + name + " (its DC " + hasDc + (dc > 0 ? ", wanted " + dc : ", the default") + ")";
        }

        string BotcurseDrop(UnitEntityData unit, string part)
        {
            Buff buff = unit.Descriptor.Buffs.Enumerable.FirstOrDefault(IsBotcurseNamed(part));
            if (buff == null) return "skip: " + unit.CharacterName + " has no buff named like '" + part + "'";
            string name = buff.Blueprint.name;
            buff.Remove();
            return "ok: removed " + name + " from " + unit.CharacterName;
        }

        static Func<Buff, bool> IsBotcurseNamed(string part)
        {
            return new BotcurseNamed { Part = part }.Test;
        }

        sealed class BotcurseNamed
        {
            public string Part;
            public bool Test(Buff b)
            {
                if (b == null || b.Blueprint == null) return false;
                if (Part.Length == 32 && string.Equals(b.Blueprint.AssetGuid, Part, StringComparison.OrdinalIgnoreCase)) return true;   // a guid, as "buff" takes
                return b.Blueprint.name.IndexOf(Part, StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }
#endif
    }
}
