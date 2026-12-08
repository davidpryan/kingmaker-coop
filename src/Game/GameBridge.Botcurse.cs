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
    //   buff-apply <unit> <blueprint name>   host: gives the unit the buff of exactly that blueprint name (as the game's
    //                                        own AddBuff does, no caster, permanent), e.g. LanternKingCurseBuffStack1
    //   buff-drop <unit> <name part>         host: removes the first buff whose name has that part
    //   buff-list <unit> [name part]         THIS copy: the unit's buffs by name, sorted (only those with the part, if given)
    //
    // The wiki's chapter-7 curse (40% of your d20 rolls auto-miss, tiers by objective) has no blueprint named for it in the
    // game's blueprint list (checked 2026-12-08, 74,038 names): its effect is not a buff or feature named "curse". The
    // Lantern King's curse stacks (LanternKingCurseBuffStack1..4) are the nearest named, stacked, roll-affecting curse, so
    // the scenario uses them to check that a curse buff and its tier changes reach both copies the same.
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
                return w[0] == "buff-apply" ? BotcurseApply(unit, w[2]) : BotcurseDrop(unit, w[2]);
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

        string BotcurseApply(UnitEntityData unit, string name)
        {
            BlueprintBuff found = null;
            foreach (BlueprintBuff b in ResourcesLibrary.GetBlueprints<BlueprintBuff>())
                if (b != null && b.name == name) { found = b; break; }
            if (found == null) return "fail: no buff blueprint named '" + name + "'";
            Buff added = unit.Descriptor.Buffs.AddBuff(found, unit, (TimeSpan?)null, (Kingmaker.UnitLogic.Abilities.AbilityParams)null);
            Session.MarkStoryChanged();
            return added != null ? "ok: " + unit.CharacterName + " now has " + name : "skip: the game gave " + unit.CharacterName + " no " + name + " (immune or refused)";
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
            public bool Test(Buff b) { return b != null && b.Blueprint != null && b.Blueprint.name.IndexOf(Part, StringComparison.OrdinalIgnoreCase) >= 0; }
        }
#endif
    }
}
