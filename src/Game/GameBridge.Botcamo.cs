using System;
using System.Collections.Generic;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Controllers.Rest;
using Kingmaker.Controllers.Rest.Special;
using Kingmaker.Controllers.Rest.State;
using Kingmaker.EntitySystem.Entities;
using CultureInfo = System.Globalization.CultureInfo;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botcamo" part. Test bot only, read-only: nothing here runs for players, sends a message or
    // installs a hook. Docs/risks/COVERAGE.md entry 3: the camp's camouflage (Stealth) roll and the Amiri/Valerie
    // first-battle bonuses were not compared between the copies.
    //
    //   camp-camo      any copy: one line "ok: camo ..." with, from the game's own members: the camp's builders (the "camouflage"
    //                  role; the console UI's RestRoleCamouflageVm names StatType 42 = SkillStealth) with each one's Stealth
    //                  value, the last RestController.Status.BuildingCheck (stat, DC, roll, passed) and ConcealmentBonusPercent,
    //                  WasBuilding / BuildingSuccess / BuildingCriticalFail, SpecialBlendIntoTheNight, and each special-role
    //                  member's CampingSpecialAbility (the Amiri / Valerie style camp abilities), then "party" with every
    //                  party member's Stealth (the same on all copies at any time). RestController.Status is
    //                  null while no camp has run on this copy ("status none"). Words for "expect-same camo".
    //                  Nothing is changed, no dice are rolled.
    //                  The builder and special lists come from CampingState, which is the host's alone until the
    //                  camp's save: a player sets camp jobs only in the camp screen, which opens on the host, and every
    //                  camp's end hands the host's save to the others (AfterRestStop). The bot's camp-role sets them on the
    //                  host before a camp, so a joined copy shows its old lists until then (seen on the PC 2026-12-08:
    //                  host "builders Valerie:stealth-15", client "builders none" before the camp). Compare them after.
    // Game members (IL, 2026-12-08, not run): CampingState.Builders / IsBuilder(unit, RestStatus) / IsSpecial,
    // RestController.Status (public field), RestStatus.BuildingCheck (RuleSkillCheck: StatType, DC, RollResult, IsPassed,
    // StatValue), ConcealmentBonusPercent, SpecialBlendIntoTheNight, WasBuilding, BuildingSuccess, BuildingCriticalFail,
    // CampingSpecialAbility.Get(BlueprintUnit); CharacterStats.SkillStealth.ModifiedValue.
    public partial class GameBridge
    {
        string BotcamoAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "camp-camo") return null;
#if COOP_STUBS
            return "fail: not in the stand-in game";
#else
            if (session == null) return "fail: no session";
            if (!InGame) return "fail: not in a game (loading?)";
            try { return BotcamoReport(); }
            catch (Exception ex) { Log("Bot camp-camo threw " + ex); return "fail: camp-camo threw " + ex.GetType().Name + ": " + ex.Message; }
#endif
        }

#if !COOP_STUBS
        static string BotcamoWord(string s) { return string.IsNullOrEmpty(s) ? "-" : s.Replace(' ', '_').Replace(',', ';').Replace('|', '/'); }

        string BotcamoReport()
        {
            Game game = Game.Instance;
            CampingState camping = game.Player.Camping;
            if (camping == null) return "fail: no camping state";
            RestStatus status = game.RestController != null ? game.RestController.Status : null;
            var inv = CultureInfo.InvariantCulture;
            var builders = new List<string>(); var special = new List<string>(); var party = new List<string>();
            foreach (UnitEntityData unit in game.Player.Party)
            {
                if (unit == null) continue;
                party.Add(BotcamoWord(unit.CharacterName) + ":stealth" + unit.Stats.SkillStealth.ModifiedValue.ToString(inv));
                if (camping.IsBuilder(unit, null)) builders.Add(BotcamoWord(unit.CharacterName) + ":stealth" + unit.Stats.SkillStealth.ModifiedValue.ToString(inv));
                if (camping.IsSpecial(unit, null))
                {
                    CampingSpecialAbility a = CampingSpecialAbility.Get(unit.Blueprint);
                    special.Add(BotcamoWord(unit.CharacterName) + ":" + (a == null ? "none" : BotcamoWord(a.name)));
                }
            }
            string text = "camo builders " + (builders.Count == 0 ? "none" : string.Join(",", builders.ToArray()))
                + " special " + (special.Count == 0 ? "none" : string.Join(",", special.ToArray()))
                + " party " + (party.Count == 0 ? "none" : string.Join(",", party.ToArray()));
            if (status == null) text += " status none";
            else
            {
                var check = status.BuildingCheck;
                text += " status yes building " + (status.WasBuilding ? 1 : 0) + " success " + (status.BuildingSuccess ? 1 : 0) + " critfail " + (status.BuildingCriticalFail ? 1 : 0)
                    + " check " + (check == null ? "none" : check.StatType + "/dc" + check.DC.ToString(inv) + "/roll" + check.RollResult.ToString(inv) + "/stat" + check.StatValue.ToString(inv) + "/passed" + (check.IsPassed ? 1 : 0))
                    + " conceal " + status.ConcealmentBonusPercent.ToString(inv) + " blend " + (status.SpecialBlendIntoTheNight ? 1 : 0);
            }
            Log("Bot camp-camo: " + text);
            return "ok: " + text;
        }
#endif
    }
}
