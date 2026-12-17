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
    // Part of GameBridge: the "autonomy" part (see the region comments). Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
        /// <summary>Mod window switch: on a joined client, log what this copy still runs on its own (logs/autonomy-*.txt). Never on host or offline.</summary>
        public static bool AutonomyLog = true;
        /// <summary>Read by the hooks before anything else: true only on a joined client with the switch on.</summary>
        public static bool AutonomyActive;
        /// <summary>Issue #2: after the first minutes in an area the hooks look at one call in eight (game-free rule, src/Autosample.cs).</summary>
        public static readonly AutonomySampler AutonomySampling = new AutonomySampler();
#if !COOP_STUBS
        #region autonomy
        // ---------------------------------------------------------------- autonomy: what a joined client's copy still runs on its own
        // Step A of the owner-approved structural change #1: a log only, nothing is skipped or changed. Three hooks feed it:
        // - GameMode.Tick (prefix + postfix): the game ticks every controller of the mode in one loop (IController.Tick
        //   over m_Controllers, each in its own try/catch). The first tick of each mode per area records its controller
        //   types; every tick counts once per mode (all controllers of a mode tick together) and the loop's time is measured.
        // - ActionList.Run (prefix + postfix): every scripted action list (ScriptZone, dialog cues, cutscene commands,
        //   triggers, spells' context actions...). Each action type in the list is counted by context (host-driven flags,
        //   conversation, cutscene, or this copy on its own); each top-level list's starter is read once from the stack.
        // - RulebookEvent.OnTrigger, one prefix on every subclass's own override (found by reflection in Main): rule
        //   types resolved here, by initiator (this player's party member, another player's, non-party, none).
        // Hot paths: a static bool, a reference compare, one dictionary lookup on a Type key and integer adds. Anything that
        // allocates (stack traces, names, new entries) happens only the first time something is seen in an area.

        const int AutoCtxLocal = 0, AutoCtxDialog = 1, AutoCtxCutscene = 2, AutoCtxHost = 3;
        static readonly string[] AutoCtxNames = { "own", "dialog", "cutscene", "host-driven" };
        const int AutoWhoNone = 0, AutoWhoMine = 1, AutoWhoOther = 2, AutoWhoNonParty = 3;
        static readonly string[] AutoWhoNames = { "no initiator", "party, mine", "party, other player's", "non-party" };
        const int AutoMaxListsPerArea = 600;
        const float AutoWriteEvery = 300f, AutoMinute = 60f, AutoWhoCacheSeconds = 3f;

        /// <summary>Set by Main.InstallAutonomyHooks: what was hooked and what not.</summary>
        public static readonly List<string> AutonomyRulesHooked = new List<string>(), AutonomyRulesSkipped = new List<string>();
        public static bool AutonomyModeHooked, AutonomyActionsHooked;

        class AutoStat
        {
            public readonly int[] Counts = new int[16];
            public DateTime First;
            public string FirstCtx, FirstCaller, Sample;
            public int Minute, Peak;
            public int Total { get { int n = 0; foreach (int c in Counts) n += c; return n; } }
        }

        class AutoMode
        {
            public GameModeType Type;
            public DateTime First;
            public long Ticks, LoopTicks, Timed;
            public int Minute, Peak;
            public object Instance;
            public readonly List<Type> Controllers = new List<Type>();
        }

        class AutoList
        {
            public string Owner, Actions;
            public DateTime First;
            public readonly int[] Runs = new int[4];
        }

        class AutoArea
        {
            public string Name;
            public DateTime First;
            public readonly AutoMode[] Modes = new AutoMode[32];
            public readonly Dictionary<Type, AutoStat> Actions = new Dictionary<Type, AutoStat>();
            public readonly Dictionary<Type, AutoStat> Rules = new Dictionary<Type, AutoStat>();
            /// <summary>Rule and action types whose run the mod itself skips here (left to the host), by count (#33).</summary>
            public readonly Dictionary<Type, int> LeftToHost = new Dictionary<Type, int>();
            /// <summary>#1115: kept by signature; the ActionList objects are only a cache emptied at each load (src/Autolists.cs).</summary>
            public readonly ListTally<Kingmaker.ElementsSystem.ActionList, AutoList> Lists = new ListTally<Kingmaker.ElementsSystem.ActionList, AutoList>(AutoMaxListsPerArea);
            public readonly int[] ListsOverCap = new int[4];
        }

        readonly List<AutoArea> _autoAreas = new List<AutoArea>();
        AutoArea _autoArea;
        object _autoAreaBp;
        string _autoStamp, _autoFile;
        DateTime _autoSince;
        float _autoLastWrite, _autoMinuteStart;
        bool _autoWasActive;
        static bool _autoBroken;
        static int _autoDepth;
        static int _autoMode;   // GameModeType of the top of the mode stack, read once per frame
        static long _autoModeStart;
        static object _autoLastRule;
        long _autoSelfTicks, _autoSelfCalls, _autoSelfTimed;
        readonly Dictionary<UnitEntityData, int> _autoWho = new Dictionary<UnitEntityData, int>();
        float _autoWhoAge;
        static System.Reflection.FieldInfo _autoControllersField;

        /// <summary>Every frame (from Tick): switch on or off, roll the per-minute counts, write the file every 5 minutes.</summary>
        void AutonomyTick()
        {
            // Also while loading: scripts that run as an area loads are part of what this copy does on its own.
            bool joined = AutonomyLog && !_autoBroken && IsWelcomedClient;
            _autoDepth = 0;   // never inside ActionList.Run here; a missed postfix cannot drift the depth
            if (joined && !_autoWasActive)
            {
                _autoWasActive = true;
                AutonomyResetData();
                Log("Co-op: client-autonomy log on (joined client, nothing is changed); written to logs/" + Path.GetFileName(_autoFile) + " every 5 minutes and on leaving");
            }
            else if (!joined && _autoWasActive)
            {
                AutonomyActive = false;
                _autoWasActive = false;
                AutonomyWrite(IsWelcomedClient ? "switched off" : "left the session");
                return;
            }
            if (!joined) { AutonomyActive = false; return; }
            AutonomyActive = true;
            // #1115: while a load runs, let go of every game object the log holds (the old area's action lists, units, the
            // last rule, game modes); the counts are kept by name. Once per load.
            if (!InGame) { if (!_autoForgot) { _autoForgot = true; AutonomyForgetObjects(); } }
            else _autoForgot = false;
            try { _autoMode = (int)Game.Instance.CurrentMode; } catch (Exception) { _autoMode = 0; }
            float now = Time.realtimeSinceStartup;
            AutonomySampling.Frame(_autoArea != null ? _autoArea.Name : null, Time.unscaledDeltaTime);   // #2: full for the first minutes in an area, then one call in eight
            if ((_autoWhoAge += Time.unscaledDeltaTime) > AutoWhoCacheSeconds) { _autoWho.Clear(); _autoWhoAge = 0; }
            if (now - _autoMinuteStart >= AutoMinute) { _autoMinuteStart = now; if (_autoArea != null) AutonomyRollMinute(_autoArea); }
            if (now - _autoLastWrite >= AutoWriteEvery) AutonomyWrite("every 5 minutes", false);
        }

        bool _autoForgot;
        /// <summary>Loads let go of: identity caches only (no counts are lost).</summary>
        public int AutonomyForgets { get; private set; }

        void AutonomyForgetObjects()
        {
            foreach (AutoArea a in _autoAreas) { a.Lists.ForgetObjects(); foreach (AutoMode m in a.Modes) if (m != null) m.Instance = null; }
            _autoWho.Clear(); _autoLastRule = null; _autoAreaBp = null; _autoArea = null;
            AutonomyForgets++;
        }

        void AutonomyResetData()
        {
            _autoAreas.Clear(); _autoArea = null; _autoAreaBp = null; _autoWho.Clear();
            _autoSelfTicks = 0; _autoSelfCalls = 0; _autoSelfTimed = 0; _autoLastRule = null;
            AutonomySampling.Reset();
            _autoSince = DateTime.Now;
            _autoStamp = _autoSince.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string folder = LeaveModFolder != null ? Path.Combine(LeaveModFolder, "logs") : LogFolder;
            _autoFile = folder == null ? null : Path.Combine(folder, "autonomy-" + _autoStamp + ".txt");
            _autoLastWrite = _autoMinuteStart = Time.realtimeSinceStartup;
        }

        static void AutonomyRollMinute(AutoArea a)
        {
            foreach (AutoMode m in a.Modes) if (m != null) { if (m.Minute > m.Peak) m.Peak = m.Minute; m.Minute = 0; }
            foreach (AutoStat s in a.Actions.Values) { if (s.Minute > s.Peak) s.Peak = s.Minute; s.Minute = 0; }
            foreach (AutoStat s in a.Rules.Values) { if (s.Minute > s.Peak) s.Peak = s.Minute; s.Minute = 0; }
        }

        /// <summary>The area this copy is in, switched only when the loaded area changes (a reference compare per call).</summary>
        AutoArea AutoCurrentArea()
        {
            object bp = AutoLoadedArea();
            if (ReferenceEquals(bp, _autoAreaBp) && _autoArea != null) return _autoArea;
            if (_autoArea != null) AutonomyRollMinute(_autoArea);
            _autoAreaBp = bp;
            string name = bp == null ? "(no area: loading or menu)" : ((BlueprintScriptableObject)bp).name;
            _autoArea = _autoAreas.FirstOrDefault(x => x.Name == name);
            if (_autoArea == null) { _autoArea = new AutoArea { Name = name, First = DateTime.Now }; _autoAreas.Add(_autoArea); }
            return _autoArea;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static object AutoLoadedArea()
        {
            var game = Game.Instance;
            return game == null ? null : game.CurrentlyLoadedArea;
        }

        static int AutoContext()
        {
            if (ApplyingRemote || SpawningForHost || StashApplying) return AutoCtxHost;
            if (_autoMode == (int)GameModeType.Dialog) return AutoCtxDialog;
            if (_autoMode == (int)GameModeType.Cutscene || _autoMode == 13 /* CutsceneGlobalMap */) return AutoCtxCutscene;
            return AutoCtxLocal;
        }

        int _autoErrors;
        /// <summary>An error inside a hook: logged once; after 100 the log switches itself off for this game (the game is never affected).</summary>
        void AutoBroke(string what, Exception ex)
        {
            if (_autoErrors++ == 0) Log("Co-op: client-autonomy log: error in " + what + " (logged once; the game is not affected): " + ex);
            if (_autoErrors < 100) return;
            _autoBroken = true; AutonomyActive = false;
            Log("Co-op: client-autonomy log switched off after 100 errors");
        }

        /// <summary>Hook, prefix on GameMode.Tick(): count the tick, and on the first tick per area note the mode's controllers.</summary>
        public void AutonomyModeTick(Kingmaker.GameModes.GameMode mode)
        {
            try
            {
                AutoArea a = AutoCurrentArea();
                int t = (int)mode.Type;
                if (t < 0 || t >= a.Modes.Length) return;
                AutoMode m = a.Modes[t];
                if (m == null) { m = a.Modes[t] = new AutoMode { Type = mode.Type, First = DateTime.Now }; }
                if (!ReferenceEquals(m.Instance, mode))
                {
                    m.Instance = mode;
                    if (_autoControllersField == null) _autoControllersField = typeof(Kingmaker.GameModes.GameMode).GetField("m_Controllers", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                    var list = _autoControllersField == null ? null : _autoControllersField.GetValue(mode) as System.Collections.IEnumerable;
                    if (list != null) foreach (object c in list) if (c != null && !m.Controllers.Contains(c.GetType())) m.Controllers.Add(c.GetType());
                }
                m.Ticks++; m.Minute++;   // always exact: two integer adds
                if (AutonomySampling.Weight() == 0) { _autoModeStart = 0; return; }   // #2: the loop is not timed on this tick
                m.Timed++;
                _autoModeStart = System.Diagnostics.Stopwatch.GetTimestamp();
            }
            catch (Exception ex) { AutoBroke("the controller-loop hook", ex); }
        }

        /// <summary>Hook, postfix on GameMode.Tick(): the controller loop's time.</summary>
        public void AutonomyModeTicked(Kingmaker.GameModes.GameMode mode)
        {
            if (_autoModeStart == 0 || _autoArea == null) return;
            long spent = System.Diagnostics.Stopwatch.GetTimestamp() - _autoModeStart;
            _autoModeStart = 0;
            int t = (int)mode.Type;
            if (t >= 0 && t < _autoArea.Modes.Length && _autoArea.Modes[t] != null) _autoArea.Modes[t].LoopTicks += spent;
        }

        /// <summary>Hook, prefix on ActionList.Run(): count each action type in the list by context; note a new top-level list's starter.</summary>
        public void AutonomyActions(Kingmaker.ElementsSystem.ActionList list)
        {
            int depth = _autoDepth++;
            int w = AutonomySampling.Weight();
            if (w == 0) return;   // #2: this call is left out; the ones looked at count w times
            long t0 = (_autoSelfCalls++ & 63) == 0 ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;   // time one call in 64
            try
            {
                var actions = list.Actions;
                if (actions == null || actions.Length == 0) return;
                AutoArea a = AutoCurrentArea();
                int ctx = AutoContext();
                string caller = null;
                if (depth == 0)
                {
                    AutoList l;
                    if (!a.Lists.TryFind(list, out l))
                    {
                        string owner = caller = AutoCaller();
                        var names = new System.Text.StringBuilder();
                        foreach (var act in actions) if ((object)act != null) { if (names.Length > 0) names.Append(", "); if (names.Length > 300) { names.Append("..."); break; } names.Append(act.GetType().Name); }
                        string acts = names.ToString();
                        l = a.Lists.Take(list, owner + "|" + acts, () => new AutoList { Owner = owner, Actions = acts, First = DateTime.Now });
                    }
                    if (l != null) l.Runs[ctx] += w;
                    else a.ListsOverCap[ctx] += w;
                }
                for (int i = 0; i < actions.Length; i++)
                {
                    var act = actions[i];
                    if ((object)act == null) continue;
                    Type type = act.GetType();
                    if (ActionLeftToHost(act)) { AutoLeftToHost(a, type, w); continue; }   // #33: its run is skipped here
                    AutoStat s;
                    if (!a.Actions.TryGetValue(type, out s))
                    {
                        s = new AutoStat { First = DateTime.Now, FirstCtx = AutoCtxNames[ctx] };
                        s.FirstCaller = caller ?? AutoCaller();
                        caller = s.FirstCaller;
                        try { s.Sample = act.name; } catch (Exception) { }
                        a.Actions[type] = s;
                    }
                    s.Counts[ctx] += w; s.Minute += w;
                }
            }
            catch (Exception ex) { AutoBroke("the scripted-actions hook", ex); }
            finally { if (t0 != 0) { _autoSelfTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0; _autoSelfTimed++; } }
        }

        static void AutoLeftToHost(AutoArea a, Type type, int weight)
        {
            int n;
            a.LeftToHost.TryGetValue(type, out n);
            a.LeftToHost[type] = n + weight;
        }

        /// <summary>Hook, postfix on ActionList.Run().</summary>
        public static void AutonomyActionsDone() { if (_autoDepth > 0) _autoDepth--; }

        /// <summary>Hook, prefix on every RulebookEvent subclass's own OnTrigger(RulebookEventContext): count the rule by initiator.</summary>
        public void AutonomyRule(Kingmaker.RuleSystem.RulebookEvent rule)
        {
            if (ReferenceEquals(rule, _autoLastRule)) return;   // an override calling base.OnTrigger (RuleCachedPerceptionCheck)
            _autoLastRule = rule;
            int w = AutonomySampling.Weight();
            if (w == 0) return;   // #2: this call is left out; the ones looked at count w times
            long t0 = (_autoSelfCalls++ & 63) == 0 ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;   // time one call in 64
            try
            {
                AutoArea a = AutoCurrentArea();
                if (OutcomeLeftToHost(rule)) { AutoLeftToHost(a, rule.GetType(), w); return; }   // #33: OutcomePrefix skips its OnTrigger here
                int ctx = AutoContext();
                int who = AutoWho(rule.Initiator);
                Type type = rule.GetType();
                AutoStat s;
                if (!a.Rules.TryGetValue(type, out s))
                {
                    s = new AutoStat { First = DateTime.Now, FirstCtx = AutoCtxNames[ctx] + ", " + AutoWhoNames[who] + (_autoDepth > 0 ? ", inside scripted actions" : "") };
                    s.FirstCaller = AutoCaller();
                    a.Rules[type] = s;
                }
                s.Counts[ctx * 4 + who] += w; s.Minute += w;
            }
            catch (Exception ex) { AutoBroke("the rules hook", ex); }
            finally { if (t0 != 0) { _autoSelfTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0; _autoSelfTimed++; } }
        }

        int AutoWho(UnitEntityData unit)
        {
            if (unit == null) return AutoWhoNone;
            int who;
            if (_autoWho.TryGetValue(unit, out who)) return who;
            try { who = !IsPartyMember(unit) ? AutoWhoNonParty : OwnedHere(unit) ? AutoWhoMine : AutoWhoOther; }
            catch (Exception) { return AutoWhoNone; }   // party not readable (loading): not cached
            _autoWho[unit] = who;
            return who;
        }

        /// <summary>The first game methods on the stack that are not the action list, an action, a rule or this mod: who started it.</summary>
        static string AutoCaller()
        {
            try
            {
                var trace = new System.Diagnostics.StackTrace(2, false);
                var text = new System.Text.StringBuilder();
                int taken = 0;
                for (int i = 0; i < trace.FrameCount && taken < 3; i++)
                {
                    var m = trace.GetFrame(i).GetMethod();
                    Type t = m == null ? null : m.DeclaringType;
                    if (t == null || t.Assembly == typeof(GameBridge).Assembly) continue;
                    string ns = t.Namespace ?? "";
                    if (ns.StartsWith("Harmony") || ns.StartsWith("MonoMod") || ns == "Kingmaker.ElementsSystem" || ns.StartsWith("Kingmaker.RuleSystem")) continue;
                    if (t.Name == "DynamicMethodDefinition" || m.Name.Contains("_Patch")) continue;   // Harmony 2's replacement of a patched method
                    if (typeof(Kingmaker.ElementsSystem.GameAction).IsAssignableFrom(t)) continue;
                    while (t.DeclaringType != null && t.Name.StartsWith("<")) t = t.DeclaringType;   // closures and iterators: their owner
                    if (text.Length > 0) text.Append(" < ");
                    text.Append(t.Name).Append('.').Append(m.Name);
                    taken++;
                }
                return text.Length == 0 ? "(unknown)" : text.ToString();
            }
            catch (Exception) { return "(unknown)"; }
        }

        /// <summary>The client-autonomy section, newest area first within the order they were seen.</summary>
        string AutonomyReport(string why)
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("== client-autonomy ==");
            sb.AppendLine("What this joined client's copy ran on its own (log only; the log skips nothing; what the mod already leaves to the host is listed apart under 'left to the host'). Mod " + ModVersionText + ", protocol " + Protocol.Version + ".");
            sb.AppendLine("Since " + _autoSince.ToString("yyyy-MM-dd HH:mm:ss", inv) + ", written " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", inv) + " (" + why + ").");
            sb.AppendLine("Hooks: controller loop " + (AutonomyModeHooked ? "yes" : "NO") + ", scripted actions " + (AutonomyActionsHooked ? "yes" : "NO") +
                ", rule types " + AutonomyRulesHooked.Count + (AutonomyRulesSkipped.Count > 0 ? "; rule types not hooked: " + string.Join(", ", AutonomyRulesSkipped.ToArray()) : "; none skipped"));
            double nsPerCall = _autoSelfTimed == 0 ? 0 : _autoSelfTicks * 1e9 / System.Diagnostics.Stopwatch.Frequency / _autoSelfTimed;
            sb.AppendLine("Cost of the action and rule hooks: " + _autoSelfCalls + " calls, " + nsPerCall.ToString("0", inv) + " ns per call on average (one call in 64 timed; first sightings included)" + (_autoErrors > 0 ? "; errors in the hooks: " + _autoErrors : "") + (_autoBroken ? "; SWITCHED OFF after 100 errors" : ""));
            sb.AppendLine(AutonomySampling.Describe());
            sb.AppendLine("Contexts: own = this copy on its own; dialog = during a conversation (host-paced, run here); cutscene = during a cutscene; host-driven = while applying something from the host or another player (ApplyingRemote, SpawningForHost, StashApplying).");
            foreach (AutoArea a in _autoAreas)
            {
                sb.AppendLine();
                sb.AppendLine("-- area " + a.Name + " (first here " + a.First.ToString("HH:mm:ss", inv) + ")");
                var controllers = new Dictionary<Type, long[]>();   // ticks, peak per minute
                var controllerFirst = new Dictionary<Type, DateTime>();
                var controllerModes = new Dictionary<Type, List<string>>();
                foreach (AutoMode m in a.Modes)
                {
                    if (m == null) continue;
                    double ms = m.Timed == 0 ? 0 : m.LoopTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency / m.Timed;
                    sb.AppendLine("  mode " + m.Type + ": " + m.Ticks + " ticks (peak " + Math.Max(m.Peak, m.Minute) + "/min, this minute " + m.Minute + "), controller loop " + ms.ToString("0.000", inv) + " ms per tick, first " + m.First.ToString("HH:mm:ss", inv) + ", " + m.Controllers.Count + " controllers");
                    foreach (Type c in m.Controllers)
                    {
                        long[] v;
                        if (!controllers.TryGetValue(c, out v)) { controllers[c] = v = new long[2]; controllerFirst[c] = m.First; controllerModes[c] = new List<string>(); }
                        v[0] += m.Ticks; v[1] += Math.Max(m.Peak, m.Minute);
                        if (m.First < controllerFirst[c]) controllerFirst[c] = m.First;
                        controllerModes[c].Add(m.Type.ToString());
                    }
                }
                sb.AppendLine("  controllers ticked here (" + controllers.Count + "): name, first tick, ticks, peak/min (sum over modes), modes");
                foreach (var kv in controllers.OrderByDescending(x => x.Value[0]).ThenBy(x => x.Key.Name))
                    sb.AppendLine("    " + kv.Key.Name + "  " + controllerFirst[kv.Key].ToString("HH:mm:ss", inv) + "  " + kv.Value[0] + "  " + kv.Value[1] + "  " + string.Join("/", controllerModes[kv.Key].ToArray()));
                sb.AppendLine("  scripted action types run here (" + a.Actions.Count + "): name: own/dialog/cutscene/host-driven, peak/min, first seen, first context, first starter, sample element");
                foreach (var kv in a.Actions.OrderByDescending(x => x.Value.Counts[AutoCtxLocal]).ThenByDescending(x => x.Value.Total).ThenBy(x => x.Key.Name))
                {
                    AutoStat s = kv.Value;
                    sb.AppendLine("    " + kv.Key.Name + ": " + s.Counts[0] + "/" + s.Counts[1] + "/" + s.Counts[2] + "/" + s.Counts[3] + ", " + Math.Max(s.Peak, s.Minute) + "/min, " + s.First.ToString("HH:mm:ss", inv) + ", " + s.FirstCtx + ", " + s.FirstCaller + (string.IsNullOrEmpty(s.Sample) ? "" : ", " + s.Sample));
                }
                sb.AppendLine("  top-level action lists started here (" + a.Lists.Count + (a.ListsOverCap.Sum() > 0 ? ", more not itemised: " + string.Join("/", a.ListsOverCap.Select(n => n.ToString()).ToArray()) + " runs" : "") + "): starter: runs own/dialog/cutscene/host-driven, first, actions");
                foreach (var g in a.Lists.Values.GroupBy(l => l.Owner).OrderByDescending(g => g.Sum(l => l.Runs[0])).ThenByDescending(g => g.Sum(l => l.Runs.Sum())))
                {
                    int[] runs = new int[4];
                    foreach (AutoList l in g) for (int i = 0; i < 4; i++) runs[i] += l.Runs[i];
                    sb.AppendLine("    " + g.Key + ": " + g.Count() + " list(s), runs " + runs[0] + "/" + runs[1] + "/" + runs[2] + "/" + runs[3] + ", first " + g.Min(l => l.First).ToString("HH:mm:ss", inv));
                    foreach (AutoList l in g.OrderByDescending(l => l.Runs.Sum()).Take(8))
                        sb.AppendLine("      " + l.Runs[0] + "/" + l.Runs[1] + "/" + l.Runs[2] + "/" + l.Runs[3] + "  [" + l.Actions + "]");
                }
                if (a.LeftToHost.Count > 0)
                {
                    sb.AppendLine("  left to the host (" + a.LeftToHost.Count + "): rule and action types the mod already skips here (damage/healing results, summons), not counted above or below: name: count");
                    foreach (var kv in a.LeftToHost.OrderByDescending(x => x.Value).ThenBy(x => x.Key.Name))
                        sb.AppendLine("    " + kv.Key.Name + ": " + kv.Value);
                }
                sb.AppendLine("  rule types resolved here (" + a.Rules.Count + "): name: total; per context and initiator (mine/other player's/non-party/none) where not zero; peak/min; first seen; first context; first caller");
                foreach (var kv in a.Rules.OrderByDescending(x => x.Value.Total).ThenBy(x => x.Key.Name))
                {
                    AutoStat s = kv.Value;
                    var parts = new List<string>();
                    for (int c = 0; c < 4; c++)
                    {
                        int mine = s.Counts[c * 4 + AutoWhoMine], other = s.Counts[c * 4 + AutoWhoOther], non = s.Counts[c * 4 + AutoWhoNonParty], none = s.Counts[c * 4 + AutoWhoNone];
                        if (mine + other + non + none > 0) parts.Add(AutoCtxNames[c] + " " + mine + "/" + other + "/" + non + "/" + none);
                    }
                    sb.AppendLine("    " + kv.Key.Name + ": " + s.Total + "; " + string.Join("; ", parts.ToArray()) + "; " + Math.Max(s.Peak, s.Minute) + "/min; " + s.First.ToString("HH:mm:ss", inv) + "; " + s.FirstCtx + "; " + s.FirstCaller);
                }
            }
            return sb.ToString();
        }

        /// <summary>Write logs/autonomy-&lt;join time&gt;.txt (the whole section, rewritten each time).</summary>
        void AutonomyWrite(string why, bool now = true)
        {
            _autoLastWrite = Time.realtimeSinceStartup;
            if (_autoFile == null || _autoAreas.Count == 0) return;
            string file = _autoFile, text;
            try { text = LogScrub.Clean(AutonomyReport(why)); }   // #79
            catch (Exception ex) { Once("autonomy-report", "Co-op: could not put the client-autonomy log together: " + ex.Message); return; }
            Action write = () =>
            {
                try { Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllText(file, text); }
                catch (Exception ex) { _autoWriteError = ex.Message; }
            };
            if (_autoWriteError != null) { Once("autonomy-write", "Co-op: could not write the client-autonomy log: " + _autoWriteError); }
            if (now) write();
            else LoadmemDefer("autonomy-write", () => System.Threading.ThreadPool.QueueUserWorkItem(_ => write()));   // the 5-minute write: no disk wait in a frame; #424: not during a load (switch "loadquiet")
        }
        volatile string _autoWriteError;

        /// <summary>The game is closing (Main.OnQuitting): write what was seen.</summary>
        public void AutonomyQuit() { if (_autoWasActive) AutonomyWrite("the game is closing"); }

        /// <summary>"Save my logs": bring the file up to date, then add the client-autonomy logs of the last three days.</summary>
        /// <summary>Main thread, before a logs or report bundle lists its files: the autonomy file brought up to date.</summary>
        void AutonomyWriteForLogs() { if (_autoWasActive) AutonomyWrite("Save my logs"); }

        /// <summary>Any thread: lists the autonomy files (AutonomyWriteForLogs wrote the newest first).</summary>
        void AutonomyAddReports(string logs, Action<string, string> add)
        {
            try
            {
                foreach (FileInfo f in new DirectoryInfo(logs).GetFiles("autonomy-*.txt").Where(f => f.LastWriteTime > DateTime.Now.AddDays(-3)).OrderByDescending(f => f.LastWriteTimeUtc).Take(10))
                    add("autonomy", f.FullName);
            }
            catch (Exception) { }
        }

        /// <summary>Bot action "autonomy [reset]": a one-line summary for the result file (and the file written); reset starts over.</summary>
        string AutonomyBotAction(string[] w)
        {
            if (w.Length == 0 || w[0] != "autonomy") return null;
            if (w.Length > 1 && w[1] == "reset")
            {
                if (!_autoWasActive) return "ok: autonomy log not running here (" + (AutonomyLog ? "not a joined client" : "switched off") + "); nothing to reset";
                AutonomyResetData();
                return "ok: autonomy log reset; new file " + Path.GetFileName(_autoFile);
            }
            if (!_autoWasActive) return "ok: autonomy log not running here (" + (AutonomyLog ? (_autoBroken ? "off after 100 errors" : "not a joined client") : "switched off") + "); hooks: rules " + AutonomyRulesHooked.Count + ", skipped " + AutonomyRulesSkipped.Count;
            AutonomyWrite("bot");
            var controllers = new HashSet<Type>();
            var actions = new Dictionary<Type, int>(); var rules = new Dictionary<Type, int>();
            int lists = 0;
            foreach (AutoArea a in _autoAreas)
            {
                foreach (AutoMode m in a.Modes) if (m != null) foreach (Type c in m.Controllers) controllers.Add(c);
                foreach (var kv in a.Actions) { int n; actions.TryGetValue(kv.Key, out n); actions[kv.Key] = n + kv.Value.Counts[AutoCtxLocal]; }
                foreach (var kv in a.Rules) { int n; rules.TryGetValue(kv.Key, out n); int own = 0; for (int i = 0; i < 4; i++) own += kv.Value.Counts[AutoCtxLocal * 4 + i]; rules[kv.Key] = n + own; }
                lists += a.Lists.Count;
            }
            Func<Dictionary<Type, int>, string> top = d => string.Join(", ", d.Where(x => x.Value > 0).OrderByDescending(x => x.Value).Take(6).Select(x => x.Key.Name + "x" + x.Value).ToArray());
            double ns = _autoSelfTimed == 0 ? 0 : _autoSelfTicks * 1e9 / System.Diagnostics.Stopwatch.Frequency / _autoSelfTimed;
            return "ok: autonomy areas=" + _autoAreas.Count + " controllers=" + controllers.Count + " action-types=" + actions.Count + " (own " + actions.Values.Sum() + ": " + top(actions) + ")"
                + " lists=" + lists + " rule-types=" + rules.Count + " (own " + rules.Values.Sum() + ": " + top(rules) + ") cost=" + ns.ToString("0", CultureInfo.InvariantCulture) + "ns/call file=" + Path.GetFileName(_autoFile);
        }
        #endregion
#else
        void AutonomyTick() { }
        public void AutonomyQuit() { }
        void AutonomyAddReports(string logs, Action<string, string> add) { }
        void AutonomyWriteForLogs() { }
        string AutonomyBotAction(string[] w) { return null; }
#endif
    }
}
