using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
#if !COOP_STUBS
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.UnitLogic.Class.LevelUp;
#endif
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;
using Kingmaker.View.MapObjects;
using KingmakerCoop.Net;
using UnityEngine;
using UnityModManagerNet;
#if !COOP_STUBS
using Kingmaker.AreaLogic.Cutscenes;
using Kingmaker.Controllers.Rest;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using CultureInfo = System.Globalization.CultureInfo;
using NumberStyles = System.Globalization.NumberStyles;
#endif


namespace KingmakerCoop
{
    // Part of GameBridge: the "rnggen" part (issue #6, step 2 of docs/research/rng.md). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // Report only, under the opt-in "rng" switch (off by default). Around three one-shot generators that a keyed
    // state swap could cover, a prefix and a postfix (Main.InstallRngHooks) record, per call: the key a swap would
    // use, the rules' dice drawn inside the call (exact, from the dice prefix) and how far UnityEngine.Random moved
    // inside it (stream steps; -1 once the stream model is rejected). Read in Assembly-CSharp 2.1.7b, not seen running:
    // - AddLoot.OnEntityCreated(UnitEntityData entity) (public): a spawned body's random loot.  key: host id | blueprint
    // - KingdomTimelineManager.UpdateTimelineOneDay() (private): one kingdom day (a client blocks UpdateTimeline, so
    //   on a client it does not run: "one-side" is the expected verdict there).                    key: day <CurrentDay>
    // - RestController.TryRollRandomEncounter() (private): the camp encounter roll.          key: rest <game minutes>
    // Every 10 s window this copy sends its log ("rng.gens", keys of its own units mapped to the host's ids where the
    // mod knows the alias by then) and compares with the other side's (RngGenCompare). Nothing is swapped, drawn,
    // written or reordered.
    public partial class GameBridge
    {
        #region rnggen
        const string RngGenTopic = "rng.gens";
        const long RngGenMaxSteps = 200000;
        readonly RngGenLog _rngGens = new RngGenLog();
        readonly Dictionary<int, RngGenLog> _rngGensTheirs = new Dictionary<int, RngGenLog>();
        readonly Dictionary<int, float> _rngGensSaidAt = new Dictionary<int, float>();
        readonly Dictionary<int, string> _rngGensCompared = new Dictionary<int, string>();

        /// <summary>From RngTick when the diagnostics switch on: forget what an earlier run measured.</summary>
        void RngGenReset()
        {
            _rngGens.Clear(); _rngGensTheirs.Clear(); _rngGensSaidAt.Clear(); _rngGensCompared.Clear();
        }

#if !COOP_STUBS
        sealed class RngGenEntry { public string Kind, Key; public long Dice; public RngState State; public bool HaveState; }

        static object RngGenEnter(string kind, Func<string> key)
        {
            GameBridge b = Main.Bridge;
            if (!_rngActive || b == null) return null;
            var e = new RngGenEntry { Kind = kind, Dice = _rngDiceDraws };
            try { e.Key = key(); } catch (Exception) { e.Key = "?"; }
            e.HaveState = b.RngReadState(out e.State);
            return e;
        }

        /// <summary>Hook, prefix on AddLoot.OnEntityCreated(UnitEntityData entity).</summary>
        public static object RngGenLootEnter(UnitEntityData entity)
        {
            return RngGenEnter("loot", () => (entity == null ? "?" : entity.UniqueId) + "|" + (entity == null || entity.Blueprint == null ? "?" : entity.Blueprint.AssetGuid));
        }

        /// <summary>Hook, prefix on KingdomTimelineManager.UpdateTimelineOneDay().</summary>
        public static object RngGenKingdomEnter()
        {
            return RngGenEnter("kingdom", () => "day " + (Kingmaker.Kingdom.KingdomState.Instance == null ? "?" : Kingmaker.Kingdom.KingdomState.Instance.CurrentDay.ToString(CultureInfo.InvariantCulture)));
        }

