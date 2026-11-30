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
    // Part of GameBridge: the "rng" part. Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
        #region rng
        // ================================================================ rng: RNG diagnostics (report only, switch "rng", off by default)
        //
        // Research thread "rng" (docs/research/rng.md). Read in Assembly-CSharp 2.1.7b, not seen running:
        // - RulebookEvent.Dice.D(int rolls, DiceType dice) (private static) is where every rules die is drawn: it calls
        //   UnityEngine.Random.Range(1, sides + 1) once per die. It counts down its own 'rolls' argument (starg), so the
        //   count is taken in a PREFIX (a postfix would see the decremented value).
        // - UnityEngine.Random is one process-wide stream; ~90 methods in Assembly-CSharp and more in firstpass draw from
        //   it, most of them cosmetic and frame- or camera-timed. Nothing seeds it, nothing saves it.
        // This part, while the switch is on, on every copy:
        // - counts dice draws and Dice.D calls (prefix);
        // - once a second reads UnityEngine.Random.state (a read: it draws nothing) and hands it, with the counters and
        //   Time.frameCount, to the game-free RngMeter (src/Rng.cs), which counts how far the stream moved;
        // - every 10 s window: one log line (at most every 30 s), and a "rng.window" game message to the other side
        //   (host: to every player; player: to the host);
        // - on another copy's window: RngCompare's line in the log (at most every 30 s per sender).
        // It changes nothing in the game: no draw, no state write, no order, no correction.

        const float RngSampleSeconds = 1f, RngSaySeconds = 30f, RngTheirsFreshSeconds = 60f;
        const string RngTopic = "rng.window";

        /// <summary>Set from the switch in RngTick; the dice prefix only counts while it is true.</summary>
        static bool _rngActive;
        static long _rngDiceDraws, _rngDiceCalls;
        readonly RngMeter _rngMeter = new RngMeter();
        float _rngNextSample, _rngSaidOwnAt = -1000f;
        string _rngProblem = "";
        readonly Dictionary<int, RngWindow> _rngTheirs = new Dictionary<int, RngWindow>();
        readonly Dictionary<int, float> _rngTheirsAt = new Dictionary<int, float>(), _rngSaidAt = new Dictionary<int, float>();
        readonly Dictionary<int, string> _rngCompared = new Dictionary<int, string>();

        /// <summary>Hook, prefix on RulebookEvent.Dice.D(int rolls, DiceType dice): count only (never skips).</summary>
        public static void RngNoteDice(int rolls)
        {
            if (!_rngActive) return;
            _rngDiceCalls++;
            if (rolls > 0) _rngDiceDraws += rolls;
        }

        string RngWho(int player)
        {
            if (player == 0) return "host";
            try { if (Session != null) return Session.PlayerName(player); } catch (Exception) { }
            return "player " + player;
        }

        /// <summary>Every frame (from Tick).</summary>
        void RngTick(Session session)
        {
            bool on = FeatureSwitches.On(FeatureSwitches.Rng);
            if (!on)
            {
                if (_rngActive) { _rngActive = false; Log("Co-op: RNG diagnostics switched off (nothing was changed in the game)"); }
                return;
            }
            float now = Time.realtimeSinceStartup;
            if (!_rngActive)
            {
                _rngActive = true;
                _rngMeter.Reset(); _rngTheirs.Clear(); _rngTheirsAt.Clear(); _rngSaidAt.Clear(); _rngCompared.Clear(); _rngProblem = "";
                _rngNextSample = 0; _rngSaidOwnAt = -1000f;
                RngGenReset();
                Log("Co-op: RNG diagnostics on (report only): measuring the game's shared random stream and the rules' dice; nothing in the game is changed");
            }
            if (now < _rngNextSample) return;
            _rngNextSample = now + RngSampleSeconds;
#if !COOP_STUBS
            RngState state;
            if (!RngReadState(out state)) return;
            RngWindow w = _rngMeter.Sample(now, state, _rngDiceDraws, _rngDiceCalls, Time.frameCount, RngContext());
            if (w == null) return;
            if (now - _rngSaidOwnAt >= RngSaySeconds)
            {
                _rngSaidOwnAt = now;
                Log("Co-op: RNG diagnostics here: " + w.Line());
            }
            if (session != null && (session.Mode == SessionMode.Host || (session.Mode == SessionMode.Client && session.Welcomed)))
            {
                session.SendGame(RngTopic, w.ToValues());
                // A player compares against the host as soon as its own window is done (the host's may have come first).
                if (session.Mode == SessionMode.Client) RngCompareWith(0, now);
                RngGenWindowDone(session, now);   // rnggen: the one-shot generators' log
            }
#endif
        }

