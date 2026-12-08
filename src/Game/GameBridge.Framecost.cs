using System;
using KingmakerCoop.Net;
using UnityEngine;
using Kingmaker.EntitySystem.Persistence;

namespace KingmakerCoop
{
    // Part of GameBridge: the "framecost" part (issue #28). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // The meter itself is game-free (src/Framecost.cs). Here: the slot of every part tick in Tick (each timed line of Tick
    // ends with a Framecost.Lap: one clock read per part), the switch, the five-minute log line (and one when a session ends), and the
    // bot actions "perf" (the numbers; "perf full" adds the table to the log) and "perf-reset". Main.OnUpdate times
    // the session's update and Tick as the two top slots and closes the frame (FramecostFrameEnd).
    public partial class GameBridge
    {
        static readonly int FcLeave = Framecost.Register("bridge.leave");
        static readonly int FcPrecheck = Framecost.Register("bridge.precheck");
        static readonly int FcRecover = Framecost.Register("bridge.recover");
        static readonly int FcTraceFlags = Framecost.Register("bridge.traceflags");
        static readonly int FcDlgmenu = Framecost.Register("bridge.dlgmenu");
        static readonly int FcGaps = Framecost.Register("bridge.gaps");
        static readonly int FcPlayers = Framecost.Register("bridge.players");
        static readonly int FcLocal = Framecost.Register("bridge.local");
        static readonly int FcVendor = Framecost.Register("bridge.vendor");
        static readonly int FcPortraits = Framecost.Register("bridge.portraits");
        static readonly int FcStash = Framecost.Register("bridge.stash");
        static readonly int FcTurns = Framecost.Register("bridge.turns");
        static readonly int FcTraps = Framecost.Register("bridge.traps");
        static readonly int FcParts = Framecost.Register("bridge.parts");
        static readonly int FcDlcsave = Framecost.Register("bridge.dlcsave");
        static readonly int FcAutonomy = Framecost.Register("bridge.autonomy");
        static readonly int FcLoot = Framecost.Register("bridge.loot");
        static readonly int FcLootwin = Framecost.Register("bridge.lootwin");
        static readonly int FcItemstate = Framecost.Register("bridge.itemstate");
        static readonly int FcStatehash = Framecost.Register("bridge.statehash");
        static readonly int FcFeedback = Framecost.Register("bridge.feedback");
        static readonly int FcTime = Framecost.Register("bridge.time");
        static readonly int FcRng = Framecost.Register("bridge.rng");
        static readonly int FcDialog = Framecost.Register("bridge.dialog");
        static readonly int FcOther = Framecost.Register("bridge.other");   // the untimed lines between parts
        static readonly int FcNotices = Framecost.Register("bridge.notices");   // #156: activity, who-paused, whose-gear, local refusals, waiting lines, clog
        // #156: the busiest hook entry points, timed apart from the mod's frame (the game calls them inside its own).
        public static readonly int FcHookOrder = Framecost.RegisterHook("hooks.order");
        public static readonly int FcHookBrain = Framecost.RegisterHook("hooks.brain");
        public static readonly int FcHookPerception = Framecost.RegisterHook("hooks.perception");
        // design stage 4 (src/Ticksample.cs): each notice tick sampled one frame in 16; named in the five-minute line
        public static readonly TickSampler TickSample = new TickSampler();
        long _ts;
        static readonly int TsActivity = TickSample.Register("activity");
        static readonly int TsWhopaused = TickSample.Register("whopaused");
        static readonly int TsHoldslow = TickSample.Register("holdslow");
        static readonly int TsTravelsave = TickSample.Register("travelsave");
        static readonly int TsAskjoin = TickSample.Register("askjoin");
        static readonly int TsBothswitch = TickSample.Register("bothswitch");
        static readonly int TsDoor = TickSample.Register("door");
        static readonly int TsAbil = TickSample.Register("abil");
        static readonly int TsMaptravel = TickSample.Register("maptravel");
        static readonly int TsCampnote = TickSample.Register("campnote");
        static readonly int TsPartywatch = TickSample.Register("partywatch");
        static readonly int TsOwnlayout = TickSample.Register("ownlayout");
        static readonly int TsCampunits = TickSample.Register("campunits");
        static readonly int TsScriptunits = TickSample.Register("scriptunits");
        static readonly int TsEncounter = TickSample.Register("encounter");
        static readonly int TsInspect = TickSample.Register("inspect");
        static readonly int TsSavebuff = TickSample.Register("savebuff");
        static readonly int TsHealthtrigDrain = TickSample.Register("healthtrigdrain");
        static readonly int TsZone = TickSample.Register("zone");
        static readonly int TsArealist = TickSample.Register("arealist");
        static readonly int TsProne = TickSample.Register("prone");
        static readonly int TsMirror = TickSample.Register("mirror");
        static readonly int TsAttackroll = TickSample.Register("attackroll");
        static readonly int TsWeather = TickSample.Register("weather");
        static readonly int TsPartyxp = TickSample.Register("partyxp");
        static readonly int TsStorybox = TickSample.Register("storybox");
        static readonly int TsStealth = TickSample.Register("stealth");
        static readonly int TsOnesided = TickSample.Register("onesided");
        static readonly int TsGearowner = TickSample.Register("gearowner");
        static readonly int TsLocalRefuse = TickSample.Register("localrefuse");
        static readonly int TsKingdomView = TickSample.Register("kingdomview");
        static readonly int TsFeedbackLines = TickSample.Register("feedbacklines");
        static readonly int TsToggles = TickSample.Register("toggles");
        static readonly int TsSpellprep = TickSample.Register("spellprep");
        static readonly int TsCastfix = TickSample.Register("castfix");
        static readonly int TsFizzle = TickSample.Register("fizzle");
        static readonly int TsClog = TickSample.Register("clog");
        static readonly int TsBotsaves = TickSample.Register("botsaves");
        float _fcLastNotPlay = -1f;
        /// <summary>Seconds after a loading screen (or the menu) in which a frame still counts as "around a load".</summary>
        const float FramecostLoadSeconds = 3f;
        long _fc;   // Tick's current Begin (one field, so every timed line in Tick stays one line)

