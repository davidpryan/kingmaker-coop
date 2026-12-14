using System;
using System.Collections.Generic;
using Kingmaker.EntitySystem.Entities;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "orderwait" part; the rule and its reasons are in src/Orderwait.cs.
    // An order from another player whose target exists here but is not in this copy's area yet (a unit the game adds on
    // its next unpaused tick) waits until the target is in, up to OrderWait.MaxSeconds, then Execute runs it as usual.
    public partial class GameBridge
    {
        readonly OrderWait.Queue<CommandMsg> _orderWait = new OrderWait.Queue<CommandMsg>();
        CommandMsg _orderWaitRunning;

        /// <summary>From Execute: true when the order was put to wait (Execute returns); false: run it now.</summary>
        bool OrderwaitHolds(CommandMsg msg, UnitEntityData unit, UnitEntityData target)
        {
            if (msg == null || unit == null) return false;
            if (ReferenceEquals(msg, _orderWaitRunning)) return false;   // let go by OrderwaitTick: run it as it is
            float now = Time.realtimeSinceStartup;
            bool hasTarget = !string.IsNullOrEmpty(msg.TargetUnitId);
            if (OrderWait.Step(hasTarget, target != null, target != null && target.IsInGame, 0) == OrderWait.Act.Run)
            {
                if (_orderWait.Forget(msg.UnitId)) Once("orderwait-replaced", "Co-op: an order waiting for its target was replaced by a newer order for " + unit.CharacterName + " (first time; counted)");
                return false;
            }
            _orderWait.Add(msg.UnitId, msg, now);
            Once("orderwait-first", "Co-op: an order for " + unit.CharacterName + " (" + msg.Kind + ") waits until its target " + target.CharacterName + " is in this copy's area (at most " + OrderWait.MaxSeconds + " s; first time, counted)");
            return true;
        }

        /// <summary>Each frame: runs the waiting orders whose target is in (or gone), or that waited long enough.</summary>
        void OrderwaitTick()
        {
            if (_orderWait.Count == 0) return;
            List<CommandMsg> due = _orderWait.Due(Time.realtimeSinceStartup, m =>
            {
                UnitEntityData t = FindUnit(m.TargetUnitId);
                return t == null || t.IsInGame;
            });
            foreach (CommandMsg m in due)
            {
                _orderWaitRunning = m;
                try { Execute(m); }
                finally { _orderWaitRunning = null; }
            }
        }
    }
}