        /// <summary>Hook, prefix on RestController.TryRollRandomEncounter().</summary>
        public static object RngGenCampEnter()
        {
            return RngGenEnter("camp", () => "rest " + ((long)Game.Instance.Player.GameTime.TotalMinutes).ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>Hook, postfix of the three: the dice and stream steps the call drew.</summary>
        public static void RngGenExit(object token)
        {
            var e = token as RngGenEntry;
            GameBridge b = Main.Bridge;
            if (e == null || b == null || !_rngActive) return;
            long dice = _rngDiceDraws - e.Dice, steps = -1;
            RngState now;
            if (e.HaveState && !b._rngMeter.ModelRejected && b.RngReadState(out now)) steps = RngModel.StepsBetween(e.State, now, RngGenMaxSteps);
            b._rngGens.Add(e.Kind, e.Key, dice, steps);
        }

        /// <summary>The log with this copy's unit ids replaced by the host's where the alias is known (a client's spawns).</summary>
        RngGenLog RngGenMapped()
        {
            if (Session == null || Session.Mode != SessionMode.Client || _aliasToHost.Count == 0) return _rngGens;
            return _rngGens.Mapped(k =>
            {
                int bar = k.IndexOf('|');
                string host;
                return bar > 0 && _aliasToHost.TryGetValue(k.Substring(0, bar), out host) ? host + k.Substring(bar) : k;
            });
        }

        /// <summary>From RngTick after each window was sent: send the log too, and (a player) compare with the host's.</summary>
        void RngGenWindowDone(Session session, float now)
        {
            if (_rngGens.ByKind.Count > 0) session.SendGame(RngGenTopic, RngGenMapped().ToValues());
            if (session.Mode == SessionMode.Client) RngGenCompareWith(0, now);
        }
#else
        void RngGenWindowDone(Session session, float now) { }
        RngGenLog RngGenMapped() { return _rngGens; }
#endif

        void RngGenCompareWith(int player, float now)
        {
            RngGenLog theirs;
            if (!_rngGensTheirs.TryGetValue(player, out theirs)) return;
            List<RngGenResult> results = RngGenCompare.Compare(RngGenMapped(), theirs);
            string line = RngGenCompare.Line(results, "here", RngWho(player));
            _rngGensCompared[player] = string.Join(",", results.Select(r => r.Kind + "=" + r.Verdict).ToArray());
            float said;
            if (results.Count == 0 || (_rngGensSaidAt.TryGetValue(player, out said) && now - said < RngSaySeconds)) return;
            _rngGensSaidAt[player] = now;
            Log(line);
        }

        /// <summary>The "rng.gens" game message; true when the topic was this part's.</summary>
        bool RngGenMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != RngGenTopic) return false;
            if (!_rngActive) return true;
            RngGenLog theirs = RngGenLog.FromValues(v);
            if (theirs == null) { Once("rnggen-bad", "Co-op: RNG generators: a log from " + RngWho(fromPlayer) + " could not be read (ignored)"); return true; }
            _rngGensTheirs[fromPlayer] = theirs;
            if (Session != null && Session.Mode == SessionMode.Host) RngGenCompareWith(fromPlayer, Time.realtimeSinceStartup);
            return true;
        }

        /// <summary>
        /// Bot actions:
        ///   rng-gens                       this copy's generator log and the last verdicts per other copy
        ///   rng-gens-expect &lt;kind&gt; &lt;verdict...&gt;  fails unless the last comparison of that kind with the host (a player) or
        ///                                  with any player (the host) has one of the verdicts (would-hold, differs, one-side, none)
        /// Null for any other action.
        /// </summary>
        string RngGenBotAction(string[] w, Session session)
        {
            if (w == null || w.Length == 0 || (w[0] != "rng-gens" && w[0] != "rng-gens-expect")) return null;
            string status = "switch " + (FeatureSwitches.On(FeatureSwitches.Rng) ? "on" : "off") + "; here: " + _rngGens.Line()
                + string.Concat(_rngGensCompared.OrderBy(p => p.Key).Select(p => "; vs " + RngWho(p.Key) + ": " + p.Value).ToArray());
            if (w[0] == "rng-gens") return "ok: " + status;
            if (w.Length < 3) return "fail: usage rng-gens-expect <kind> <verdict...>";
            if (!FeatureSwitches.On(FeatureSwitches.Rng)) return "fail: the rng switch is off (feature rng on)";
            foreach (KeyValuePair<int, RngGenLog> kv in _rngGensTheirs)
            {
                RngGenResult r = RngGenCompare.Compare(RngGenMapped(), kv.Value).FirstOrDefault(x => x.Kind == w[1]);
                string verdict = r == null ? "none" : r.Verdict;
                if (w.Skip(2).Contains(verdict)) return "ok: " + w[1] + " " + verdict + " vs " + RngWho(kv.Key) + " (" + status + ")";
            }
            return "fail: no comparison of " + w[1] + " with " + string.Join("/", w.Skip(2).ToArray()) + " yet (" + status + ")";
        }
        #endregion
    }
}
