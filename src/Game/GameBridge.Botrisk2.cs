#if !COOP_STUBS
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using UnityEngine;
using KingmakerCoop.Net;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botrisk2" part. Test bot only; nothing here runs for players, sends a message of its
    // own or installs a hook. Three small actions for the risk scenarios of docs/risks/COVERAGE.md (middle chapters):
    //
    //   buff-on <member|spawned> <buff name part|guid> [rounds]   (host) as "buff", but also on the unit last spawned
    //                                           (an enemy for size-change); the others get it with the buff corrections
    //   unit-look <member|spawned>              on this copy: size class, corpulence (the size scale), position; the
    //                                           answer is the same text on every copy when they agree (expect-same look)
    //   stat-look <member|spawned>              on this copy: the six attributes as modified now (crown +6, buffs), as
    //                                           "str 10 dex 12 con ... cha 18" (expect-same str 12)
    //   strand <member> <metres>                (host) puts one party member that far behind the main character,
    //                                           on the navmesh, as a unit that lagged behind a map exit or a portal
    //
    // Game members used (2.1.7b, read from the IL on 2026-12-07): UnitEntityData.Corpulence (float), .Position,
    // .Descriptor.State.Size (Size enum), UnitDescriptor.Buffs.AddBuff(BlueprintBuff, UnitEntityData, TimeSpan?),
    // ObstacleAnalyzer.GetDeepNavmeshPoint(Vector3, float) (used by the other bot parts). Nothing here has run in the game.
    public partial class GameBridge
    {
#if !COOP_STUBS
        /// <summary>Bot actions of this part; null when the words are not one of them.</summary>
        string Botrisk2BotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "buff-on" && w[0] != "unit-look" && w[0] != "stat-look" && w[0] != "strand")) return null;
            if (!InGame) return "fail: not in a game";
            var inv = CultureInfo.InvariantCulture;
            if (w[0] == "unit-look")
            {
                if (w.Length != 2) return "fail: unit-look <member|spawned>";
                UnitEntityData seen = BotUnitOrSpawned(w[1]);
                if (seen == null) return "fail: no unit '" + w[1] + "' here" + (w[1] == "spawned" ? " (nothing spawned on this copy, or not in the area)" : "");
                Vector3 p = seen.Position;
                return "ok: look " + seen.CharacterName + " size " + seen.Descriptor.State.Size + " corpulence " + seen.Corpulence.ToString("0.00", inv)
                    + " at " + p.x.ToString("0", inv) + " " + p.z.ToString("0", inv);
            }
            if (w[0] == "stat-look")
            {
                if (w.Length != 2) return "fail: stat-look <member|spawned>";
                UnitEntityData who = BotUnitOrSpawned(w[1]);
                if (who == null) return "fail: no unit '" + w[1] + "' here";
                var st = who.Descriptor.Stats;
                return "ok: " + who.CharacterName + " str " + st.Strength.ModifiedValue + " dex " + st.Dexterity.ModifiedValue + " con " + st.Constitution.ModifiedValue
                    + " int " + st.Intelligence.ModifiedValue + " wis " + st.Wisdom.ModifiedValue + " cha " + st.Charisma.ModifiedValue;
            }
            if (session.Mode == SessionMode.Client) return "fail: only the host does this (the joined copies get the result with the host's corrections)";
            if (w[0] == "strand")
            {
                float metres;
                if (w.Length != 3 || !float.TryParse(w[2], NumberStyles.Float, inv, out metres) || metres < 1f || metres > 200f) return "fail: strand <member> <metres 1 to 200>";
                UnitEntityData member = BotUnit(w[1]);
                UnitEntityData lead = Game.Instance.Player.MainCharacter.Value;
                if (member == null || lead == null) return "fail: no party member '" + w[1] + "'";
                if (member == lead) return "fail: " + member.CharacterName + " is the main character; name another member";
                Vector3 back = -lead.OrientationDirection; back.y = 0;
                back = back.sqrMagnitude < 0.01f ? new Vector3(-1, 0, 0) : back.normalized;
                Vector3 spot = Kingmaker.View.ObstacleAnalyzer.GetDeepNavmeshPoint(lead.Position + back * metres, 1.5f);
                member.CombatState.PreventAttacksOfOpporunityNextFrame = true;
                member.Position = spot;
                return "ok: " + member.CharacterName + " put " + (member.Position - lead.Position).magnitude.ToString("0", inv) + " m from " + lead.CharacterName + " (asked " + metres.ToString("0", inv) + ")";
            }
            // buff-on
            if (w.Length < 3 || w.Length > 4) return "fail: buff-on <member|spawned> <buff name part|guid> [rounds]";
            UnitEntityData unit = BotUnitOrSpawned(w[1]);
            if (unit == null) return "fail: no unit '" + w[1] + "' here" + (w[1] == "spawned" ? " (nothing spawned on this copy, or not in the area)" : "");
            int rounds = Confusebot.Rounds(w.Length > 3 ? w[3] : null);
            if (rounds < 0) return "fail: rounds 1 to 100";
            BlueprintBuff bp = w[2].Length == 32 ? ResourcesLibrary.TryGetBlueprint<BlueprintBuff>(w[2].ToLowerInvariant()) : null;
            if (bp == null)
            {
                List<BlueprintBuff> all = ResourcesLibrary.GetBlueprints<BlueprintBuff>().Where(b => b != null).ToList();
                string why;
                int i = Confusebot.Pick(all.Select(b => b.name).ToList(), w[2], out why);
                if (i < 0) return why;
                bp = all[i];
            }
            var buff = unit.Descriptor.Buffs.AddBuff(bp, (UnitEntityData)null, (TimeSpan?)TimeSpan.FromSeconds(rounds * Confusebot.RoundSeconds));
            if (buff == null) return "fail: the game did not add " + bp.name + " to " + unit.CharacterName + " (immune, or it does not stack)";
            return "ok: " + bp.name + " " + bp.AssetGuid + " on " + unit.CharacterName + " for " + rounds + " round(s); look " + unit.Descriptor.State.Size + " " + unit.Corpulence.ToString("0.00", inv);
        }
#else
        string Botrisk2BotAction(string[] w, Session session) { return null; }
#endif
    }
}
