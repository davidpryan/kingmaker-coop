using System;
using System.Collections.Generic;
using Kingmaker;
using Kingmaker.AreaLogic.SummonPool;
using Kingmaker.Blueprints;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Entities;

namespace KingmakerCoop
{
    // Part of GameBridge: the test bot's word for the "timing" risk rows (docs/risks/walkthrough-middle.md item 5 addendum,
    // Hour of Rage). Test bot only; nothing here runs for players, sends a message or installs a hook.
    //
    //   kill-pool <pool>[|<pool>...]   host: kills every living member of each summon pool named (exact name, else the first
    //                                  by name holding the part), in the order given, in ONE frame. The Hour of Rage area
    //                                  (BrevoyBorderlandsOutdoor) decides its branch in UnitDeathTrigger and SummonPoolTrigger
    //                                  lists by counting the living allied Brevoy groups (SummonPoolUnitsCount of
    //                                  FirstBrevoyGroup, SecondBrevoyGroup, ThirdBrevoyGroup) when an enemy dies: killing the
    //                                  allies and then the enemy in one frame is the case where a joined copy, which gets both
    //                                  deaths from the host's corrections, may count in another order than the host did.
    //                                  Refused until a `backup-save` of this run has finished (it changes the story).
    //
    // Game members (all already used by other parts that build against 2.1.7b): SummonPoolsManager.HasPool/GetPool,
    // ISummonPool.Units, UnitEntityData.Descriptor.State.IsDead, GameHelper.KillUnit(unit, killer, bool) (GameBridge.cs
    // kill-enemy), PoolsyncPick (GameBridge.Poolsync.cs). Never run in the game (written 2026-12-08).
    public partial class GameBridge
    {
#if !COOP_STUBS
        string BotTimingAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "kill-pool") return null;
            if (!InGame) return "fail: not in a game";
            if (session == null || session.Mode != SessionMode.Host) return "fail: kill-pool is for the host (the joined copy gets the deaths by the host's corrections)";
            if (_botgiveBackupWriting != null) return "fail: the backup save is still being written; wait a few seconds";
            if (_botgiveBackupName == null) return "fail: kill-pool changes the story for good; first `H backup-save <name>` in this run and wait for it";
            if (w.Length < 2) return "fail: kill-pool <pool>[|<pool>...]";
            UnitEntityData main = Game.Instance.Player.MainCharacter.Value;
            var manager = Game.Instance.SummonPools;
            var said = new List<string>();
            int total = 0;
            foreach (string part in w[1].Split('|'))
            {
                if (part.Length == 0) continue;
                BlueprintSummonPool pool = PoolsyncPick<BlueprintSummonPool>(part);
                if (pool == null) { said.Add(part + ": no such pool"); continue; }
                if (!manager.HasPool(pool)) { said.Add(pool.name + ": not in this area"); continue; }
                var living = new List<UnitEntityData>();
                foreach (UnitEntityData u in manager.GetPool(pool).Units)
                    if (u != null && u.IsInGame && !u.Descriptor.State.IsDead) living.Add(u);
                foreach (UnitEntityData u in living) GameHelper.KillUnit(u, main, false);
                total += living.Count;
                said.Add(pool.name + " " + living.Count);
            }
            Session.MarkStoryChanged();
            Log("Co-op: test bot: kill-pool killed " + total + " in one frame: " + string.Join(", ", said.ToArray()));
            return (total > 0 ? "ok: killed " : "skip: no living member in the pools named; killed ") + total + " (" + string.Join(", ", said.ToArray()) + ")";
        }
#else
        string BotTimingAction(string[] w, Session session) { return null; }
#endif
    }
}
