using System;
using System.Collections.Generic;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "npccheck" part (game data scan row 5, switch "npccheck", report only). The texts are made by
    // the game-free src/Npccheck.cs (formats there). Game members used (2.1.7b, read in the cloud from the test copy's
    // Assembly-CSharp.dll; nothing here has run in the game): Game.State.Units, UnitEntityData.IsInGame,
    // .IsPlayerFaction, .Blueprint (BlueprintUnit.Faction), .Descriptor.Faction, .Descriptor.State.IsDead.
    // Cost: one pass over the area's units per state check (every 5 s), no allocation beyond the two lists.
    public partial class GameBridge
    {
#if !COOP_STUBS
        List<Npccheck.Unit> NpccheckUnits()
        {
            var list = new List<Npccheck.Unit>();
            Game game = Game.Instance;
            if (game == null || game.State == null) return list;
            foreach (UnitEntityData u in game.State.Units)
            {
                if (u == null || u.Descriptor == null) continue;
                list.Add(new Npccheck.Unit
                {
                    HostId = HostId(u),
                    Blueprint = AuditBlueprintName(u),
                    Faction = u.Descriptor.Faction != null ? u.Descriptor.Faction.name : "",
                    OwnFaction = u.Blueprint != null && u.Blueprint.Faction != null ? u.Blueprint.Faction.name : "",
                    InGame = u.IsInGame,
                    Party = u.IsPlayerFaction,
                    Dead = u.Descriptor.State.IsDead,
                });
            }
            return list;
        }

        /// <summary>The state summary's info.npcs.* keys (see src/Npccheck.cs). Nothing when the switch is off.</summary>
        void NpccheckDigestKeys(Dictionary<string, string> d)
        {
            if (!FeatureSwitches.On(FeatureSwitches.NpcCheck)) return;
            try
            {
                List<Npccheck.Unit> units = NpccheckUnits();
                d[Npccheck.OutKey] = Npccheck.Out(units);
                d[Npccheck.SideKey] = Npccheck.Side(units);
            }
            catch (Exception ex) { Once("npccheck", "Co-op: other units' hidden state and sides could not be read for the state check: " + ex.Message); }
        }

        /// <summary>Test bot: "npc-print" (ok: the two texts this copy puts in the state check, for expect-same).</summary>
        string NpccheckBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "npc-print") return null;
            if (!InGame) return "fail: not in a game";
            return "ok: " + Npccheck.Line(NpccheckUnits());
        }
#else
        void NpccheckDigestKeys(Dictionary<string, string> d) { }
        string NpccheckBotAction(string[] w, Session session) { return null; }
#endif
    }
}
