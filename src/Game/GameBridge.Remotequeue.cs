using System.Runtime.CompilerServices;

namespace KingmakerCoop
{
    // Part of GameBridge: orders from another copy that the game queued.
    //
    // The order hook sits on the game's inner UnitCommands.Run(cmd, fromQueue, doNotClearQueue), which also starts queued
    // orders (RemoveFinishedAndUpdateQueue -> Run(cmd, true, false)). [IL] A Run that finds the unit's current order not
    // interruptible, or running at the same target, queues the new order instead (TryAddToQueueInsteadOfRunImmediately).
    // An order applied for another player (ApplyingRemote) that was queued that way started later outside the apply
    // call, so the hook took it for a local order of a character this copy does not own and cancelled it ("cancelled
    // here: belongs to ..."). PC run of sr-wait on a table of 4 (2026-12-09): the joined player's third Magic Missile was
    // lost on the host that way (host 2 spell resistance checks, joined copies 3; the host's log had one
    // "UnitUseAbility [unknown]: cancelled here: belongs to <player>"); [guess] it was queued behind the second cast.
    //
    // Every order that passes the hook while ApplyingRemote is marked (by object, weakly: a mark dies with its order);
    // when a marked order comes back through the hook later, it runs as the remote order it is.
    public partial class GameBridge
    {
        static readonly ConditionalWeakTable<object, object> _remoteRun = new ConditionalWeakTable<object, object>();
        public int RemoteQueuedStarted;

        static void RemoteRunMark(object cmd)
        {
            object x;
            if (!_remoteRun.TryGetValue(cmd, out x)) _remoteRun.Add(cmd, cmd);
        }

        bool RemoteRunQueued(object cmd)
        {
            object x;
            if (!_remoteRun.TryGetValue(cmd, out x)) return false;
            RemoteQueuedStarted++;
            Once("remote-queued", "Co-op: an order from another player that the game queued starts now (" + cmd.GetType().Name + "); before, it was cancelled here as this copy's own (first time; counted)");
            return true;
        }
    }
}
