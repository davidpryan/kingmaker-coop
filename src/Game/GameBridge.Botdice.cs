using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    // Part of GameBridge: test bot actions for the "per-copy combat dice" risks of docs/risks/wiki-systems.md section M
    // (poison doses that stack, a disease's day tick, a permanent result). Test bot only; no hook, no switch.
    //   buff-add <member> <buff guid|name> [times <n>]   host: adds the buff n times (default 1) as the game's own AddBuff does
    //   buffs <member> [name part]                       this copy: every buff of the member, with name and guid (no time left: it differs by a frame between copies)
    // Game members used (all read in Assembly-CSharp.dll 2.1.7b for the other parts that call them, see
    // GameBridge.Buffparams.cs): BuffCollection.AddBuff(BlueprintBuff, UnitEntityData, TimeSpan?), BuffCollection.Enumerable,
    // Buff.Blueprint, ResourcesLibrary.GetBlueprints<T>(), TryGetBlueprint<T>(guid).
    // GUESSED (not run): that a poison or disease is a BlueprintBuff whose name holds "Poison" or "Disease", so a name part finds it.
    public partial class GameBridge
    {
#if !COOP_STUBS
        string BotdiceAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "buff-add" && w[0] != "buffs")) return null;
            if (!InGame) return "fail: not in a game";
            const string usage = "fail: buff-add <member> <buff guid|name> [times <n>]  |  buffs <member> [name part]";
            if (w.Length < 2) return usage;
            UnitEntityData unit = BotUnitOrSpawned(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            if (w[0] == "buffs")
            {
                string part = w.Length > 2 ? w[2] : "";
                var rows = new List<string>();
                foreach (Buff b in unit.Descriptor.Buffs.Enumerable)
                    if (b != null && b.Blueprint != null && (part == "" || (b.Blueprint.name ?? "").IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0))
                        rows.Add(b.Blueprint.name + " " + b.Blueprint.AssetGuid);
                rows.Sort(StringComparer.Ordinal);
                return "ok: " + unit.CharacterName + " has " + rows.Count + " buff(s)" + (part != "" ? " named like '" + part + "'" : "") + " here" + (rows.Count > 0 ? ": " + string.Join(", ", rows.ToArray()) : "");
            }
            if (session == null || session.Mode == SessionMode.Client) return "fail: buff-add is for the host (the joined copy gets the host's buffs)";
            if (w.Length < 3) return usage;
            int times = 1;
            if (w.Length > 3) { if (w.Length != 5 || w[3] != "times" || !int.TryParse(w[4], out times) || times < 1 || times > 10) return usage + " (times 1 to 10)"; }
            BlueprintBuff bp = null;
            if (w[2].Length == 32 && w[2].All(Uri.IsHexDigit)) bp = ResourcesLibrary.TryGetBlueprint<BlueprintBuff>(w[2].ToLowerInvariant());
            else
            {
                var hits = new List<BlueprintBuff>();
                foreach (BlueprintBuff c in ResourcesLibrary.GetBlueprints<BlueprintBuff>())
                    if (c != null && c.name != null && c.name.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) >= 0) hits.Add(c);
                BlueprintBuff exact = hits.FirstOrDefault(c => string.Equals(c.name, w[2], StringComparison.OrdinalIgnoreCase));
                if (exact != null) bp = exact;
                else if (hits.Count == 1) bp = hits[0];
                else
                {
                    hits.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
                    return "fail: " + hits.Count + " buff blueprints named like '" + w[2] + "'" + (hits.Count > 0 ? "; give the guid: " + string.Join(", ", hits.Take(12).Select(c => c.name + " " + c.AssetGuid).ToArray()) : "");
                }
            }
            if (bp == null) return "fail: no buff blueprint '" + w[2] + "'";
            int before = unit.Descriptor.Buffs.Enumerable.Count(b => b != null && b.Blueprint == bp);
            for (int i = 0; i < times; i++) unit.Descriptor.Buffs.AddBuff(bp, unit, (TimeSpan?)null);
            int after = unit.Descriptor.Buffs.Enumerable.Count(b => b != null && b.Blueprint == bp);
            return "ok: " + unit.CharacterName + " given " + bp.name + " " + bp.AssetGuid + " x" + times + "; instances " + before + " -> " + after;
        }
#else
        string BotdiceAction(string[] w, Session session) { return null; }
#endif
    }
}