#if !COOP_STUBS
        static readonly System.Reflection.FieldInfo[] RngStateFields = RngFindStateFields();

        static System.Reflection.FieldInfo[] RngFindStateFields()
        {
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            Type rngStateType = typeof(UnityEngine.Random.State);
            var f = new[] { rngStateType.GetField("s0", flags), rngStateType.GetField("s1", flags), rngStateType.GetField("s2", flags), rngStateType.GetField("s3", flags) };
            return f.Any(x => x == null || x.FieldType != typeof(int)) ? null : f;
        }

        /// <summary>Reads UnityEngine.Random.state (s0..s3, checked in UnityEngine.CoreModule 2018.4). Draws nothing.</summary>
        bool RngReadState(out RngState state)
        {
            state = default(RngState);
            if (RngStateFields == null)
            {
                if (_rngProblem == "") { _rngProblem = "UnityEngine.Random.State has no s0..s3 here"; Log("Co-op: RNG diagnostics cannot read the stream: " + _rngProblem + "; only dice are counted"); }
                return false;
            }
            object boxed = UnityEngine.Random.state;
            unchecked
            {
                state = new RngState((uint)(int)RngStateFields[0].GetValue(boxed), (uint)(int)RngStateFields[1].GetValue(boxed),
                    (uint)(int)RngStateFields[2].GetValue(boxed), (uint)(int)RngStateFields[3].GetValue(boxed));
            }
            return true;
        }

        /// <summary>"mode/combat/tb" of this copy, so windows from different situations are not mistaken for the same.</summary>
        string RngContext()
        {
            if (!InGame) return "menu";
            Game game = Game.Instance;
            bool combat = false, tb = false;
            try { combat = game.Player.IsInCombat; } catch (Exception) { }
            try { tb = TurnBased.Controllers.CombatController.IsInTurnBasedCombat(); } catch (Exception) { }
            return game.CurrentMode + (game.IsPaused ? "/paused" : "") + (combat ? "/combat" : "") + (tb ? "/tb" : "");
        }
#endif

        void RngCompareWith(int player, float now)
        {
            RngWindow mine = _rngMeter.Last, theirs;
            float at;
            if (mine == null || !_rngTheirs.TryGetValue(player, out theirs) || !_rngTheirsAt.TryGetValue(player, out at) || now - at > RngTheirsFreshSeconds) return;
            string line = RngCompare.Compare(mine, theirs, "here", RngWho(player));
            _rngCompared[player] = RngCompare.Verdict(mine, theirs) + ": " + line;
            float said;
            if (_rngSaidAt.TryGetValue(player, out said) && now - said < RngSaySeconds) return;
            _rngSaidAt[player] = now;
            Log(line);
        }

        /// <summary>Game messages of this part; true when the topic was this part's.</summary>
        bool RngMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (RngGenMessage(topic, v, fromPlayer)) return true;
            if (topic != RngTopic) return false;
            if (!_rngActive) return true;   // switched off here: not measured, nothing to compare with
            RngWindow theirs = RngWindow.FromValues(v);
            if (theirs == null) { Once("rng-bad", "Co-op: RNG diagnostics: a window from " + RngWho(fromPlayer) + " could not be read (ignored)"); return true; }
            float now = Time.realtimeSinceStartup;
            _rngTheirs[fromPlayer] = theirs; _rngTheirsAt[fromPlayer] = now;
            // The host compares when a player's window comes in; a player compares when its own window is done.
            if (Session != null && Session.Mode == SessionMode.Host) RngCompareWith(fromPlayer, now);
            return true;
        }

        /// <summary>
        /// Bot actions (either copy, in or out of a game):
        ///   rng         the switch, the model, this copy's last window and the last comparison per other copy
        ///   rng-check   fails unless the switch is on, a window is done here, and (in a session) one came from the other side
        /// Null for any other action.
        /// </summary>
        string RngBotAction(string[] w, Session session)
        {
            { string gens = RngGenBotAction(w, session); if (gens != null) return gens; }
            if (w == null || w.Length == 0 || (w[0] != "rng" && w[0] != "rng-check")) return null;
            bool on = FeatureSwitches.On(FeatureSwitches.Rng);
            RngWindow mine = _rngMeter.Last;
            string status = "switch " + (on ? "on" : "off") + ", model " + _rngMeter.ModelText + ", windows " + _rngMeter.WindowsDone
                + ", dice so far " + _rngDiceDraws + " in " + _rngDiceCalls + " calls"
                + (mine != null ? "; here: " + mine.Line() : "; no window yet")
                + (_rngProblem != "" ? "; problem: " + _rngProblem : "")
                + string.Concat(_rngCompared.OrderBy(p => p.Key).Select(p => "; vs " + RngWho(p.Key) + ": " + p.Value).ToArray());
            if (w[0] == "rng") return "ok: " + status;
            if (!on) return "fail: the rng switch is off (feature rng on)";
            if (mine == null) return "fail: no window measured yet (" + status + ")";
            bool inSession = session != null && (session.Mode == SessionMode.Host || (session.Mode == SessionMode.Client && session.Welcomed));
            if (inSession && _rngTheirs.Count == 0) return "fail: no window from the other side yet (is its rng switch on?) (" + status + ")";
            return "ok: " + status;
        }
        #endregion
    }
}
