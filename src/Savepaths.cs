using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    // Game-free rules for the test bot's save-path actions (#331 items 1 and 3, #354 F): the game's own quicksave and
    // autosave started on purpose while player 2's orders are in flight, and the client's rescue save (#24).
    // The game part is src/Game/GameBridge.BotSaves.cs; it feeds these classes one frame at a time.

    /// <summary>
    /// #361: when the host counts as writing a save (IGame.SaveInProgress), for the session's held requests (#23), its
    /// lobby area (#42) and the loading refusal (#344). The game runs every save, its own quicksave and autosave as
    /// well as the mod's, as a loading process tagged Save, so InGame is false for its whole length; before #361 only
    /// the mod's own saves and the game's short commit at the end counted, and orders in the rest were refused.
    /// An area change, a teleport, a rest or the load of a save runs under another tag and is not a save.
    /// </summary>
    public static class HostSave
    {
        /// <summary>LoadingProcessTag.Save in 2.1.7b (None=0, Save=1, ReloadMechanics=2, ReloadLight=3, Camping=4,
        /// TeleportParty=5, ShowCityBuilder=6). Game.SaveGame always starts its routine with this tag.</summary>
        public const int SaveTag = 1;

        /// <summary>The game's loading process is running and its current process is a save.</summary>
        public static bool LoadingIsSave(bool loading, int currentTag)
        {
#if COOP_MUT
            if (Mut.On("hostsave_any_loading")) return loading;   // twin: an area change or a load counts as a save
#endif
            return loading && currentTag == SaveTag;
        }

        /// <summary>A save is being written: the mod's own (<paramref name="modSave"/>), the game's commit stage, or
        /// a save routine running as the game's loading process (<paramref name="gameSaveRunning"/>, LoadingIsSave).</summary>
        public static bool Writing(bool modSave, bool commit, bool gameSaveRunning)
        {
#if COOP_MUT
            if (Mut.On("hostsave_game_save_missed")) gameSaveRunning = false;   // twin: the game's own save is not counted (#361)
#endif
            return modSave || commit || gameSaveRunning;
        }
    }

    /// <summary>What the game part sees in one frame while a game save is watched.</summary>
    public struct SaveFrame
    {
        /// <summary>IGame.InGame: in an area and no loading process running (a game save runs as a loading process).</summary>
        public bool InGame;
        /// <summary>IGame.SaveInProgress as the session sees it (HostSave.Writing: the mod's own save, the game's own
        /// save routine, or the game's commit stage; before #361 the game's own routine was missing).</summary>
        public bool SaveInProgress;
        /// <summary>The game's loading process is a save (LoadingProcess.CurrentProcessTag == Save).</summary>
        public bool SaveRunning;
        /// <summary>Host: a player is joining, getting a save or loading (Session.AnyPlayerBusyLoading).</summary>
        public bool PlayerLoading;
        /// <summary>The game would start a save now (a quiet moment, no other save being written).</summary>
        public bool CanStart;
        /// <summary>Host: requests held right now while it saves (Session.HeldWhileSavingCount).</summary>
        public int HeldNow;
    }

    /// <summary>
    /// One of the game's own saves (quick or auto), started after a delay or when a player starts loading, and what
    /// the copy looked like while it ran: how long it was out of the game, how much of that the session counted as
    /// "saving" (orders held, #23) and how much not (the gap: orders refused as "the host was loading", #344).
    /// </summary>
    public sealed class SaveWatch
    {
        public enum Phase { Idle, Armed, Started, Running, Done, Failed }

        /// <summary>Seconds a started save may take to show up as a loading process before it counts as refused.</summary>
        public const double StartSeconds = 5;
        /// <summary>Seconds a running save may take before the watch gives up.</summary>
        public const double RunSeconds = 90;

        public Phase State { get; private set; }
        public string Kind { get; private set; } = "";
        public string Why { get; private set; } = "";
        public double OutSeconds { get; private set; }
        public double SavingSeconds { get; private set; }
        public double GapSeconds { get; private set; }
        public int OutFrames { get; private set; }
        public int GapFrames { get; private set; }
        /// <summary>Seconds of the out-of-game stretch in which the game's loading process was a save.</summary>
        public double TaggedSeconds { get; private set; }
        /// <summary>Seconds from arming to the start of the save.</summary>
        public double WaitedSeconds { get; private set; }
        /// <summary>A player was loading when the save started.</summary>
        public bool PlayerWasLoading { get; private set; }
        /// <summary>The most requests held at once while the save ran (host).</summary>
        public int MaxHeld { get; private set; }

        double _delay, _maxWait, _phaseTime;
        bool _whenLoading;
        int[] _countsAtStart;

        /// <summary>Arms a save of <paramref name="kind"/> ("quick" or "auto"), after <paramref name="delay"/> s or, with
        /// <paramref name="whenLoading"/>, as soon as a player is loading; null, or why not.</summary>
        public string Arm(string kind, double delay, bool whenLoading, double maxWait)
        {
            if (kind != "quick" && kind != "auto") return "the kind is quick or auto";
            if (delay < 0 || delay > 600 || double.IsNaN(delay)) return "the delay is 0 to 600 seconds";
            if (State == Phase.Armed || State == Phase.Started || State == Phase.Running) return "a " + Kind + " save is already " + State.ToString().ToLowerInvariant();
            Kind = kind; _delay = delay; _whenLoading = whenLoading; _maxWait = Math.Max(1, maxWait);
            Why = ""; OutSeconds = SavingSeconds = GapSeconds = TaggedSeconds = WaitedSeconds = 0; OutFrames = GapFrames = MaxHeld = 0; PlayerWasLoading = false;
            _phaseTime = 0; _countsAtStart = null;
            State = Phase.Armed;
            return null;
        }

        /// <summary>One frame. True when the caller must start the game's save now (and then call Started).</summary>
        public bool Frame(double dt, SaveFrame f)
        {
            if (dt < 0 || double.IsNaN(dt)) dt = 0;
            _phaseTime += dt;
            switch (State)
            {
                case Phase.Armed:
                    WaitedSeconds = _phaseTime;
                    bool due = _whenLoading ? f.PlayerLoading : _phaseTime >= _delay;
                    if (due && f.CanStart) { PlayerWasLoading = f.PlayerLoading; return true; }
                    if (_phaseTime > (_whenLoading ? 0 : _delay) + _maxWait)
                        Fail(_whenLoading ? (f.PlayerLoading ? "a player was loading, but the game could not save" : "no player started loading") + " within " + Fmt(_maxWait) + " s"
                                          : "the game could not save within " + Fmt(_maxWait) + " s of the delay (combat, a conversation, a cutscene or another save)");
                    return false;
                case Phase.Started:
                    if (f.HeldNow > MaxHeld) MaxHeld = f.HeldNow;
                    if (!f.InGame || f.SaveRunning) { State = Phase.Running; _phaseTime = 0; Count(dt, f); return false; }
                    if (_phaseTime > StartSeconds) Fail("the game did not start the save within " + Fmt(StartSeconds) + " s (it refused it, or the autosave is switched off in its options)");
                    return false;
                case Phase.Running:
                    if (f.HeldNow > MaxHeld) MaxHeld = f.HeldNow;
                    if (f.InGame && !f.SaveInProgress && !f.SaveRunning) { State = Phase.Done; return false; }
                    Count(dt, f);
                    if (_phaseTime > RunSeconds) Fail("the save was still running after " + Fmt(RunSeconds) + " s");
                    return false;
            }
            return false;
        }

        void Count(double dt, SaveFrame f)
        {
            if (f.InGame) return;   // the commit stage after the loading process: orders run as usual then
            OutSeconds += dt; OutFrames++;
            if (f.SaveRunning) TaggedSeconds += dt;
            bool saving = f.SaveInProgress;
#if COOP_MUT
            if (Mut.On("savewatch_gap_as_saving")) saving = true;   // twin: the stretch the session misses is counted as saving
#endif
            if (saving) SavingSeconds += dt;
            else { GapSeconds += dt; GapFrames++; }
        }

        /// <summary>The caller tried to start the save: <paramref name="error"/> null when the game's call returned.
        /// <paramref name="counts"/>: the session's counters (CounterNames order) at that moment.</summary>
        public void Started(string error, int[] counts)
        {
            if (State != Phase.Armed) return;
            if (error != null) { Fail("the game's save call failed: " + error); return; }
            _countsAtStart = counts == null ? null : (int[])counts.Clone();
            State = Phase.Started; _phaseTime = 0;
        }

        void Fail(string why) { Why = why; State = Phase.Failed; }

        /// <summary>The session counters the report shows as differences since the save started.</summary>
        public static readonly string[] CounterNames = { "replayed", "dropped", "refused-loading", "pauses-late", "refusals" };

        /// <summary>
        /// The answer to "game-save-report": "fail:" while the save is armed or running (so a retry waits), "fail:"
        /// when it failed or an expectation is not met, else "ok:" with the figures. Expectations: "nogap" (the session
        /// counted the whole out-of-game stretch as a save), "held" (some request was held), "norefused" (no order was
        /// refused as "the host was loading"), "tagged" (the game's loading process said Save).
        /// </summary>
        public string Report(int[] countsNow, IList<string> expect)
        {
            if (State == Phase.Idle) return "fail: no game save was asked for (game-save quick|auto first)";
            if (State == Phase.Armed) return "fail: the " + Kind + " save has not started yet (waited " + Fmt(WaitedSeconds) + " s)";
            if (State == Phase.Started || State == Phase.Running) return "fail: the " + Kind + " save is still running";
            if (State == Phase.Failed) return "fail: " + Why;
            int[] d = Deltas(countsNow);
            var parts = new List<string>();
            parts.Add("held at most " + MaxHeld + " at once");
            for (int i = 0; i < CounterNames.Length; i++) parts.Add(CounterNames[i] + " " + (d == null ? "?" : d[i].ToString(CultureInfo.InvariantCulture)));
            string text = Kind + " save" + (PlayerWasLoading ? " (started while a player was loading)" : "") + ": out of the game " + Fmt(OutSeconds) + " s in " + OutFrames + " frames, the game's save process "
                + Fmt(TaggedSeconds) + " s; the session saw a save for " + Fmt(SavingSeconds) + " s and no save (the gap) for " + Fmt(GapSeconds) + " s in " + GapFrames + " frames; since the start: " + string.Join(", ", parts.ToArray());
            var failed = new List<string>();
            foreach (string e in expect ?? new string[0])
            {
                if (e == "nogap") { if (GapFrames > 0) failed.Add("the session did not count " + Fmt(GapSeconds) + " s of the save as a save (orders then are refused, not held)"); }
                else if (e == "held") { if (MaxHeld == 0 && (d == null || d[0] == 0)) failed.Add("no request was held while the game saved"); }
                else if (e == "norefused") { if (d == null || d[2] > 0) failed.Add((d == null ? "?" : d[2].ToString(CultureInfo.InvariantCulture)) + " order(s) refused as 'the host was loading'"); }
                else if (e == "tagged") { if (TaggedSeconds <= 0) failed.Add("the game's loading process never said Save"); }
                else failed.Add("unknown expectation '" + e + "' (nogap, held, norefused, tagged)");
            }
            return (failed.Count == 0 ? "ok: " : "fail: " + string.Join("; ", failed.ToArray()) + " - ") + text;
        }

        int[] Deltas(int[] now)
        {
            if (_countsAtStart == null || now == null || now.Length != _countsAtStart.Length) return null;
            var d = new int[now.Length];
            for (int i = 0; i < now.Length; i++) d[i] = now[i] - _countsAtStart[i];
            return d;
        }

        static string Fmt(double s) { return s.ToString("0.0", CultureInfo.InvariantCulture); }
    }

    /// <summary>
    /// Player 2's burst of requests while the host's game saves: from a start delay, one request every few tenths of
    /// a second for a while, in turn a move (alternately +1 m and -1 m), a toggle (on, off, ...) and a pause or unpause.
    /// It always ends in a known state, whatever was cut short: back at the start point, the toggle on, unpaused.
    /// </summary>
    public sealed class SaveBurst
    {
        public bool Running { get; private set; }
        public bool Finished { get; private set; }
        public int Sent { get; private set; }
        public int Failed { get; private set; }
        public string LastFailure { get; private set; } = "";
        readonly List<string[]> _plan = new List<string[]>();
        double _clock, _start, _every;
        int _next;

        /// <summary>The requests, in order, with "{unit}" and "{toggle}" for the caller to fill.</summary>
        public static List<string[]> Plan(int count)
        {
            var plan = new List<string[]>();
            int moves = 0; bool toggleOn = false, paused = false;
            for (int i = 0; i < count; i++)
            {
                if (i % 3 == 0) { plan.Add(new[] { "move", "{unit}", moves % 2 == 0 ? "1" : "-1", "0" }); moves++; }
                else if (i % 3 == 1) { toggleOn = !toggleOn; plan.Add(new[] { "toggle", "{unit}", "{toggle}", toggleOn ? "on" : "off" }); }
                else { paused = !paused; plan.Add(new[] { paused ? "pause" : "unpause" }); }
            }
#if COOP_MUT
            if (Mut.On("saveburst_no_putback")) return plan;   // twin: a burst cut short leaves the toggle off, paused or moved
#endif
            if (moves % 2 == 1) plan.Add(new[] { "move", "{unit}", "-1", "0" });
            if (!toggleOn) plan.Add(new[] { "toggle", "{unit}", "{toggle}", "on" });
            if (paused) plan.Add(new[] { "unpause" });
            return plan;
        }

        /// <summary>Starts a burst; null, or why not.</summary>
        public string Start(string unit, string toggle, double startAfter, double seconds, double every)
        {
            if (Running) return "a burst is running already";
            if (string.IsNullOrEmpty(unit) || string.IsNullOrEmpty(toggle)) return "save-burst <unit> <toggle name part> [start s] [seconds] [every s]";
            if (startAfter < 0 || seconds <= 0 || seconds > 120 || every < 0.1 || every > 10) return "start 0 or more, seconds up to 120, every 0.1 to 10 s";
            int count = Math.Max(1, (int)Math.Floor(seconds / every));
            _plan.Clear();
            foreach (string[] w in Plan(count))
            {
                var filled = new string[w.Length];
                for (int i = 0; i < w.Length; i++) filled[i] = w[i] == "{unit}" ? unit : w[i] == "{toggle}" ? toggle : w[i];
                _plan.Add(filled);
            }
            _clock = 0; _start = startAfter; _every = every; _next = 0; Sent = 0; Failed = 0; LastFailure = "";
            Running = true; Finished = false;
            return null;
        }

        public int Planned { get { return _plan.Count; } }

        /// <summary>One frame: the request to make now, or null. The closing requests come one per frame after the burst.</summary>
        public string[] Frame(double dt)
        {
            if (!Running) return null;
            _clock += dt;
            if (_next >= _plan.Count) { Running = false; Finished = true; return null; }
            if (_clock < _start + _next * _every) return null;
            return _plan[_next++];
        }

        /// <summary>The answer of the request Frame returned.</summary>
        public void Answer(string result)
        {
            Sent++;
            if (result == null || !result.StartsWith("ok", StringComparison.Ordinal)) { Failed++; LastFailure = result ?? "(no answer)"; }
            if (_next >= _plan.Count) { Running = false; Finished = true; }
        }

        /// <summary>The answer to "save-burst-report": "fail:" while it runs, or when a request failed here.</summary>
        public string Report()
        {
            if (!Running && !Finished) return "fail: no burst was started (save-burst first)";
            if (Running) return "fail: the burst is still running (" + Sent + " of " + _plan.Count + " requests made)";
            string text = Sent + " of " + _plan.Count + " requests made, " + Failed + " failed on this copy";
            return Failed == 0 ? "ok: " + text : "fail: " + text + " (last: " + LastFailure + ")";
        }
    }

    /// <summary>
    /// One bot action run later from the frame tick ("later 1.5 recover-ask-save"), so a copy can act while the other
    /// copy's bot holds its steps (the host holds them while its own game saves or loads). One at a time.
    /// </summary>
    public sealed class BotLater
    {
        string[] _words;
        double _at, _clock;
        string _when;   // "when": the condition the action waits for (null: a plain delay)
        public string Result { get; private set; } = "";
        public bool Pending { get { return _words != null; } }

        /// <summary>Null, or why not.</summary>
        public string Arm(double seconds, string[] words)
        {
            if (Pending) return "an action is waiting already (" + string.Join(" ", _words) + ")";
            if (words == null || words.Length == 0 || seconds < 0 || seconds > 600 || double.IsNaN(seconds)) return "later <0-600 s> <action> [args]";
            if (words[0] == "later" || words[0] == "later-report") return "later cannot run itself";
            _words = (string[])words.Clone(); _at = seconds; _clock = 0; Result = ""; _when = null;
            return null;
        }

        /// <summary>Conditions "when" can wait for (the game layer says each frame whether it holds).</summary>
        public static readonly string[] Conditions = { "host-busy", "player-busy" };

        /// <summary>
        /// "when &lt;condition&gt; &lt;max s&gt; &lt;action&gt;" (soak 2026-12-08): run the action on the first frame the
        /// condition holds (host-busy: on a joined copy, the host is saving or loading; player-busy: on the host, a
        /// player is loading or saving), so it lands inside the other copy's save; after max seconds without it the
        /// action is dropped and later-report answers "skip:". Null, or why not.
        /// </summary>
        public string ArmWhen(string condition, double maxSeconds, string[] words)
        {
            if (Array.IndexOf(Conditions, condition) < 0 || maxSeconds <= 0 || maxSeconds > 600 || double.IsNaN(maxSeconds))
                return "when <" + string.Join("|", Conditions) + "> <1-600 s> <action> [args]";
            string why = Arm(maxSeconds, words);
            if (why != null) return why.StartsWith("later <", StringComparison.Ordinal) ? "when <" + string.Join("|", Conditions) + "> <1-600 s> <action> [args]" : why;
            _when = condition;
            return null;
        }

        /// <summary>The condition an armed "when" waits for, or null.</summary>
        public string WaitsFor { get { return _words != null ? _when : null; } }

        /// <summary>One frame of a "when": the action to run now (the condition holds), or null; past the time limit the
        /// action is dropped with a skip.</summary>
        public string[] Frame(double dt, bool conditionNow)
        {
            if (_words == null) return null;
            if (_when == null) return Frame(dt);
            _clock += dt;
            if (conditionNow) { string[] w = _words; _words = null; _when = null; return w; }
            if (_clock >= _at) { Result = "skip: " + _when + " did not happen within " + _at.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " s ('" + string.Join(" ", _words) + "' not run)"; _words = null; _when = null; }
            return null;
        }

        /// <summary>One frame: the action to run now, or null.</summary>
        public string[] Frame(double dt)
        {
            if (_words == null) return null;
            _clock += dt;
#if COOP_MUT
            if (!Mut.On("botlater_runs_at_once"))   // twin: the later action runs at once
#endif
            if (_clock < _at) return null;
            string[] w = _words; _words = null;
            return w;
        }

        public void Answer(string result) { Result = result ?? "(no answer)"; }

        /// <summary>The answer to "later-report": "fail:" while waiting (so a retry waits), else the action's own verdict.</summary>
        public string Report()
        {
            if (Pending) return "fail: the later action has not run yet";
            if (Result == "") return "fail: nothing was run (later <s> <action> first)";
            if (Result.StartsWith("ok", StringComparison.Ordinal)) return "ok: the later action answered: " + Result;
            if (Result.StartsWith("skip", StringComparison.Ordinal)) return Result;
            return "fail: the later action answered: " + Result;
        }
    }

    /// <summary>#24: the client's rescue save after losing the host, as the test bot checks it.</summary>
    public static class RescueCheck
    {
        /// <summary>The answer to "rescue-report": a new rescue save since the mark, written to a file this copy has.</summary>
        public static string Verdict(int madeAtMark, int madeNow, bool busy, string file, bool fileThere, bool lostInStep, double lostAt)
        {
            if (busy) return "fail: the rescue save is still waiting for a quiet moment or being written";
            if (madeNow > madeAtMark)
                return fileThere ? "ok: rescue save made (" + (madeNow - madeAtMark) + " since the mark), " + (string.IsNullOrEmpty(file) ? "file name not known" : "file present in this copy's save folder")
                                 : "fail: a rescue save was counted but its file is not in this copy's save folder (" + (string.IsNullOrEmpty(file) ? "no name" : "name known") + ")";
            if (lostAt < 0) return "fail: this copy never lost the host without a goodbye";
            return lostInStep ? "fail: the host was lost while in step, but no rescue save was made (switch 'rescue' off, no quiet moment within the time, or back with the host first: see the log)"
                              : "fail: the host was lost while this copy was not known to be in step (no state check in the last minute), so no rescue save is made by design";
        }
    }
}
