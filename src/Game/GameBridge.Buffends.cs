using System;
using System.Collections.Generic;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Buffs;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "buffends" part (issue #324 item 1; switch "buffends", opt-in, joined copy only). The rule
    // is in the game-free src/Buffends.cs (why, and how it maps onto the host-decisions channel).
    //
    // Called from MatchBuffs for each correction of a unit: for every buff the host lists that this copy has too, when
    // the host's seconds left (BuffSnapshot.SecondsLeft, negative for permanent) and this copy's (Buff.TimeLeft) have
    // been more than a round apart in two corrections in a row, this copy's buff is set to end when the host's does.
    //
    // Game members used (2.1.7b member lists and IL; nothing here has run in the game): Buff.TimeLeft (public get:
    // EndTime - GameTime, zero once past), Buff.IsPermanent (public get), Buff.RemoveAfterDelay(TimeSpan) (public:
    // m_EndTime = TimeController.GameTime + delay, then Owner.Buffs.UpdateNextEvent(); the IL has nothing else). No hook,
    // no reflection lookup.
    // GUESSED: that moving the end of a buff that has a per-round tick (Buff.TickTime) changes nothing but its end.
    public partial class GameBridge
    {
        readonly Buffends _buffends = new Buffends();

        void BuffendsMatch(UnitEntityData unit, string unitId, Dictionary<string, float> hostBuffs, Dictionary<string, Buff> localBuffs)
        {
            if (!FeatureSwitches.On(FeatureSwitches.BuffEnds)) return;
            Session session = Session;
            if (session == null || session.Mode != SessionMode.Client) return;
            double now = Time.realtimeSinceStartup;
            _buffends.Trim(now);
            foreach (var kv in hostBuffs)
            {
                Buff here;
                if (!localBuffs.TryGetValue(kv.Key, out here) || here == null) continue;
                try
                {
                    double hereLeft = here.IsPermanent ? -1 : here.TimeLeft.TotalSeconds;
                    if (!_buffends.ShouldSet(unitId + "|" + kv.Key, kv.Value, hereLeft, here.IsPermanent, now)) continue;
                    if (!Guard.Allow("buff.fix", unitId)) continue;
                    double seconds = Buffends.SecondsToSet(kv.Value);
                    here.RemoveAfterDelay(TimeSpan.FromSeconds(seconds));
                    Once("buffend" + here.Blueprint.name, "Co-op: buff " + here.Blueprint.name + " on " + unit.CharacterName + " set to end when the host's does ("
                        + hereLeft.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " s left here, "
                        + kv.Value.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " s on the host; first time for this buff; " + _buffends.Sets + " set this session)");
                }
                catch (Exception ex) { Once("buffend-fail", "Co-op: a buff's end could not be set to the host's: " + ex.Message); }
            }
        }
    }
}
