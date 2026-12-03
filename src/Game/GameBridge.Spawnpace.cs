using System;
using System.Collections.Generic;
#if !COOP_STUBS
using Kingmaker.EntitySystem.Persistence;
using KingmakerCoop.Net;
using UnityEngine;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "spawnpace" part (issue #435). The queue and its rules are game-free in src/Spawnpace.cs.
    //
    // A joined copy makes units the host made by itself (the test bot's "botspawn", one message per unit; camp
    // attackers, "camp.units") with MakeHostUnit, the game's SpawnUnit with its view. In the 2026-12-02 crowd runs the
    // host's crowd of sixty arrived as sixty messages in one frame and the joined copy made all of them in that frame
    // (one frame of 6.9 s in "session.messages", the collector running in it). With switch "spawnpace" on they are
    // queued and made by SpawnpaceTick in the bridge's own frame: at most Spawnpace.MaxPerFrame per frame and none
    // after Spawnpace.BudgetMs (at least one per frame). Each is checked again when it is made (already here, another
    // area, loading), as the immediate path checked when the message came. Units from level scripts (part
    // "scriptunits") keep their own step-by-step pairing and queue; with this switch on, ScriptMatch.Step hands out at
    // most Spawnpace.MaxPerFrame of them to make per frame (the rest wait in its list, and may still be paired).
    //
    // Bot: "spawnpace" (the counters). Game members used: none beyond those MakeHostUnit, InGame and AreaId already use.
    public partial class GameBridge
    {
        static readonly int FcSpawnpace = Framecost.Register("bridge.spawnpace");

#if !COOP_STUBS
        sealed class PaceItem { public Dictionary<string, string> Bot; public bool IsCamp; public CampUnit Camp; }

        readonly Spawnpace<PaceItem> _spawnpace = new Spawnpace<PaceItem>();
        readonly System.Diagnostics.Stopwatch _spawnpaceWatch = new System.Diagnostics.Stopwatch();

        /// <summary>Client: queue a unit to be made by SpawnpaceTick. False when the switch is off (the caller makes it now).</summary>
        bool SpawnpaceAdd(string hostId, PaceItem item)
        {
            if (!FeatureSwitches.On(FeatureSwitches.SpawnPace) || string.IsNullOrEmpty(hostId)) return false;
            if (!_spawnpace.Add(hostId, AreaId, item, Time.realtimeSinceStartup))
                IdsNote("spawnpace-twice", "Co-op: the host announced unit " + hostId + " again while it was still waiting to be made here; made once", 30f);
            return true;
        }

        /// <summary>Every frame: make the waiting units, a few per frame.</summary>
        void SpawnpaceTick()
        {
            if (_spawnpace.Count == 0) return;
            if (Session == null || Session.Mode != SessionMode.Client) { _spawnpace.Clear(); return; }
            bool ready = InGame && !LoadingProcess.Instance.IsLoadingInProcess;
            _spawnpaceWatch.Reset(); _spawnpaceWatch.Start();
            string dropped;
            int done = _spawnpace.Run(ready, ready ? AreaId : null, Time.realtimeSinceStartup, () => _spawnpaceWatch.Elapsed.TotalMilliseconds,
                p => p.Bot != null ? BotspawnMakeNow(p.Bot) : p.IsCamp && CampunitMakeNow(p.Camp), out dropped);
            _spawnpaceWatch.Stop();
            if (dropped != null) Log("Co-op: " + dropped);
            if (done > 0 && _spawnpace.Count == 0) Log("Co-op: the host's new units are made here (" + _spawnpace.Stats() + ")");
        }

        string SpawnpaceBotAction(string[] w)
        {
            if (w.Length == 0 || w[0] != "spawnpace") return null;
            if (!FeatureSwitches.On(FeatureSwitches.SpawnPace)) return "skip: 'Make the host's new units a few per frame' is switched off";
            return "ok: " + _spawnpace.Stats();
        }
#else
        void SpawnpaceTick() { }
        string SpawnpaceBotAction(string[] w) { return null; }
#endif
    }
}
