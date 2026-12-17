using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    // Part of GameBridge: the "scenarios" part. Totals of the corrections and other counters, for the test bot's
    // end-of-run metrics line (IBotGame.Metrics). Only reads counters other parts already keep; changes nothing.
    public partial class GameBridge
    {
        #region scenarios
        // Totals of the five-second counters in Tick (they are reset after each summary line).
        long _mMoved, _mHp, _mKilled, _mRevived, _mBuffAdds, _mBuffRemoves, _mSides, _mCombatIn, _mCombatOut, _mRemoteOrders, _mRemoteFailed, _mNpcCancelled;

        /// <summary>Called from Tick just before the five-second counters are reset.</summary>
        void ScenariosAccumulate()
        {
            _mMoved += _snapPos; _mHp += _snapHp; _mKilled += _snapDeaths; _mRevived += _snapRevives;
            _mBuffAdds += _buffAdds; _mBuffRemoves += _buffRemoves; _mSides += _sideChanges;
            _mCombatIn += _combatJoins; _mCombatOut += _combatLeaves;
            _mRemoteOrders += _remoteOrders; _mRemoteFailed += _remoteFailed; _mNpcCancelled += _npcCancelled;
        }

        /// <summary>
        /// Counts since the mod was loaded (never reset), for the test bot. The bot takes differences between two
        /// calls; the session's own counters (saves, repairs, catch-ups, refusals, round trip) it reads from Session.
        /// </summary>
        public Dictionary<string, double> Metrics()
        {
            var m = new Dictionary<string, double>();
            // totals so far plus what the current five-second window holds
            m["corr.moved"] = _mMoved + _snapPos;
            m["corr.hp"] = _mHp + _snapHp;
            m["corr.killed"] = _mKilled + _snapDeaths;
            m["corr.revived"] = _mRevived + _snapRevives;
            m["onesided.takenout"] = OnesidedTakenOut;   // #744
            m["hostgone.takenout"] = HostgoneTaken;   // boss-leaves (src/Hostgone.cs)
            m["corr.buffs"] = _mBuffAdds + _buffAdds + _mBuffRemoves + _buffRemoves;
            m["corr.sides"] = _mSides + _sideChanges;
            m["corr.combat"] = _mCombatIn + _combatJoins + _mCombatOut + _combatLeaves;
            m["orders.remote.failed"] = _mRemoteFailed + _remoteFailed;
            m["orders.npc.cancelled"] = _mNpcCancelled + _npcCancelled;
            m["dialog.outofstep"] = DialogsOutOfStep;
            m["feedback.shown"] = _feedbackShown;
            m["feedback.cancelled"] = _feedbackCancelled;
            SrWaitMetrics(m);   // "srwait": spell effects held for the host's spell resistance result
            CastwaitMetrics(m);   // "castwait": spell effects held for the host's verdict on the cast
            _atkWait.Metrics(m);   // "attackwait": the extra delay before a joined player's swing resolves (zero on the host)
            ObstacleguardMetrics(m);   // "obstacleguard": the game's TryConnectUnits calls skipped for torn-down units
            CharlistguardMetrics(m);   // "charlistguard": the game's party-list rebuilds and units skipped while a load tears down
            SoakMetrics(m);   // thread "soak": only while a soak runs
            return m;
        }
        #endregion
    }
}
