using System;
using Kingmaker;

namespace KingmakerCoop
{
    // Thread "savekeep" (switch "savekeep"), the game part; the rule is src/Savekeep.cs.
    // Read in the IL of 2.1.7b (Mono.Cecil, 2026-12-08; not yet seen running with this guard):
    // - SaveManager.<SaveRoutine>d__46.MoveNext: ... Player.CrossSceneState.TurnOff(); Player.TurnOff(); Player.PreSave();
    //   SerializeAndSaveThread on a task; a wait loop (Thread.Sleep(150), yield) until the task ends; "Finished wait for
    //   threaded save"; Player.TurnOn() (0x06ba); Player.CrossSceneState (ldfld, 0x06c9).TurnOn(); LoadedAreaState.TurnOn().
    //   The PC's crash (kingdom-weeks, 44ee01c) was the NullReferenceException at 0x06c9.
    // - SaveManager.<>c__DisplayClass48_1.<SerializeAndSaveThread>b__0 (save thread): GC.Collect(); Player.CrossSceneState
    //   = null; new StreamWriter(AreaDataStash.Path("player", "")); serialize Player; Player.CrossSceneState = css. The
    //   restore is not in a finally. SerializeAndSaveThread catches what its jobs throw and passes it to
    //   UberDebug.LogException(Exception) (Assembly-CSharp-firstpass, 8 IL bytes that call LogException(Exception, null), the
    //   overload hooked here), which writes only to the game's own log.
    // - Player.TurnOff() is called only by SaveRoutine; Player.TurnOn() by SaveRoutine and by LoadRoutine (on the newly
    //   loaded Player, a different object, so the guard leaves it alone). Both are 29-31 IL bytes, above Mono's inline limit.
    public partial class GameBridge
    {
        /// <summary>The one watch over this copy's saves (game-free; holds the player and party state as objects).</summary>
        internal static readonly Savekeep.Guard SavekeepGuard = new Savekeep.Guard();

        static bool SavekeepOn { get { return FeatureSwitches.On(FeatureSwitches.SaveKeep); } }

        /// <summary>Hook, after Player.TurnOff (the save is about to be written).</summary>
        public static void SavekeepTurnedOff(Player player)
        {
            if (player == null || !SavekeepOn) return;
            SavekeepGuard.TurnedOff(player, player.CrossSceneState);
        }

        /// <summary>Hook, before UberDebug.LogException(Exception, Object): any thread, so it only hands the error over.</summary>
        public static void SavekeepReported(Exception ex)
        {
            if (SavekeepGuard.Watching) SavekeepGuard.Reported(ex);
        }

        /// <summary>Hook, before Player.TurnOn (the save ended, or a load).</summary>
        public static void SavekeepTurnedOn(Player player)
        {
            if (player == null || !SavekeepGuard.Watching) return;
            string line;
            object back = SavekeepGuard.TurnedOn(player, player.CrossSceneState == null, SavekeepOn, out line);
            var party = back as Kingmaker.EntitySystem.SceneEntitiesState;
            if (party != null) player.CrossSceneState = party;
            GameBridge bridge = Main.Bridge;
            if (line != null && bridge != null) bridge.Log(line);
        }
    }
}
