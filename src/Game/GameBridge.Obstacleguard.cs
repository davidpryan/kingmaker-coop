using System;
using System.Collections.Generic;
using Kingmaker.View;

namespace KingmakerCoop
{
    // Thread "obstacleguard" (switch "obstacleguard"), the game part; the rule is src/Obstacleguard.cs.
    // Read in the IL of 2.1.7b (ikdasm of Assembly-CSharp, 2026-12-17; not yet seen running with this guard):
    // - private static void ObstaclesHelper.TryConnectUnits(UnitMovementAgentBase o1, UnitMovementAgentBase o2), 208 bytes,
    //   returns nothing. IL_0040..IL_0056: o1.Unit (dup/brtrue: C# ?.) .EntityData (UnitEntityView.get_EntityData, no check)
    //   .Descriptor (callvirt get_Descriptor: throws on a null EntityData at IL_0051) .Faction; the same for o2 at IL_006d.
    //   Earlier returns: o1 == o2, either null (UnityEngine.Object equality), GroupingForbidden (Unit == null by Unity
    //   equality, WantsToMove, Unit.IsProne), either !ConnectedToObstacles. After the faction test: MarkContacts/MergeGroups.
    // - Callers: ObstaclesHelper.RemoveFromGroup (pairs i<j of the old group, from UnitMovementAgent.OnDisable,
    //   UnitMovementAgentBase.OnDisable, UnitMovementAgentContinious.OnDisable, UnitMovementAgent.OnPathComplete,
    //   UnitEntityView.EnterProneState) and ObstaclesHelper.ConnectToGroups (o1 = the unit itself, from UnitMovementAgent.Stop,
    //   UnitMovementAgentContinious.Stop, UnitEntityView.LeaveProneState, UnitMoveController.Activate). ConnectToGroups reads
    //   unit.Unit.EntityData.Group itself first, so a throw at IL_0051 (o1) comes from RemoveFromGroup.
    // - EntityDataBase.Dispose: if (View && View.Data == this) View.Data = null; View = null. The view (and its agent) stays
    //   enabled until the scene or root is destroyed (SceneLoader.UnloadEntitiesCoroutine destroys DynamicRoot and
    //   CrossSceneRoot), and the agent's OnDisable runs RemoveFromGroup over members whose data is already gone.
    // - UnitEntityView.EntityData (UnitEntityData), UnitEntityData.Descriptor (UnitDescriptor), UnitMovementAgentBase.Unit
    //   (UnitEntityView): all public.
    public partial class GameBridge
    {
        /// <summary>Counts and the log (game-free).</summary>
        internal static readonly Obstacleguard.Guard ObstacleguardGuard = new Obstacleguard.Guard();

        static Obstacleguard.Side ObstacleguardSide(UnitMovementAgentBase agent)
        {
            if (agent == null) return Obstacleguard.Side.NoAgent;   // Unity equality, as the game's own test
            UnitEntityView view = agent.Unit;
            if (view == null) return Obstacleguard.Side.NoView;   // Unity equality, as GroupingForbidden
            var data = view.EntityData;
            if (ReferenceEquals(data, null)) return Obstacleguard.Side.NoData;
            return ReferenceEquals(data.Descriptor, null) ? Obstacleguard.Side.NoDescriptor : Obstacleguard.Side.Whole;
        }

        /// <summary>Hook, before ObstaclesHelper.TryConnectUnits: false (skip) only when either unit is torn down.</summary>
        public static bool ObstacleguardBefore(UnitMovementAgentBase o1, UnitMovementAgentBase o2)
        {
            if (!FeatureSwitches.On(FeatureSwitches.ObstacleGuard)) return true;
            string line;
            bool skip = ObstacleguardGuard.Note(ObstacleguardSide(o1), ObstacleguardSide(o2), out line);
            if (line != null) { GameBridge bridge = Main.Bridge; if (bridge != null) bridge.Log(line); }
            return !skip;
        }

        /// <summary>For Metrics (the bot and the soak).</summary>
        static void ObstacleguardMetrics(Dictionary<string, double> m) { ObstacleguardGuard.Metrics(m); }
    }
}
