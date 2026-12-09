using System.Reflection;
using System.Runtime.CompilerServices;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;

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
    //
    // Second part (PC run of sr-wait on a table of 4 after PR 880, 2026-12-09): the host still made 1 spell resistance roll
    // for 3 casts. The caster's Valerie was attacking the target (her owner's AI, sent as "Attack"); the remote cast at
    // the same target was queued behind that attack on the host. [IL] Every Run that does not come from the queue clears
    // the queue first (private Run(cmd, fromQueue, doNotClearQueue)), so the next remote "Attack" for her, which on a
    // lagging host often arrives in the same frame, dropped the queued cast; on the owner's copy the cast had already
    // started. [guess] that is the sequence (the log has the orders, not the queue). Now a remote order for a unit whose
    // queue holds an earlier remote order is run with doNotClearQueue: the earlier one keeps its place and the new one
    // goes in after it, in the order the owner gave them.
    public partial class GameBridge
    {
        static MethodInfo _runInner;
        public int RemoteQueueKept;

        /// <summary>Runs an order applied for another copy (inside ApplyingRemote).</summary>
        void RemoteRun(UnitEntityData unit, UnitCommand cmd)
        {
#if !COOP_STUBS
            UnitCommands commands = unit.Commands;
            if (RemoteQueueHeld(commands))
            {
                if (_runInner == null) _runInner = typeof(UnitCommands).GetMethod("Run", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(UnitCommand), typeof(bool), typeof(bool) }, null);
                if (_runInner != null)
                {
                    RemoteQueueKept++;
                    Once("remote-keepqueue", "Co-op: an order from another player for " + unit.CharacterName + " (" + cmd.GetType().Name + ") goes in after the earlier one the game queued, instead of dropping it (first time; counted)");
                    try { _runInner.Invoke(commands, new object[] { cmd, false, true }); return; }
                    catch (TargetInvocationException ex) { throw ex.InnerException ?? ex; }
                }
                Once("remote-keepqueue-missing", "Co-op: cannot keep a queued order from another player (the game's inner UnitCommands.Run is not there); the new order replaces it");
            }
#endif
            unit.Commands.Run(cmd);
        }

#if !COOP_STUBS
        static bool RemoteQueueHeld(UnitCommands commands)
        {
            var queue = commands.Queue;
            if (queue == null || queue.Count == 0) return false;
            object x;
            foreach (UnitCommand q in queue) if (q != null && _remoteRun.TryGetValue(q, out x)) return true;
            return false;
        }
#endif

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