        float _fcWindowStart = -1f;
        bool _fcCalibrated;
        SessionMode _fcLastMode = SessionMode.Offline;
        const float FramecostLogSeconds = 300f;

        /// <summary>Main.OnUpdate, once per frame after the session's update and Tick: closes the frame, follows the
        /// switch, and writes the five-minute line (and one when a session ends, for that session's last minutes).</summary>
        public void FramecostFrameEnd(Session session)
        {
            try { FramecostFrameEndCore(session); }
            catch (Exception ex) { Once("framecost", "Co-op: frame cost meter failed: " + ex.Message); }
        }

        void FramecostFrameEndCore(Session session)
        {
            // #156: in play = in a game, no loading screen now or in the last 3 s. GUESS: GC.CollectionCount(0) counts
            // the game's collector's runs (the member exists in the game's profile; its values are unverified there).
            float nowPlay = Time.realtimeSinceStartup;
            bool playing = false;
            try { playing = InGame && !LoadingProcess.Instance.IsLoadingInProcess; } catch (Exception) { }
            if (!playing || _fcLastNotPlay < 0f || nowPlay < _fcLastNotPlay) _fcLastNotPlay = nowPlay;
            int collections = -1;
            try { collections = GC.CollectionCount(0); } catch (Exception) { }
            Framecost.FrameEnd(playing && nowPlay - _fcLastNotPlay >= FramecostLoadSeconds, collections);
            Framecost.Enabled = FeatureSwitches.On(FeatureSwitches.FrameCost);
            if (!Framecost.Enabled) return;
            float now = Time.realtimeSinceStartup;
            if (!_fcCalibrated) { _fcCalibrated = true; try { Framecost.Calibrate(); } catch (Exception) { } }
            if (_fcWindowStart < 0f || now < _fcWindowStart) _fcWindowStart = now;
            SessionMode mode = session == null ? SessionMode.Offline : session.Mode;
            bool ended = _fcLastMode != SessionMode.Offline && mode == SessionMode.Offline;
            _fcLastMode = mode;
            if ((now - _fcWindowStart >= FramecostLogSeconds || ended) && Framecost.WindowFrames > 0)
            {
                string ticks = TickSample.Line(4);   // design stage 4: the costliest notice ticks of the window
                Log("Co-op: " + Framecost.WindowLine(now - _fcWindowStart) + (ticks != "" ? "; " + ticks : "") + (ended ? " (session ended)" : ""));
                string snaps = "";
                try { snaps = session != null ? session.SnapshotWindowLine() : ""; } catch (Exception) { }
                if (snaps != "") Log("Co-op: " + snaps);   // audit P6: per player, keyframes vs deltas, which fields change
                TickSample.Reset();
                _fcWindowStart = now;
            }
        }

        /// <summary>The full table, for "Save my logs".</summary>
        public static string FramecostReport()
        {
            try { return Framecost.Report(); } catch (Exception ex) { return "Mod frame cost: no table (" + ex.Message + ")" + Environment.NewLine; }
        }

        /// <summary>Bot: "perf" (one line; "perf full" also logs the table), "perf-reset" (clears the counts).</summary>
        string FramecostBotAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            if (w[0] == "perf-reset") { Framecost.Reset(); _fcWindowStart = Time.realtimeSinceStartup; return "ok: frame cost counts cleared"; }
            if (w[0] != "perf") return null;
            if (!Framecost.Enabled) return "fail: the frame cost meter is switched off";
            if (w.Length > 1 && w[1] == "full") Log("Co-op: " + Framecost.Report());
            if (w.Length > 1 && w[1] == "tables") return "ok: " + TablesBrief(session);
            return (Framecost.Frames > 0 ? "ok: " : "fail: ") + Framecost.Brief();
        }
    }
}
