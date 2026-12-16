using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Plays a scripted test through two running copies of the game, so nobody has to click through it.
    /// It does nothing unless the folder Mods/KingmakerCoop/autotest contains a file named enable.txt.
    ///
    /// With it enabled, every running copy:
    ///  - reloads the mod by itself when KingmakerCoop.dll changes on disk;
    ///  - starts a test run when autotest/run.txt appears with a new id on its first line (the remaining
    ///    lines are the script; without any, a built-in script is used).
    /// The first copy to claim the run hosts (loading the most recent co-op save if it is at the main menu);
    /// the other joins 127.0.0.1. The host then walks through the script, asking the client's bot to act where
    /// a step starts with C, and after each "expect-instep" asks the client whether its state matches.
    /// Everything is written to each copy's log with the prefix BOT, and a summary to autotest/result-<id>.txt.
    ///
    /// Script lines:  H|C <action> [args]   |   wait <seconds>   |   expect-instep <seconds>   |   retry <seconds> H|C <action> [args]
    ///                ({host} and {client} in a line become the two players' names as the session knows them)
    ///                A "wait" right after an H step that loads a save (fixture-load, backup-load, load-save, handoff) ends as
    ///                soon as every copy is back in step (QuickSettle; autotest/fullwaits.txt turns that off).
    /// An action that answers "skip: <reason>" (the save has nothing for it to act on) is listed as SKIP, counted
    /// apart from passed and failed, and the rest of its scenario is skipped with that reason.
    /// A scenario file may say what it needs from the save in a comment line "# needs: vendor 300; trap 40" (kinds:
    /// NeedKinds). Before the scenario's first step the host's game is asked "needs <kind> <radius>"; an answer of
    /// "fail: ..." skips the whole scenario with that reason (one SKIP line, its steps counted as skipped), "ok" or
    /// "unknown action" (an older build) lets it run, and nothing is counted. "# features: a, b" names the feature
    /// switches a scenario exercises (the test suite checks that every switch is named somewhere or listed as a gap).
    /// #279: before each scenario named in run.txt both copies are asked "mode-check <modes>": the game modes it may
    /// start in, "Default" unless the file says "# mode: GlobalMap, Default" (a pause is always fine). A copy in another
    /// mode, or with a window, menu or conversation open underneath, gives one FAIL naming it and the rest is skipped.
    ///                include <scenario>   |   scenarios: a,b,c   |   expect-same <word> [tokens]
    /// A run.txt may be just "scenarios: a,b,c" (the run id is then made from the file's time). Each scenario is
    /// a file <name>.txt in autotest/scenarios (or the mod's scenarios folder; the repository keeps them in
    /// tests/scenarios); they run one after another with ScenarioSettleSeconds between. expect-same compares the
    /// <tokens> words (default 1) after <word> in the newest H result and the newest C result (for fingerprints).
    /// Every run ends with METRICS lines (per minute of run time, host and client, whole run and per scenario).
    /// Actions: move <unit> <dx> <dz>, attack <unit>, loot-body <unit>, loot-chest <unit>, take-all,
    ///          unequip <unit>, reequip, pause, unpause, and for the host only: assign <unit> C|H, handoff.
    ///          phase [expected]: the session's phases (thread "phases"); with a phase name it fails unless this copy
    ///          (a client) or every player as the host sees them (the host; Hosting/HostLoading: the host itself) is in it.
    ///          save-parts: the last save handoff's breakdown by zip entry (#25; the host; always "ok:").
    ///          save-delta [parts|whole|packed]: #25 step 2's counters (switch "savedelta"); "packed" fails unless the last
    ///          save went or came packed (switch "savepack"); "parts" fails unless the last save
    ///          went (host) or came (joined copy) as changed parts, "whole" unless it went or came whole; "skip:" while
    ///          the switch is off on this copy.
    ///          cleanup [fight] (#427, host): kills what the bot spawned and enemies still fighting, ends the fight, clears
    ///          the death's door marks the bot made and gives every party member back to its owner at the steps' start
    ///          ("fight": only the kills and the end of the fight). Every scenario that spawns, downs or assigns ends
    ///          with "always H cleanup". pick ... not-main passes over the main character while another member fits.
    ///          #450: a cleanup that killed something answers only after the deaths are applied and sent (at least 2 s,
    ///          at most 15 s); a paused game is unpaused for that time and paused again.
    /// #427: the result file's first line names both copies' mod version and protocol. The client's "ready" carries its
    /// build; the host refuses the run (one FAIL line "run refused: ...") when a copy runs an older DLL than the one on
    /// disk (the mod was not reloaded) or the two copies run different builds.
    /// <unit> is a party member's name or its number in the party list (0 = first).
    /// Steam mode: with autotest/steam.txt ("friends" or "public") the copies meet in a Steam lobby instead of on
    /// 127.0.0.1 (src/Botsteam.cs: the files, the shared folder for two macOS users, and the Steam actions).
    /// Tables (docs/test-tables.md): with autotest/table.txt "size 3" or "size 4" the host waits for that many copies in
    /// all and names the joined ones C1, C2, C3; "C" is C1, "C2 <action>" one copy, "C* <action>" every joined copy, and
    /// expect-instep asks every joined copy. "# players: 3" in a scenario skips it on a smaller table.
    /// </summary>
    /// <summary>What the bot needs from the running game. Implemented by GameBridge; faked in the tests.</summary>
    public interface IBotGame
    {
        bool InGame { get; }
        bool AtMainMenu { get; }
        /// <summary>Run 906b q906b019: out of a game at the main menu because the story ended here (GameOver Won goes to the
        /// main menu, src/Showgameover.cs StoryEnd); the bot does not hold its steps for it.</summary>
        bool StoryEndedAtMenu { get; }
        /// <summary>In a game that cannot be played on (for example the game-over screen).</summary>
        bool Stuck { get; }
        string LoadLatestCoopSave();
        string BotAction(string[] words, Session session);
        void Log(string text);
        /// <summary>
        /// Counters since the mod was loaded, never reset (corrections by kind, conversations out of step, ...).
        /// The bot takes differences between two calls; the session's own counters it reads from Session.
        /// </summary>
        Dictionary<string, double> Metrics();
    }

    public partial class TestBot
    {
        const string DefaultScript =
            "H assign 0 C\nwait 3\nexpect-instep 30\n" +
            "C move 0 3 0\nwait 5\nexpect-instep 20\n" +
            "C pause\nwait 2\nexpect-instep 15\nC unpause\nwait 2\nexpect-instep 15\n" +
            "C unequip 0\nwait 4\nexpect-instep 20\nC reequip\nwait 4\nexpect-instep 20\n" +
            "C loot-body 0\nwait 6\nC take-all\nwait 6\nexpect-instep 20\n" +
            "C loot-chest 0\nwait 6\nC take-all\nwait 6\nexpect-instep 20\n" +
            "H move 1 2 2\nwait 5\nexpect-instep 20\n" +
            "C attack 0\nwait 12\nexpect-instep 30\n" +
            "H handoff\nwait 45\nexpect-instep 45";

        enum Role { None, Host, Client }

        readonly Action _reload;
        readonly Session _session;
        readonly IBotGame _game;
        readonly string _folder, _dll, _modFolder;
        readonly int _pid;   // which copy of the game this is: the process id, or a stand-in given by a test
        readonly DateTime _dllStamp;
        readonly Queue<KeyValuePair<int, string>> _inbox = new Queue<KeyValuePair<int, string>>();

        float _poll, _clock;
        string _runId;
        Role _role = Role.None;
        List<string> _script;
        string _phase = "";
        int _step, _passed, _failed, _skipped;
        readonly Dictionary<string, string> _skipScenarios = new Dictionary<string, string>();   // scenario -> why the rest of it is skipped
        float _phaseSince, _nextAt, _replyDeadline, _lastNudge, _lastInGame, _busySince, _quietSince, _rejoinAt;
        float _lostSince = -1;   // client: when the session dropped and began reconnecting by itself (-1: not now)
        bool _busyHeld;          // host: a busy hold (a player loading, a save on its way) is under way for this step (thread "hostfreeze")
        string _frozenWritten;   // host: the run whose result the stall watch wrote (thread "hostfreeze")
        string _rejoinStep, _seenRun;
        // #396 "H turn-end": the host ends the session with a hand-over, then hosts again; the client waits for the end,
        // notes what it kept, and rejoins (its answer comes once it is back).
        int _turnEndStep = -1; bool _turnRehosted, _turnAwait; float _turnSince; string _turnSeen, _turnKept;
        float _seenRunAt;
        bool _waitingReply, _loadAsked, _clientAnnounced;
        int _readyWelcome;   // joined copy: the session's WelcomeCount when it last said "ready" (sweep B10)
        int _checkStep = -1;
        float _checkDeadline;
        string _lastReport = "";
        readonly List<string> _results = new List<string>();

        // scenarios and metrics
        /// <summary>Seconds of quiet between two scenarios of one run.</summary>
        public static float ScenarioSettleSeconds = 5f;
        /// <summary>Audit 2026-12-08 T8: autotest/slow.txt holds one number (1 to 5) that stretches every fixed wait, retry window
        /// and expect-instep limit of a run, for a slow table (three or four copies on one machine). Read at each run's start.</summary>
        public const string SlowFile = "slow.txt";
        public const float SlowMax = 5f;
        float _slow = 1f;
        /// <summary>T8: the time factor in slow.txt's text: its first number, kept between 1 and SlowMax; 1 when none.</summary>
        public static float ParseSlow(string text)
        {
            foreach (string w in (text ?? "").Split(new[] { ' ', '\t', '\r', '\n', ':', '=' }, StringSplitOptions.RemoveEmptyEntries))
            {
                float f;
                if (float.TryParse(w, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f) && !float.IsNaN(f) && !float.IsInfinity(f))
                    return Math.Max(1f, Math.Min(SlowMax, f));
            }
            return 1f;
        }
        float ReadSlow() { try { string f = Path.Combine(_folder, SlowFile); return File.Exists(f) ? ParseSlow(File.ReadAllText(f)) : 1f; } catch (Exception) { return 1f; } }
        /// <summary>Seconds the host waits for the client's counters at a scenario boundary or the end.</summary>
        public static float MetricsAnswerSeconds = 10f;
        /// <summary>The port the bots host on and join (tests use their own).</summary>
        public static int Port = Net.Protocol.DefaultPort;
        List<string> _lineScenario = new List<string>();   // which scenario each script line came from
        List<int> _lineIndex = new List<int>();            // its line number within that scenario
        readonly List<string> _scenarioOrder = new List<string>();
        readonly Dictionary<string, int[]> _scenarioCounts = new Dictionary<string, int[]>();
        readonly HashSet<string> _wrappers = new HashSet<string>();   // scenarios that include others: their steps count under those
        readonly Dictionary<string, float[]> _scenarioClock = new Dictionary<string, float[]>();   // first and last answer of each scenario, in bot seconds (SCENARIOTIME lines)
        class Mark { public string Scenario; public float Clock; public Dictionary<string, double> Host, Client; }
        readonly List<Mark> _marks = new List<Mark>();
        string _markScenario;          // non-null while the host waits for the client's counters
        int _markId;
        float _markDeadline;
        int _resultsAtMark;
        bool _finishing;
        readonly Dictionary<string, string> _vars = new Dictionary<string, string>();   // #253: what "pick" chose
        readonly HashSet<string> _filledOutOfParty = new HashSet<string>();   // picked members this line named while out of the party (Pickfollow.GiveBackGone)
        readonly Dictionary<string, string> _pickUnit = new Dictionary<string, string>();   // the unit id behind each picked "{name}" (src/Pickfollow.cs)
        readonly SwitchMemory _switchesBefore = new SwitchMemory();   // 2026-12-08 review: switches a scenario changed, as they were before (src/Switchmemory.cs)
        string _lastH, _lastC;         // newest result of a host step and of a client step (for expect-same)
        string _fixtureCheckFailedIn, _fixtureCheckFailedWhy;   // the scenario whose newest "H fixture-check" failed, and its answer
        readonly Dictionary<string, string> _badFixtures = new Dictionary<string, string>(StringComparer.Ordinal);   // q886: fixture tag -> why fixture-verify found it wrong in this run
        string _runFixture;   // q886: the fixture the run's own lines (a full-suite chunk: "H fixture-load T", "include x") loaded last

        /// <summary>
        /// q886 (2026-12-10): every load of "ch1-olegs" landed in the prologue throne room and each of its scenarios then failed
        /// in its own confusing way (tutorials, party wipes, chapter checks). After a "# fixture:" header's load the bot checks
        /// the fixture against src/FixtureManifest.cs ("fixture-verify"); when it is wrong that step fails with a message that
        /// names the fixture, the rest of the scenario is not run, and a later scenario's header load of the same fixture in
        /// this run fails at once without loading it. Null when the load may run; otherwise the failure text.
        /// </summary>
        public static string FixtureLoadBlocked(IDictionary<string, string> bad, string tag)
        {
            string why;
            if (tag == null || bad == null || !bad.TryGetValue(tag, out why)) return null;
            return "fail: not loaded: fixture " + tag + " was found wrong earlier in this run (" + (why ?? "no answer") + ")";
        }

        /// <summary>The reason the rest of a scenario is skipped after its fixture was found wrong.</summary>
        public static string BadFixtureSkip(string tag) { return "fixture " + tag + " is not the save it should be (see the failed fixture-verify)"; }

        /// <summary>
        /// rerun q886x005 (2026-12-09): the PC's "Coop fixture varnhold-lot" held the main campaign (JamandisMansionThroneroom,
        /// dlc None), so dlc2-hire-4 failed on it. A build scenario's fixture-save ran even when its own fixture-check had
        /// just failed. Now "H fixture-save" fails without writing when the newest fixture-check of the same scenario failed;
        /// null when it may run.
        /// </summary>
        public static string FixtureSaveBlocked(string failedIn, string scenario, string why)
        {
            if (failedIn == null || failedIn != scenario) return null;
            return "fail: not written: this scenario's last fixture-check failed, so the save would not be the point the fixture names (" + (why ?? "no answer") + ")";
        }
        Botcleanup.Copy _hostCopy, _clientCopy;          // #427: both copies' builds (the result file's first line); _clientCopy is C1's

        // ---- tables of 2-4 copies (docs/design/N-PLAYER.md section 9): one host and joined copies called C1, C2, C3.
        // "C" in a script is C1, so every two-copy scenario keeps its meaning; "C*" is every joined copy of the table.
        /// <summary>The file in the shared autotest folder that says how many copies play a run ("size 3"); none: 2.</summary>
        public const string TableFile = "table.txt";
        /// <summary>The most copies a table may have (the host included).</summary>
        public const int MaxTable = 4;
        int _tableSize = 2;                                                       // host: copies in this run's table, host included
        readonly Dictionary<int, int> _letterOfCopy = new Dictionary<int, int>();  // host: a joined copy's copy id -> its letter (1 = C1)
        readonly Dictionary<int, int> _playerOfLetter = new Dictionary<int, int>(); // host: letter -> session player id (the newest message from it)
        readonly Dictionary<int, Botcleanup.Copy> _clientCopies = new Dictionary<int, Botcleanup.Copy>();   // host: letter -> its build
        int _letter;                                                              // joined copy: its letter, 0 until the host said
        /// <summary>Joined copy: its letter in this run (1 = C1), 0 until the host said (for tests).</summary>
        internal int Letter { get { return _letter; } }
        readonly HashSet<int> _awaitLetters = new HashSet<int>();                 // host: letters the current step waits for
        readonly SortedDictionary<int, string[]> _stepReplies = new SortedDictionary<int, string[]>();   // host: letter -> its reply's parts
        Dictionary<int, string> _lastCs = new Dictionary<int, string>();          // host: letter -> its answer to the newest client step (expect-same)
        Dictionary<string, int> _ownersAtStart;          // #427: party owners when the steps began ("cleanup" gives back)

        public string Status { get; private set; }
        public bool Enabled { get; private set; }
        /// <summary>True while this bot is in a run (as the host or as a client).</summary>
        public bool Running { get { return Enabled && _runId != null; } }

        /// <param name="modFolder">The mod's own folder (holds the DLL and the autotest folder).</param>
        /// <param name="reload">Asks the mod manager to reload this mod; null if that is not possible.</param>
        /// <param name="copyId">For tests that run two bots in one process: tells them apart. 0 = the process id.</param>
        public TestBot(string modFolder, Action reload, Session session, IBotGame game, int copyId = 0)
        {
            _reload = reload; _session = session; _game = game;
            _pid = copyId != 0 ? copyId : System.Diagnostics.Process.GetCurrentProcess().Id;
            _folder = Path.Combine(modFolder, "autotest"); _modFolder = modFolder;
            _dll = Path.Combine(modFolder, "KingmakerCoop.dll");
            try { _dllStamp = File.GetLastWriteTimeUtc(_dll); } catch (Exception) { }
            Status = "";
            session.BotMessage = (from, text) => { if (!SoakInbox(from, text)) _inbox.Enqueue(new KeyValuePair<int, string>(from, text)); };   // thread "soak"
            session.StateChecked = report =>
            {
                _lastReport = report;
                if (_checkStep >= 0 && report.StartsWith("State check: in step")) { session.SendBot("state|" + Mine(_checkStep.ToString()) + "|ok|" + report + ResyncNote()); _checkStep = -1; }
            };
        }

        void Say(string text) { _game.Log("BOT " + text); Status = text; }

        int _resyncsSeen;   // thread "resyncparts": the session's AutoResyncs at this copy's last state-check answer

        /// <summary>Joined copy, thread "resyncparts": " RESYNCED: ..." when an automatic resend was applied since the last
        /// state-check answer (the host's bot fails the check unless the scenario drifts on purpose), else "".</summary>
        string ResyncNote()
        {
            int now = _session.AutoResyncs, before = _resyncsSeen;
            _resyncsSeen = now;
            return now > before ? " " + Resyncparts.Marker + " " + (now - before) + " automatic resend(s) from the host since the last check (last: " + _session.LastAutoResync + ")" : "";
        }

        public void Tick(float dt)
        {
            _clock += dt;
            SoakFrame(dt);   // thread "soak"
            _poll += dt;
            if (_poll >= 2f)
            {
                _poll = 0;
                try
                {
                    Enabled = File.Exists(Path.Combine(_folder, "enable.txt"));
                    if (!Enabled) return;
                    if (ReloadIfDllChanged()) return;
                    SoakRecoverOnce();   // thread "soak": results of soaks that never ended
                    if (_runId != null && NewRunWaiting())
                    {
                        // A newer run was asked for: drop this one, leave the session, and start afresh.
                        Say("run " + _runId + " abandoned: a newer run is waiting");
                        Finish(false);
                        _session.Stop();
                    }
                    if (_runId == null) LookForRun();
                }
                catch (Exception ex) { Say("poll failed: " + ex.Message); }
            }
            if (_runId == null) return;
            try { Run(); }
            catch (Exception ex) { Say("run failed: " + ex); Finish(false); }
        }

        DateTime _reloadAskedFor;
        float _reloadAskedAt = -1000;
        /// <summary>#427: how long after asking the mod manager for a reload the bot waits before it goes on with the old DLL.</summary>
        public const float ReloadWaitSeconds = 30f;

        bool ReloadIfDllChanged()
        {
            if (_reload == null || !File.Exists(_dll)) return false;
            DateTime now = File.GetLastWriteTimeUtc(_dll);
            if (now == _dllStamp || (DateTime.UtcNow - now).TotalSeconds < 3) return false;
            // #427: asked once per new DLL. A reload that did not take (seen in a game run: a copy kept the old build for
            // hours) no longer holds the bot forever: after ReloadWaitSeconds it goes on, and a run is then refused with
            // a line that says so (DllChanged in the "ready" exchange) instead of running on the old build unnoticed.
            if (_reloadAskedFor != now)
            {
                _reloadAskedFor = now; _reloadAskedAt = _clock;
                Say("the mod's DLL changed on disk; reloading it");
                _reload();
                return true;
            }
            return _clock - _reloadAskedAt < ReloadWaitSeconds;
        }

        /// <summary>
        /// #427: true when this copy runs another build than the one on disk: KingmakerCoop.dll was written after this bot
        /// was made (the mod was not reloaded), or Info.json on disk names another version than the one this copy loaded.
        /// </summary>
        public bool DllChanged
        {
            get
            {
                try
                {
                    if (File.Exists(_dll) && File.GetLastWriteTimeUtc(_dll) != _dllStamp) return true;
                    string info = Path.Combine(_modFolder, "Info.json");
                    if (!File.Exists(info)) return false;
                    var m = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(info), "\"Version\"\\s*:\\s*\"([^\"]*)\"");
                    string running = _session.LocalModVersion;
                    return m.Success && running != "" && m.Groups[1].Value.Trim() != running;
                }
                catch (Exception) { return false; }
            }
        }

        /// <summary>#427: what this copy says about itself in its "ready" message and in the result file's first line.</summary>
        string DescribeSelf() { return Botcleanup.Describe(_session.LocalModVersion, Net.Protocol.Version, DllChanged); }

        /// <summary>A run.txt older than this when a copy first sees it is left alone.</summary>
        public static int StaleRunMinutes = 30;

        bool NewRunWaiting()
        {
            string file = Path.Combine(_folder, "run.txt");
            if (!File.Exists(file)) return false;
            string first = RunIdOf(File.ReadAllLines(file).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("#")).ToArray(), File.GetLastWriteTimeUtc(file));
            return first != null && first != _runId && !File.Exists(Path.Combine(_folder, "done-" + first + "-" + _pid + ".txt"));
        }

        void LookForRun()
        {
            string file = Path.Combine(_folder, "run.txt");
            if (!File.Exists(file)) return;
            string[] lines = File.ReadAllLines(file).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("#")).ToArray();
            if (lines.Length == 0) return;
            string id = RunIdOf(lines, File.GetLastWriteTimeUtc(file));
            lines = SoakIdLines(lines);   // 2026-12-14: "soak-<id>" then the soak line (the PC queue's soak job) keeps that id
            if (File.Exists(Path.Combine(_folder, "done-" + id + "-" + _pid + ".txt"))) return;
            // A run file left over from an earlier session is not started again when the game is restarted: seen,
            // a restarted copy kept trying to join for fifteen minutes while its owner was hosting a real session.
            if (DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > TimeSpan.FromMinutes(StaleRunMinutes))
            {
                try { File.WriteAllText(Path.Combine(_folder, "done-" + id + "-" + _pid + ".txt"), "skipped: run.txt older than " + StaleRunMinutes + " minutes"); } catch (Exception) { }
                Say("run " + id + " skipped: run.txt is older than " + StaleRunMinutes + " minutes (write it again to run it)");
                return;
            }

            _runId = id;
            _slow = ReadSlow();   // audit T8
            bool soak = SoakPlan.IsSoakLine(lines[0]);   // thread "soak"
            if (soak && !SoakSetup(id, lines)) { _runId = null; return; }
            if (!soak) SoakClear();
            string[] body = IsScenarioList(lines[0]) || soak ? lines.Skip(soak ? 1 : 0).ToArray() : lines.Skip(1).ToArray();
            _wrappers.Clear();
            ExpandScript(body.Length > 0 || soak ? body : DefaultScript.Split('\n'));
            if (soak) SoakAppend(SoakGenerator.Preamble(ReadTableSize(), _soakPlan != null && _soakPlan.LoadProbe));   // tables: a character for each joined copy
            _scenarioOrder.Clear(); _scenarioCounts.Clear(); _scenarioClock.Clear(); _marks.Clear(); _markScenario = null; _finishing = false; _lastH = null; _lastC = null; _vars.Clear(); _pickUnit.Clear();
            _hostCopy = null; _clientCopy = null; _letterOfCopy.Clear(); _playerOfLetter.Clear(); _clientCopies.Clear(); _awaitLetters.Clear(); _stepReplies.Clear(); _lastCs.Clear(); _tableSize = ReadTableSize(); _ownersAtStart = null; _turnEndStep = -1; _turnAwait = false; _turnSeen = null;   // #396
            _step = 0; _passed = 0; _failed = 0; _skipped = 0; _skipScenarios.Clear(); _badFixtures.Clear(); _runFixture = null; _results.Clear(); _waitingReply = false; _loadAsked = false; _clientAnnounced = false; _checkStep = -1;
            SteamModeForRun();   // Steam or TCP (autotest/steam.txt); a session of the other kind is left first

            if (_session.Mode == SessionMode.Host)
            {
                _role = Role.Host;
                // Take the lock too, so a copy that has just left a session cannot claim this run as a second host.
                try { using (new FileStream(Path.Combine(_folder, id + ".hostlock"), FileMode.CreateNew)) { } } catch (IOException) { }
            }
            else if (_session.Mode == SessionMode.Client && _session.Welcomed)
            {
                _role = Role.Client;
                // Tables: a copy still joined under a name it shares with the others (an earlier run) joins again under its
                // own, or the host would count those copies as one person (TableJoinName).
                string mine = _session.PlayerName(_session.LocalId) ?? "";
                if (_tableSize > 2 && _steamKind == null && !mine.StartsWith(TableJoinName(), StringComparison.Ordinal)) { Say("joined as '" + mine + "'; joining again as '" + TableJoinName() + "' for a table of " + _tableSize); _session.Stop(); }
            }
            else
            {
                // Both copies see the same folder; whoever creates the lock file first hosts. The copy that hosted
                // last time gets a head start, so roles stay put from run to run (a swap would undo the host's travel).
                string lastHost = null;
                try { string f = Path.Combine(_folder, "host.txt"); if (File.Exists(f)) lastHost = File.ReadAllText(f).Trim(); } catch (Exception) { }
                if (lastHost != null && lastHost != _pid.ToString() && !File.Exists(Path.Combine(_folder, id + ".hostlock")))
                {
                    if (_seenRun != id) { _seenRun = id; _seenRunAt = _clock; }
                    if (_clock - _seenRunAt < 8) { _runId = null; return; }   // wait for the usual host to claim it
                }
                try { using (new FileStream(Path.Combine(_folder, id + ".hostlock"), FileMode.CreateNew)) { } _role = Role.Host; }
                catch (IOException) { _role = Role.Client; }
                if (_role == Role.Host) { try { SharedWrite(Path.Combine(_folder, "host.txt"), _pid.ToString()); } catch (Exception) { } }   // (replaced, not written over: two macOS users may share the folder)
            }
            if (_soakPlan != null && _role == Role.Host && !SoakClaim()) { _runId = null; _role = Role.None; SoakClear(); return; }   // thread "soak"
            bool again = SoakRestartSession();   // thread "soak": a session started before the soak has no simulated network under it
            Enter("boot");
            if (again && _role == Role.Client) _nextAt = _clock + 6;   // give the host's copy time to see the run and leave too
            Say("run " + id + " started as " + _role + " (" + _script.Count + " script lines" + (_slow > 1f ? "; waits and limits x" + _slow.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " from " + SlowFile : "") + ")");
        }

        void Enter(string phase) { _phase = phase; _phaseSince = _clock; _nextAt = _clock; }

        void Run()
        {
            if (_role == Role.Host) { SteamLobbyKeep(); RunHost(); } else RunClient();
        }

        // ---------------------------------------------------------------- host

        void RunHost()
        {
            float inPhase = _clock - _phaseSince;
            switch (_phase)
            {
                case "boot":
                    if (_soakPlan != null && !SoakBootReady(inPhase)) break;   // thread "soak": a safe save first
                    if (_game.InGame && !_game.Stuck) { Enter("host"); break; }
                    if (!_loadAsked && inPhase > 5 && (_game.AtMainMenu || _game.Stuck))
                    {
                        _loadAsked = true;
                        Say("at the main menu: " + _game.LoadLatestCoopSave());
                    }
                    if (inPhase > HoldLimit(300)) { Say("gave up waiting to be in a game after " + HoldLimit(300).ToString("0") + " s"); Finish(false); }   // #397
                    break;

                case "host":
                    if (SteamHostPhase(inPhase)) break;   // Steam mode: a lobby instead of a port
                    if (_session.Mode == SessionMode.Offline) _session.StartHost(Port, HostBotName);
                    if (_session.Mode == SessionMode.Host) { Say("hosting; waiting for the other copy"); Enter("await-client"); }
                    else if (inPhase > 20) { Say("could not host: " + _session.Status); Finish(false); }
                    break;

                case "await-client":
                    SteamLetInOwnClient();   // a public Steam lobby asks the host first (#278)
                    while (_inbox.Count > 0)
                    {
                        KeyValuePair<int, string> item = _inbox.Dequeue();
                        string msg = item.Value;
                        if (msg != "ready" && !msg.StartsWith("ready|", StringComparison.Ordinal)) continue;
                        // #427: every copy's build goes on the result file's first lines; a copy on an old DLL or two
                        // different builds refuse the run with one line that says why, instead of a run on the wrong build.
                        string[] rp = msg.Split(new[] { '|' }, 3);
                        int letter = NoteReady(rp.Length >= 2 ? rp[1] : "", item.Key, Botcleanup.Parse(rp.Length == 3 ? rp[2] : ""));
                        if (letter <= 0) continue;
                        if (_letterOfCopy.Count < _tableSize - 1) { Say("C" + letter + " is in the game; waiting for " + (_tableSize - 1 - _letterOfCopy.Count) + " more of a table of " + _tableSize); continue; }
                        _hostCopy = Botcleanup.Parse(DescribeSelf());
                        _clientCopy = _clientCopies.ContainsKey(1) ? _clientCopies[1] : null;
                        foreach (KeyValuePair<int, Botcleanup.Copy> kv in _clientCopies)
                        {
                            string refused = Botcleanup.VersionRefusal(_hostCopy, kv.Value);
                            if (refused != null) { Record(false, "run refused: " + (_clientCopies.Count > 1 ? "C" + kv.Key + ": " : "") + refused); Finish(false); return; }
                        }
                        Say((_tableSize > 2 ? "every joined copy is in the game (" + _tableSize + " copies)" : "the client is in the game") + "; starting the script (" + Botcleanup.VersionLine(_hostCopy, _clientCopy).Substring(3) + ")");
                        _ownersAtStart = _session.Party.Where(p => !string.IsNullOrEmpty(p.UnitId)).GroupBy(p => p.UnitId).ToDictionary(g => g.Key, g => _session.OwnerOf(g.Key));   // #427: what "cleanup" gives back
                        _lastInGame = _clock; _busySince = _clock; _quietSince = _clock; Enter("steps"); BeginMark(ScenarioOf(0)); return;
                    }
                    if (inPhase > 600) { Say(_tableSize > 2 ? "only " + _letterOfCopy.Count + " of " + (_tableSize - 1) + " joined copies became ready in ten minutes" : "no client became ready in ten minutes"); Finish(false); }
                    break;

                case "steps":
                    HostSteps();
                    break;
            }
        }

        // #235: "retry <seconds> H|C <action>": the action is repeated every RetryEverySeconds until it answers "ok" or
        // the seconds are over; only the last answer is recorded (and kept for expect-same). For a state that needs a
        // moment to agree on both copies (spawn-check after a spawn) instead of a fixed wait that is sometimes too short.
        public const float RetryEverySeconds = 2f;
        int _retryStep = -1, _retryTries;
        float _retryUntil, _retryFor;

        /// <summary>True: this answer of a "retry" step is not the last word; the step runs again shortly.</summary>
        bool RetryAgain(bool retry, string result)
        {
            if (!retry) return false;
            if (_retryStep != _step) { _retryStep = _step; _retryTries = 0; _retryLast = null; _retryRepeats = 0; _retryUntil = _clock + _retryFor; }
            _retryTries++;
            if ((result != null && result.StartsWith("ok")) || _clock + RetryEverySeconds > _retryUntil) { _retryStep = -1; return false; }
            // Fail fast (thread "triage", 2026-12-10): an answer that can never turn "ok" ends the retry now, with the reason in
            // the FAIL line, instead of waiting the window out (q886: camp-watch, rest-encounter, rng-gens waited 300 s each
            // for an attack on a camp that was already over).
            string never = RetryNever(_script[_step], result, _retryTries, ref _retryLast, ref _retryRepeats);
            if (never != null) { _retryGaveUp = never; _retryStep = -1; return false; }
            _nextAt = _clock + RetryEverySeconds;
            return true;
        }

        string _retryLast, _retryGaveUp; int _retryRepeats;

        /// <summary>How many tries in a row may give the same answer with the game stuck in a mode no step of a scenario leaves.</summary>
        public const int StuckTries = 6;

        /// <summary>Game modes in which a copy does not leave by itself: a retry that keeps being told so is not going to be answered.</summary>
        public static readonly string[] StuckModes = { "GameOver", "EscMode", "BugReport" };

        /// <summary>
        /// Null while a retry may still succeed; else why it cannot (it is given up at once, and the FAIL line says why).
        /// <paramref name="lastAnswer"/> and <paramref name="repeats"/> are the caller's memory of the previous try.
        /// Rules, each from a q886 failure: the answer says the game is over; a camp-note wait for an attack
        /// after the camp has ended; the same answer on <see cref="StuckTries"/> tries in a row while the answer names a
        /// stuck mode (the tutorial's Esc menu, the bug report window).
        /// </summary>
        public static string RetryNever(string step, string result, int tries, ref string lastAnswer, ref int repeats)
        {
            string r = result ?? "";
            string norm = System.Text.RegularExpressions.Regex.Replace(r, @"[0-9]+(\.[0-9]+)?", "#");
            repeats = norm == lastAnswer ? repeats + 1 : 1;
            lastAnswer = norm;
            if (r.IndexOf("mode GameOver", StringComparison.Ordinal) >= 0) return "the game is over (mode GameOver); nothing a step does can change that";
            if (step.IndexOf("camp-note", StringComparison.Ordinal) >= 0 && step.IndexOf(" expect ", StringComparison.Ordinal) >= 0 && r.IndexOf("Camp is over", StringComparison.Ordinal) >= 0)
                return "the camp is over (the host's camp ended before the wanted line came); no later try can see it";
            // rerun 2026-12-14 (ch7-prize-choice and others): the host's answer is only a suggestion while another player picks
            // the answers (switch dlgspeaker); the speaker does not change by itself, so no later try can run it.
            if (r.IndexOf(Answerpick.SuggestionWords, StringComparison.Ordinal) >= 0 && r.StartsWith("fail", StringComparison.Ordinal))
                return "another player picks the answers in this conversation (switch dlgspeaker); this copy's answer only suggests";
            if (repeats >= StuckTries)
                foreach (string m in StuckModes)
                    if (r.IndexOf("mode " + m, StringComparison.Ordinal) >= 0) return "the game stayed in mode " + m + " for " + repeats + " tries in a row with the same answer";
            return null;
        }

        /// <summary>
        /// Null when a failed step leaves the rest of its scenario able to run; else why it cannot: the save is not the one
        /// the scenario needs, a named party member is not in it, or the game is over. The caller skips the scenario's other
        /// steps (the "always" ones still run), so one set-up fault is one FAIL and not a cascade of them (q886: dlc2-hire-4
        /// 11 FAILs after a Varnhold fixture that was not one, tb-scripted, party-wipe).
        /// </summary>
        public static string DeadEnd(string failText)
        {
            string t = failText ?? "";
            if (t.IndexOf("fixture does not hold:", StringComparison.Ordinal) >= 0) return "the save is not the fixture this scenario needs";
            if (t.IndexOf(Memberwhy.OutOfPlay, StringComparison.Ordinal) >= 0) return "a party member this scenario needs is in the party but out of play on this copy";   // PC rerun 2026-12-15 ch5-dream-party
            if (t.IndexOf("no party member '", StringComparison.Ordinal) >= 0) return "a party member this scenario needs is not in the save";
            if (t.IndexOf("mode GameOver", StringComparison.Ordinal) >= 0) return "the game is over";
            return null;
        }

        string RetryNote(bool retry)
        {
            string gave = _retryGaveUp; _retryGaveUp = null;
            if (!retry || (_retryTries <= 1 && gave == null)) return "";
            return " (try " + _retryTries + (gave != null ? "; gave up early: " + gave : "") + ")";
        }
        /// <summary>#233: how long a refused save for the others holds the steps before they go on (real seconds).</summary>
        public const float SaveRefusedGraceSeconds = 15f;
        bool _saidRefused; float _saidHeldAt = -1000;
        string _spentBusyKey;    // host: the busy state whose hold ran out (Hostfreeze.HoldSpent); null when none
        /// <summary>#252: how long the steps wait for the host's own loading screen before the run fails (bot seconds).</summary>
        public static float HostLoadingHoldSeconds = 300f;
        /// <summary>Speed (2026-12-09): a "wait N" right after a step that loads a save (SettleAfter) ends early once every
        /// copy has settled: the host in the game, no save being made, sent or loaded, every joined player InStep, for
        /// SettleQuietSeconds without a break and at least SettleMinSeconds after the wait began. N stays the ceiling. The
        /// full-suite run of 2026-12-09 spent about 40 s of each "fixture-load + wait 60" and 25 s of each "backup-load +
        /// wait 45" with every copy already back in step. A file autotest/fullwaits.txt (or QuickSettle = false) turns it off.</summary>
        public static bool QuickSettle = true;
        public const string FullWaitsFile = "fullwaits.txt";
        public const float SettleMinSeconds = 8f, SettleQuietSeconds = 5f;
        public static readonly string[] SettleAfter = { "fixture-load", "backup-load", "load-save", "handoff" };
        float _settleCap, _settleFrom, _settleQuiet = -1; string _settleAfter;
        /// <summary>How long the steps wait for a save handoff or a loading player before going on (bot seconds), before scaling.</summary>
        public const float BusyHoldSeconds = 240f;
        /// <summary>#397: a hold limit scaled like the session's loading limits (twice the longest recent load on either
        /// copy, never below the fixed value, at most Loadlimit.Ceiling).</summary>
        float HoldLimit(float floor) { try { return (float)_session.Loads.Scale(floor); } catch (Exception) { return floor; } }
        float _hostOutSince = -1, _lastStepsTick;

        void HostSteps()
        {
            float sinceLastSteps = _clock - _lastStepsTick; _lastStepsTick = _clock;   // #252
            if (_markScenario != null) { PollMark(); return; }
            if (_soakPlan != null && !SoakHostTick()) return;   // thread "soak": samples, stop checks
            if (_waitingReply)
            {
                if (_turnEndStep == _step && !_turnRehosted && _session.Mode == SessionMode.Offline)
                {
                    // #396: the hand-over is over; record the host's line and host again for the client to come back to
                    _turnRehosted = true;
                    Record(_session.TurnSaveName != "", "turn-end (host) -> " + (_session.TurnSaveName != "" ? "ok: " : "fail: ") + _session.TurnNotice);
                    if (_steamKind != null) Steam.Host(_session, HostBotName, _steamKind == "public");
                    else _session.StartHost(Port, HostBotName);
                    Say("hosting again after the hand-over (" + (_clock - _turnSince).ToString("0") + " s)");
                }
                while (_inbox.Count > 0)
                {
                    KeyValuePair<int, string> item = _inbox.Dequeue();
                    string[] p = SplitReply(item.Value);
                    if (p.Length >= 2 && p[0] == "ready") { NoteReady(p[1], item.Key, Botcleanup.Parse(p.Length >= 3 ? string.Join("|", p.Skip(2).ToArray()) : "")); continue; }   // a copy back after a restart
                    string stepField; int from;
                    if (p.Length < 3 || (p[0] != "done" && p[0] != "state") || !SplitStep(p[1], out stepField, out from) || stepField != _step.ToString()) continue;
                    _playerOfLetter[from] = item.Key;   // a rejoin gives the copy a new player id
                    if (!_awaitLetters.Contains(from) || _stepReplies.ContainsKey(from)) continue;
                    _stepReplies[from] = p;
                    if (_stepReplies.Count < _awaitLetters.Count) continue;
                    ClientStepAnswered();
                    return;
                }
                if (_script[_step].StartsWith("expect-instep") && _clock - _lastNudge > 2f) { _lastNudge = _clock; _session.SendDigestNow(); }
                if (_clock > _replyDeadline && _script[_step].StartsWith("mode-check ", StringComparison.Ordinal))
                {
                    // Audit 2026-12-08: this used to be a log line only, so a copy that never answered was never checked.
                    Record(false, "scenario " + ScenarioOf(_step) + ": " + MissingLetters("the client") + " did not answer the mode check in time (its mode was not checked); going on");
                    if (_stepReplies.Count > 0) { ClientStepAnswered(); return; }
                    _waitingReply = false; _step++;
                    return;
                }
                if (_clock > _replyDeadline)
                {
                    Record(false, _script[_step] + " -> no answer from " + MissingLetters("the client") + " in time");
                    if (_stepReplies.Count > 0) { ClientStepAnswered(); return; }
                    _waitingReply = false; _step++;
                }
                return;
            }

            // Sweep B10: a joined copy back under a new player id says "ready" again after its Welcome; note it between
            // steps too, so its letter names the new id before the next step. Anything else between steps is dropped.
            while (_inbox.Count > 0)
            {
                KeyValuePair<int, string> item = _inbox.Dequeue();
                string[] rp = item.Value.Split(new[] { '|' }, 3);
                if (rp.Length >= 2 && rp[0] == "ready") NoteReady(rp[1], item.Key, Botcleanup.Parse(rp.Length == 3 ? rp[2] : ""));
            }
            // #252: while the host itself is out of the game (its own loading screen after goto-area, a save loaded on the
            // host) no step runs: it would hit the loading screen. A host loading screen of 1-2.5 minutes was seen with the
            // window in the background. The steps are held up to HostLoadingHoldSeconds; a "wait" and a "retry" window do
            // not count down meanwhile, so "wait 25" after a travel starts counting once the host is back. Past the limit
            // the run fails and ends as before.
            // Run 906b q906b019: at the main menu after the story's end (GameOver Won) the host does not come back by itself:
            // the steps go on (they check the end, then load a save), instead of a 300 s hold that failed the run.
            if (!Showgameover.BotHoldsForHost(_game.InGame, _game.StoryEndedAtMenu))
            {
                if (_hostOutSince >= 0) { Say("the host is back in the game after " + (_clock - _hostOutSince).ToString("0") + " s; step " + _step + " goes on"); _busySince = Hostfreeze.BusySinceAfterHostBack(_busyHeld, _busySince, _hostOutSince, _clock); _quietSince = _clock; }
                _hostOutSince = -1; _lastInGame = _clock;
            }
            else
            {
                float hostHold = HoldLimit(HostLoadingHoldSeconds);   // #397
                if (_hostOutSince < 0) { _hostOutSince = _clock; Say("holding step " + _step + " (at most " + hostHold.ToString("0") + " s): the host is loading or out of the game"); }
                if (_clock - _lastInGame > hostHold) { Record(false, "the host has been out of the game for " + hostHold.ToString("0") + " s before step " + _step); Finish(false); return; }
                if (sinceLastSteps > 0 && sinceLastSteps < 5) { _nextAt += sinceLastSteps; if (_retryStep == _step) _retryUntil += sinceLastSteps; }
                return;
            }
            if (_clock < _nextAt && !SettledEarly()) return;
            _settleCap = 0;
            // Never act while a save is on its way to the client or being loaded there: the step would hit a loading screen.
            // The players' phases also cover a player still loading after the host stopped waiting for their Ready
            // (a 150 s loading screen was seen) and one loading for another reason (thread "phases").
            // #233: a save that is only DUE (the host's game refuses to save during a fight, a conversation or a cutscene)
            // is not on its way to anyone and can stay due for a whole fight. Holding every step 240 s for it made each
            // step of a turn-based fight take four minutes. After a short grace the steps go on, said once per wait.
            bool refused = _session.HandoffRefusedSeconds >= SaveRefusedGraceSeconds && !_session.AnyPlayerBusyLoading;
            if (!refused) _saidRefused = false;
            else if (!_saidRefused) { _saidRefused = true; Say("a save for the others is due but the host's game will not save now (fight, conversation or cutscene); the steps go on without waiting for it"); }
            float busyHold = HoldLimit(BusyHoldSeconds);   // #397
            bool busy = !refused && (_session.HandoffPending || _session.AnyPlayerBusyLoading);
            // q886 rerun (n-join-menu): a hold that ran out is not taken again for the same busy state, so a player parked
            // at the menu on purpose costs one hold, not one per step (Hostfreeze.HoldSpent).
            string busyKey = busy ? Hostfreeze.BusyKey(_session.PlayerPhases, _session.HandoffPending) : "";
            if (!busy) _spentBusyKey = null;
            else if (Hostfreeze.HoldSpent(busyKey, _spentBusyKey)) busy = false;
            else if (_spentBusyKey != null) { _spentBusyKey = null; _busySince = _clock; }   // a new busy state: a new hold
            if (busy && _clock - _busySince >= busyHold)
            {
                _spentBusyKey = busyKey;
                Say("hold for step " + _step + " ran out after " + busyHold.ToString("0") + " s; the steps go on and are not held again while this stays as it is (" + _session.PhaseSummary() + ")");
                busy = false;
            }
            if (busy)
            {
                _quietSince = _clock; _busyHeld = true;   // thread "hostfreeze": the host's own save or load pauses this hold's clock, never restarts it
                if (_clock - _busySince > 20 && _clock - _saidHeldAt > 60) { _saidHeldAt = _clock; Say("holding step " + _step + " (at most " + busyHold.ToString("0") + " s): " + (_session.AnyPlayerBusyLoading ? "a player is joining, getting a save or loading" : "a save for the others is being made, sent or loaded") + "; " + _session.PhaseSummary()); }
                return;
            }
            if (_clock - _quietSince < 3) return;
            _busySince = _clock; _busyHeld = false;
            if (_step >= _script.Count && !SoakRefill()) { _finishing = true; BeginMark(null); return; }
            if (_session.PlayerCount < 2 && !ClientAwayAllowed) { Record(false, "the client left before step " + _step); Finish(false); return; }

            string line = FillVars(FillLetterNames(FillNames(_script[_step], _session.PlayerName(Session.HostId), ClientName(1))));
            string[] w = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string skipWhy;
            // #253: "always <step>" runs even when an earlier step skipped the rest of its scenario (a give-back at the
            // end: "always H assign {caster} {caster.owner}"). A line with a {name} that no "pick" filled is left out.
            bool always = w.Length > 1 && w[0] == "always";
            if (always)
            {
                w = w.Skip(1).ToArray(); line = string.Join(" ", w);
                if (System.Text.RegularExpressions.Regex.IsMatch(line, @"\{[A-Za-z0-9_.]+\}")) { Say("step " + _step + " left out: " + line + " (nothing was picked for it)"); _step++; return; }
            }
            int ignored;
            bool retry = w[0] == "retry" && w.Length > 3 && (w[2] == "H" || ClientRole(w[2], out ignored));
            if (retry)
            {
                _retryFor = Number(w, 1, 20) * _slow;   // audit T8
                w = w.Skip(2).ToArray();
            }
            int letterOf;
            if (w[0] == "fresh-counters")
            {
                // #190: before a scenario named in run.txt, every copy starts its bot counters anew ("fresh-counters"),
                // so a scenario never answers for what an earlier one left behind. Not a step: nothing is counted, and a
                // build whose game does not know the action just says so.
                string name = w.Length > 1 ? w[1] : "?";
                RestoreSwitches();   // the last scenario's switches as it found them
                string result;
                try { result = _game.BotAction(new[] { "fresh-counters", name }, _session); }
                catch (Exception ex) { result = "fail: " + ex.Message; }
                if (result != null && result.IndexOf("left behind", StringComparison.Ordinal) >= 0) Say("scenario " + name + ": " + result);
                MarkHeard();   // log-seen and marker-seen look from here
                _session.StoryFixes.Mark();   // run A: storyfix-done/print count from here
                _session.SendBot("begin|" + _step + "|" + name);
                _step++;
                return;
            }
            if (w[0] == "soak-cycle-start" || w[0] == "soak-cycle-end")
            {
                // thread "soak": the bounds of a cycle scenario (not steps). At the end the switches it changed on the host go back.
                bool end = w[0] == "soak-cycle-end";
                if (end) { RestoreSwitches(); _soakCycleEndedAt = _clock; }
                // "cleanup" inside the cycle gives characters back to the owners they had when it started (the soak's own
                // split), not to those of the run's first step, before the soak's preamble gave the joined copies theirs
                else if (_session.Mode == SessionMode.Host) _ownersAtStart = _session.Party.Where(p => !string.IsNullOrEmpty(p.UnitId)).GroupBy(p => p.UnitId).ToDictionary(g => g.Key, g => _session.OwnerOf(g.Key));
                Say("soak: cycle " + (w.Length > 1 ? w[1] : "?") + (end ? " ended" : " starts") + " (" + ScenarioOf(_step) + ")");
                _step++;
                return;
            }
            if (!always && w[0] != "scenario" && w[0] != "missing-scenario" && _skipScenarios.TryGetValue(ScenarioOf(_step), out skipWhy))
            {
                // An earlier step of this scenario found nothing to act on in this save: its other steps are not run
                // (they would fail on that alone); waits take no time.
                bool need = w[0] == "H" && w.Length > 1 && w[1] == "needs";   // #54: a further need of a skipped scenario is not asked and not listed
                if (w[0] != "wait" && !need) RecordSkip(line + " -> not run: " + skipWhy, null);
                _step++;
                return;
            }
            if (w[0] == "wait")
            {
                _nextAt = _clock + Number(w, 1, 3) * _slow;   // audit T8
                _settleAfter = QuickSettle && _role == Role.Host ? LoadStepBefore(_step) : null;
                _settleCap = _settleAfter != null ? Number(w, 1, 3) * _slow : 0; _settleFrom = _clock; _settleQuiet = -1;
                _step++;
            }
            else if (w[0] == "scenario")
            {
                // The start of a scenario that was included: close the last one's counters (not a step of its own).
                string name = w.Length > 1 ? w[1] : "?";
                bool fresh = _marks.Count == 0 || _marks[_marks.Count - 1].Scenario != name || _results.Count != _resultsAtMark;
                _step++;
                if (fresh) { Say("scenario " + name); BeginMark(name); }
                // q886: a full-suite chunk loads one fixture in its own lines, then includes the scenarios that run on it. When
                // that fixture was found wrong, each of them fails once with the reason instead of running in the wrong place.
                string badWhy;
                if (fresh && _runFixture != null && _badFixtures.TryGetValue(_runFixture, out badWhy) && !_skipScenarios.ContainsKey(name))
                {
                    _skipScenarios[name] = BadFixtureSkip(_runFixture);
                    Record(false, "scenario " + name + " not run: it runs on the fixture " + _runFixture + " this run loaded, which is wrong (" + badWhy + ")");
                }
            }
            else if (w[0] == "mode-check")
            {
                // #279: before a scenario named in run.txt, both copies must be in a mode it can start in (no trade window,
                // menu or conversation left open by the last one). Not a step when both are: nothing is counted. Otherwise
                // one FAIL names the mode and the rest of the scenario is skipped, instead of each step failing on it.
                string modes = w.Length > 2 ? w[2] : DefaultStartModes;
                string result;
                try { result = _game.BotAction(new[] { "mode-check", modes }, _session); }
                catch (Exception ex) { result = "fail: " + ex.Message; }
                if (ModeRefused(result))
                {
                    if (ModeRetryLater()) return;   // 2026-12-11: a load or area change from the scenario before may still be settling
                    ModeStop("host", result); _step++; _nextAt = _clock; return;
                }
                _modeHost = result ?? "";
                SendDo(AllLetters(), "mode-check " + modes);
                _replyDeadline = _clock + 30;
            }
            else if (w[0] == "missing-scenario")
            {
                Record(false, "no scenario named '" + (w.Length > 1 ? w[1] : "") + "' built into the mod, and no file '" + (w.Length > 1 ? w[1] : "") + ".txt' in " + string.Join(" or ", ScenarioFolders().ToArray()));
                _step++;
            }
            else if (w[0] == "missing-fixture")
            {
                Record(false, "cannot read the '# fixture:' header item '" + string.Join(" ", w.Skip(1).ToArray()) + "': use '<tag>' or '<tag> chapter <1-9>', the tag of letters, digits and '-'");
                _step++;
            }
            else if (w[0] == "expect-same")
            {
                if (w.Length < 2) Record(false, line + " -> expect-same needs the word to compare after");
                else if (_lastH == null || _lastCs.Count == 0) Record(false, line + " -> needs a host (H) and a client (C) result before it");
                else
                {
                    // Tables: the host's result against every joined copy that answered the newest client step.
                    int tokens = (int)Number(w, 2, 1);
                    // get-flag's "not set" has no '=': read as Flagunset.UnsetValue (PC fixture job 2026-12-15 twins-taldor-leave)
                    string a = WordsAfter(_lastH, w[1], tokens) ?? Flagunset.ReadUnset(_lastH, w[1]);
                    foreach (KeyValuePair<int, string> kv in _lastCs)
                    {
                        string b = WordsAfter(kv.Value, w[1], tokens) ?? Flagunset.ReadUnset(kv.Value, w[1]);
                        Record(a != null && a == b, line + " -> host '" + (a ?? "(no '" + w[1] + "')") + "', " + (_lastCs.Count > 1 ? "C" + kv.Key : "client") + " '" + (b ?? "(no '" + w[1] + "')") + "'");
                    }
                }
                _step++; _nextAt = _clock + 0.5f;
            }
            else if (w[0] == "expect-min")
            {
                // Audit 2026-12-08: expect-same passes when both copies say 0 or none, so a scenario could pass while
                // nothing happened. "expect-min <word> <n> [H|C|both] [or-skip]": the number after <word> in the newest
                // host and/or client result must be at least n; with or-skip a smaller number skips the rest of the
                // scenario (the save has nothing for it) instead of failing.
                string why = ExpectMinUsage(w);
                if (why != null) Record(false, line + " -> " + why);
                else
                {
                    string who = w.Length > 3 && w[3] != "or-skip" ? w[3] : "both";
                    bool orSkip = w[w.Length - 1] == "or-skip";
                    double least = Number(w, 2, 1);
                    var answers = new List<KeyValuePair<string, string>>();
                    if (who != "C") answers.Add(new KeyValuePair<string, string>("host", _lastH));
                    if (who != "H") { if (_lastCs.Count == 0) answers.Add(new KeyValuePair<string, string>("client", null)); foreach (KeyValuePair<int, string> kv in _lastCs) answers.Add(new KeyValuePair<string, string>(_lastCs.Count > 1 ? "C" + kv.Key : "client", kv.Value)); }
                    var short_ = new List<string>(); bool all = true;
                    foreach (var a in answers) { string got; bool ok = AtLeast(a.Value, w[1], least, out got); all &= ok; short_.Add(a.Key + " '" + got + "'"); }
                    string text = line + " -> " + string.Join(", ", short_.ToArray()) + " (wanted at least " + least.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";
                    if (!all && orSkip) RecordSkip(text + " -> skip: nothing of '" + w[1] + "' here", "nothing of '" + w[1] + "' in this save");
                    else Record(all, text);
                }
                _step++; _nextAt = _clock + 0.5f;
            }
            else if (w[0] == "expect-instep")
            {
                float limit = Number(w, 1, 20) * _slow;   // audit T8
                _session.SendDigestNow(); _lastNudge = _clock;
                _session.SendBot("check|" + _step + "|" + limit.ToString(System.Globalization.CultureInfo.InvariantCulture));   // every joined copy answers
                AwaitLetters(AllLetters());
                _replyDeadline = _clock + limit + 10;
            }
            else if (w[0] == "H" && w.Length > 1 && w[1] == "turn-end")
            {
                if (!_session.CanHandOver) { Record(false, line + " -> fail: no hand-over possible (switch hostturns off on the host, or nobody joined)"); _step++; return; }
                string shared = _session.SharedAccountWith();   // run A on 0.9.4: two copies on one account
                if (shared != null) { string why = "skip: " + Session.SharedAccountWhy(shared); RecordSkip(line + " -> " + why, SkipReason(why)); _step++; return; }
                SendDo(AllLetters(), "turn-await");   // every joined copy waits for the end, then rejoins and answers
                _session.EndAndHandOver();
                _turnEndStep = _step; _turnRehosted = false; _turnSince = _clock;
                _replyDeadline = _clock + HoldLimit(600);
                Say("step " + _step + ": ending the session with a hand-over");
            }
            else if (ClientRole(w[0], out letterOf) && w.Length > 1)
            {
                List<int> to = letterOf < 0 ? AllLetters() : new List<int> { letterOf };
                if (letterOf > 0 && letterOf >= _tableSize) { RecordSkip(line + " -> skip: needs C" + letterOf + " (a table of " + (letterOf + 1) + " copies; this one has " + _tableSize + ")", "needs C" + letterOf); _step++; return; }
                SendDo(to, string.Join(" ", w.Skip(1).ToArray()));
                _replyDeadline = _clock + (w[1] == "rejoin" || w[1] == "soak-drop" ? 360 : 30);
            }
            else if (w[0] == "players")
            {
                // "# players: 3" in a scenario file: the table must have at least that many copies, else the scenario is skipped.
                int need = (int)Number(w, 1, 2);
                if (need > _tableSize) RecordSkip("scenario " + ScenarioOf(_step) + " -> skip: needs " + need + " players (this table has " + _tableSize + "; autotest/" + TableFile + ")", "needs " + need + " players");
                else Say("scenario " + ScenarioOf(_step) + " needs " + need + " players -> ok (table of " + _tableSize + ")");
                _step++; _nextAt = _clock;
            }
            else if (w[0] == "H" && w.Length > 1)
            {
                string result;
                RememberSwitches(w.Skip(1).ToArray());
                string blocked = w[1] == "fixture-save" ? FixtureSaveBlocked(_fixtureCheckFailedIn, ScenarioOf(_step), _fixtureCheckFailedWhy) : null;
                if (w[1] == "fixture-load" && !always && w.Length > 2 && ScenarioOf(_step) == "main") _runFixture = w[2];
                if (blocked == null && w[1] == "fixture-load" && !always && w.Length > 2) blocked = FixtureLoadBlocked(_badFixtures, w[2]);
                if (blocked != null)
                {
                    Record(false, line + " -> " + blocked);
                    if (w[1] == "fixture-load") { string sc = ScenarioOf(_step); if (sc != "main" && !_skipScenarios.ContainsKey(sc)) _skipScenarios[sc] = BadFixtureSkip(w[2]); }
                    _step++; _nextAt = _clock + 0.5f; return;
                }
                try { result = FixtureSaveVerify(w) ?? HostAction(w.Skip(1).ToArray()); }
                catch (Exception ex) { result = "fail: " + ex.GetType().Name + ": " + ex.Message; _game.Log("BOT action failed: " + ex); }
                if (always) result = Pickfollow.GiveBackGone(result, _filledOutOfParty) ?? result;
                if (always) result = Cleanupskip.Settle(w[1], result) ?? result;   // PC run 2026-12-16 hollow68: nothing left to put back is not a skip
                if (w[1] == "needs")
                {
                    // #54: a scenario's "# needs:" header line. Not a step of the scenario: when it is met nothing is
                    // counted; when the save lacks it the whole scenario is skipped, with the game's reason. A build
                    // whose game does not know "needs" (unknown action) counts as met, so the scenario runs as before.
                    string need = string.Join(" ", w.Skip(2).ToArray());
                    if (NeedMet(result)) Say("scenario " + ScenarioOf(_step) + " needs " + need + " -> " + result + (result.StartsWith("ok") ? "" : " (not checked by this build: taken as met)"));
                    else RecordSkip("scenario " + ScenarioOf(_step) + ": " + result + " (needs " + need + ")", SkipReason(result));
                    _step++; _nextAt = _clock;
                    return;
                }
                if (_stepHeld) { _stepHeld = false; _nextAt = _clock + 0.25f; return; }   // #450: the action is not done yet (cleanup letting deaths settle)
                if (RetryAgain(retry, result)) return;
                _lastH = result;
                if (w[1] == "stall" && result != null && result.StartsWith("ok"))
                {
                    // q940g001: a stall past the joined copies' lost-host time drops them on purpose; they come back by themselves
                    double away = Hostfreeze.ClientAwayAfterStall(Number(w, 2, 0));
                    if (away > 0) { _clientAwayUntil = Math.Max(_clientAwayUntil, _clock + (float)away); Say("the joined copies may be out of the session for up to " + away.ToString("0") + " s after this stall (they reconnect by themselves)"); }
                }
                if (w[1] == "fixture-check") { bool held = result != null && result.StartsWith("ok"); _fixtureCheckFailedIn = held ? null : ScenarioOf(_step); _fixtureCheckFailedWhy = held ? null : result; }
                if (w[1] == "fixture-verify" && w.Length > 2 && result != null && !result.StartsWith("ok") && !IsSkip(result))
                {
                    // q886: a wrong fixture fails here, once, and its scenario stops (see FixtureLoadBlocked)
                    if (result.StartsWith("wait")) result = "fail: the game did not settle to check fixture " + w[2] + ": " + result;
                    _badFixtures[w[2]] = result;
                    string sc = ScenarioOf(_step);
                    if (sc != "main" && !_skipScenarios.ContainsKey(sc)) _skipScenarios[sc] = BadFixtureSkip(w[2]);
                }
                if (w[1] == "fixture-save" && w.Length > 2 && result != null && result.StartsWith("ok")) _badFixtures.Remove(w[2]);
                if (IsSkip(result)) RecordSkip(line + " -> " + result, SkipReason(result));
                else Record(result.StartsWith("ok"), line + " -> " + result + RetryNote(retry));
                _step++; _nextAt = _clock + 0.5f;
            }
            else if (SoakPlan.IsSoakLine(line)) { Record(false, "cannot read script line: " + line + " (" + SoakNotFirst + ")"); _step++; }   // run A on 0.9.4 (runA8)
            else { Record(false, "cannot read script line: " + line); _step++; }
        }

        /// <summary>
        /// q886 (2026-12-10): before "H fixture-save TAG" writes a fixture that is in the manifest, the game is checked against
        /// it, so a build that did not reach its point (ch1-olegs saved in the prologue throne room) writes nothing and fails.
        /// Null when the save may go ahead (or the tag has no entry); otherwise the failure.
        /// </summary>
        string FixtureSaveVerify(string[] w)
        {
            if (w.Length < 3 || w[1] != "fixture-save" || FixtureManifest.Find(w[2]) == null) return null;
            string v = FixtureManifest.Verify(w[2], a => _game.BotAction(a, _session));
            return v.StartsWith("ok") ? null : "fail: not written: " + (v.StartsWith("fail: ") ? v.Substring(6) : v);
        }

        string HostAction(string[] w)
        {
            if (w[0] == "fixture-verify") return w.Length == 2 ? FixtureManifest.Verify(w[1], a => _game.BotAction(a, _session)) : "fail: fixture-verify <tag>";
            if (w[0] == "assign" && w.Length == 3 && w[1] == "all")
            {
                // PC rerun round 4 (ch1-end-chapter-switch-4, ch1-oleg-defence-4): the table's chunk began with every member already
                // a joined player's (the campaign's party memory gives characters back at join), so "pick c 3|any owned H" found
                // nobody. A scenario starts from a known state with "H assign all H" (src/Ownreset.cs).
                if (w[2] != "H") return "fail: assign all H (every party member back to the host; a joined copy gets members by assign <member> C..)";
                var back = Ownreset.Back(_session.Party.Select(p => new KeyValuePair<string, int>(p.UnitId, _session.OwnerOf(p.UnitId))).ToList(), Session.HostId);
                foreach (string u in back) _session.Assign(u, Session.HostId);
                return Ownreset.Answer(back.Select(u => { Net.PartySlot sl = _session.Party.FirstOrDefault(p => p.UnitId == u); return sl != null ? sl.Name : u; }).ToList(), _session.Party.Count);
            }
            if (w[0] == "assign" && w.Length >= 3)
            {
                Net.PartySlot slot = SlotFor(w[1]);
                if (slot == null) return "fail: no party member '" + w[1] + "'";
                int letter;
                int owner = ClientRole(w[2], out letter) && letter > 0 ? PlayerOfLetter(letter) : Session.HostId;
                _session.Assign(slot.UnitId, owner);
                return "ok: " + slot.Name + " now belongs to " + _session.PlayerName(owner);
            }
            if (w[0] == "pick" && !IsObjectPick(w))
            {
                // #253/#245: "pick <name> <who> [owned H|C]" chooses a party member by name (or index), optionally only
                // among those a player controls, and later lines of the run say {name} for its party index and
                // {name.owner} for H or C (who controlled it when picked: "H assign {name} {name.owner}" gives it back).
                // #427: a last word "not-main" passes over the main character while another member fits (deaths-door: a
                // death's door mark on the main character ended the game in a later scenario).
                // PC rerun round 4: a last word "caster" passes over members who cannot cast spells or have a toggle whose buff
                // forbids them (rage), while another member fits (src/Castready.cs, the game's "cast-blocked").
                bool notMain = false, caster = false;
                while (w.Length > 3 && (w[w.Length - 1] == "not-main" || w[w.Length - 1] == "caster"))
                {
                    if (w[w.Length - 1] == "caster") caster = true; else notMain = true;
                    w = w.Take(w.Length - 1).ToArray();
                }
                int ownedLetter;
                if (w.Length < 3 || (w.Length > 3 && (w.Length != 5 || w[3] != "owned" || (w[4] != "H" && !(ClientRole(w[4], out ownedLetter) && ownedLetter > 0)))))
                    return "fail: pick <name> <member|member|...|any> [owned H|C|C1|C2|C3] [not-main] [caster]";
                string mainId = notMain ? MainCharacterId() : null;
                List<Net.PartySlot> party = _session.Party;
                var blocked = new Dictionary<int, string>();
                Func<int, bool> avoid = i => (mainId != null && party[i].UnitId == mainId) || (caster && CastBlocked(i, blocked));
                int index; string why = PickMember(party, w[2], w.Length == 5 ? w[4] : null, out index, notMain || caster ? avoid : null);
                if (index < 0) return "skip: " + why;
                Net.PartySlot slot = _session.Party[index];
                string owner = RoleOf(OwnerOfSlot(slot));
                string scope = ScenarioOf(_step) + "|";
                _vars[scope + w[1]] = index.ToString(); _vars[scope + w[1] + ".owner"] = owner;
                _pickUnit[scope + w[1]] = slot.UnitId;   // PC rerun round 4 ch5-dream-party: {name} follows the member when the party is reordered
                _vars[scope + w[1] + ".name"] = slot.Name;   // run B: {name.name} still finds a member moved to the reserve (its index is gone)
                string castNote = caster && CastBlocked(index, blocked) ? "; no other member fits, and this one may not cast: " + blocked[index] : "";
                return "ok: {" + w[1] + "} = " + index + " (" + slot.Name + ", controlled by " + _session.PlayerName(OwnerOfSlot(slot)) + ", " + owner + ")" + castNote;
            }
            if (w[0] == "owner-is" && w.Length == 3 && (w[2] == "H" || w[2] == "C")) return _session.BotOwnerIs(SlotFor(w[1]), w[2]);
            { int ol; if (w[0] == "owner-is" && w.Length == 3 && ClientRole(w[2], out ol) && ol > 0) return OwnerIsLetter(SlotFor(w[1]), ol); }
            if (w[0] == "handoff") { _session.RequestHandoff("the test asked for it"); return "ok: save requested"; }
            if (w[0] == "cleanup") return Cleanup(w);
            return PhaseAction(w, _session) ?? SoakAction(w) ?? SteamAction(w) ?? GameAct(w);
        }

        /// <summary>
        /// Audit 2026-12-08: the game's answer to an action, checked against the orders this copy cancelled meanwhile.
        /// "ok: X ordered to ..." only says the order was given; when the session cancelled it here ("cancelled here:
        /// belongs to ...") nothing ran and the step used to pass. A last word "may-cancel" on the step allows it (a
        /// scenario that gives the order to see it refused).
        /// </summary>
        string GameAct(string[] w)
        {
            bool mayCancel = w.Length > 1 && w[w.Length - 1] == "may-cancel";
            if (mayCancel) w = w.Take(w.Length - 1).ToArray();
            int before = _session.LocalCancels;
            string result = _game.BotAction(w, _session);
            return OrderCheck(result, _session.LocalCancels - before, _session.LastCancel, mayCancel);
        }

        /// <summary>An "ok" answer that says an order was given, while <paramref name="cancelled"/> orders were cancelled on
        /// this copy during the action, becomes a "fail:" naming the verdict. Anything else is returned as it is.</summary>
        public static string OrderCheck(string result, int cancelled, string verdict, bool mayCancel)
        {
            if (mayCancel || cancelled <= 0 || result == null || !result.StartsWith("ok", StringComparison.Ordinal)) return result;
            if (result.IndexOf(" ordered to ", StringComparison.Ordinal) < 0 && result.IndexOf(" given a script move", StringComparison.Ordinal) < 0) return result;
            string said = result.StartsWith("ok:", StringComparison.Ordinal) ? result.Substring(3).TrimStart() : result.Substring(2).TrimStart();
            return "fail: " + said + "; but " + (cancelled == 1 ? "the order was" : cancelled + " orders were") + " cancelled on this copy (" + (verdict ?? "?") + "), so nothing ran (add may-cancel to the step if that is the point)";
        }

        int OwnerOfSlot(Net.PartySlot slot) { return _session.OwnerOf(slot.UnitId); }

        // ---------------------------------------------------------------- tables of 2-4 copies (docs/design/N-PLAYER.md section 9)

        /// <summary>"C" is C1, "C1".."C3" that joined copy, "C*" every joined copy (letter -1). False for anything else.</summary>
        public static bool ClientRole(string word, out int letter)
        {
            letter = 0;
            if (word == "C") { letter = 1; return true; }
            if (word == "C*") { letter = -1; return true; }
            int n;
            if (word != null && word.Length == 2 && word[0] == 'C' && int.TryParse(word.Substring(1), out n) && n >= 1 && n < MaxTable) { letter = n; return true; }
            return false;
        }

        /// <summary>"12@2" is step 12 from C2; "12" (no letter) is C1's. False when the letter cannot be read.</summary>
        public static bool SplitStep(string field, out string step, out int letter)
        {
            step = field ?? ""; letter = 1;
            int at = step.IndexOf('@');
            if (at < 0) return true;
            string l = step.Substring(at + 1); step = step.Substring(0, at);
            return int.TryParse(l, out letter) && letter >= 1 && letter < MaxTable;
        }

        /// <summary>The copies a run's table has (autotest/table.txt "size N", 2 to MaxTable); 2 without the file.</summary>
        int ReadTableSize()
        {
            try
            {
                string f = Path.Combine(_folder, TableFile);
                if (!File.Exists(f)) return 2;
                return ParseTableSize(File.ReadAllLines(f));
            }
            catch (Exception) { return 2; }
        }

        /// <summary>"size 3" (or a line that is just "3") in table.txt; 2 when there is none or it is out of range.</summary>
        public static int ParseTableSize(IEnumerable<string> lines)
        {
            foreach (string raw in lines ?? new string[0])
            {
                string[] w = (raw ?? "").Trim().Split(new[] { ' ', '\t', ':', '=' }, StringSplitOptions.RemoveEmptyEntries);
                int n;
                if (w.Length == 2 && w[0] == "size" && int.TryParse(w[1], out n)) return n >= 2 && n <= MaxTable ? n : 2;
                if (w.Length == 1 && int.TryParse(w[0], out n)) return n >= 2 && n <= MaxTable ? n : 2;
            }
            return 2;
        }

        /// <summary>Joined copy: the step field of an answer, with this copy's letter ("12@2").</summary>
        string Mine(string step) { return step + "@" + (_letter > 0 ? _letter : 1); }

        /// <summary>Joined copy: true when a "do" or "check" text is for this copy; the address ("@2 " or "@* ") is taken off.</summary>
        bool ForMe(ref string text)
        {
            if (text == null || !text.StartsWith("@", StringComparison.Ordinal)) return true;
            int space = text.IndexOf(' ');
            string target = space < 0 ? text.Substring(1) : text.Substring(1, space - 1);
            text = space < 0 ? "" : text.Substring(space + 1);
            return target == "*" || target == (_letter > 0 ? _letter : 1).ToString();
        }

        /// <summary>Host: a joined copy said it is ready ("0@&lt;copy id&gt;"). Gives it its letter (the next free one, kept for
        /// the run) and tells it; 0 when the table is full. The newest player id of that copy is noted.</summary>
        int NoteReady(string field, int from, Botcleanup.Copy copy)
        {
            int at = (field ?? "").IndexOf('@');
            int copyId;
            if (at < 0 || !int.TryParse(field.Substring(at + 1), out copyId)) copyId = -1 - from;   // an older build: tell copies apart by player id
            int letter;
            if (!_letterOfCopy.TryGetValue(copyId, out letter))
            {
                if (_letterOfCopy.Count >= _tableSize - 1) { if (_tableSize > 2 || _letterOfCopy.Count > 0) Say("one more joined copy is ready than this table has (" + _tableSize + " copies, autotest/" + TableFile + "); it is left out of the run"); return 0; }
                letter = _letterOfCopy.Count + 1;
                _letterOfCopy[copyId] = letter;
            }
            _playerOfLetter[letter] = from;
            _clientCopies[letter] = copy;
            _session.SendBot("letter|0|" + copyId + " " + letter);
            return letter;
        }

        /// <summary>Host: the letters of every joined copy of this run (C1 alone in a two-copy run, or before anyone said ready).</summary>
        List<int> AllLetters()
        {
            var all = _letterOfCopy.Values.OrderBy(l => l).ToList();
            return all.Count == 0 ? new List<int> { 1 } : all;
        }

        void AwaitLetters(List<int> letters)
        {
            _awaitLetters.Clear(); _stepReplies.Clear();
            foreach (int l in letters) _awaitLetters.Add(l);
            _waitingReply = true;
        }

        /// <summary>Host: a "do" line for these joined copies ("@2 " for one, "@* " for every one); the step waits for each answer.</summary>
        void SendDo(List<int> letters, string text)
        {
            bool all = letters.Count > 1 || (letters.Count == 1 && _letterOfCopy.Count <= 1 && letters[0] == 1);
            _session.SendBot("do|" + _step + "|" + (all ? "@* " : "@" + letters[0] + " ") + text);
            AwaitLetters(letters);
        }

        /// <summary>Host: the letters a step still waits for, as words ("C2, C3"); <paramref name="one"/> when it waits for one copy only.</summary>
        string MissingLetters(string one)
        {
            if (_awaitLetters.Count <= 1) return one;
            return string.Join(", ", _awaitLetters.Where(l => !_stepReplies.ContainsKey(l)).OrderBy(l => l).Select(l => "C" + l).ToArray());
        }

        /// <summary>Host: the session's player id of a letter: the newest one that copy answered from, else the joined players in join order.</summary>
        int PlayerOfLetter(int letter)
        {
            int id;
            if (_playerOfLetter.TryGetValue(letter, out id) && _session.Players.Any(p => p.Id == id)) return id;
            var joined = _session.Players.Where(p => p.Id != Session.HostId && !_playerOfLetter.Where(kv => kv.Key != letter).Any(kv => kv.Value == p.Id)).OrderBy(p => p.Id).Select(p => p.Id).ToList();
            if (_playerOfLetter.Count == 0) return letter - 1 < joined.Count ? joined[letter - 1] : Session.HostId;   // nobody said ready yet
            // Sweep B10: a copy back under a new id that has not said "ready" again: guess only when one letter and one
            // unclaimed joined player are left (two copies cut and back in the other order are not told apart by id order).
            int stale = _letterOfCopy.Values.Concat(new[] { letter }).Distinct().Count(l => !_playerOfLetter.TryGetValue(l, out id) || !_session.Players.Any(p => p.Id == id));
            return stale == 1 && joined.Count == 1 ? joined[0] : Session.HostId;
        }

        /// <summary>Host: the name of a joined copy's player, or null.</summary>
        string ClientName(int letter)
        {
            int id = PlayerOfLetter(letter);
            return id == Session.HostId ? null : _session.PlayerName(id);
        }

        /// <summary>{c1}, {c2}, {c3}: the joined copies' player names ({client} is {c1}).</summary>
        string FillLetterNames(string line)
        {
            if (line == null || line.IndexOf("{c", StringComparison.Ordinal) < 0) return line;
            for (int l = 1; l < MaxTable; l++) { string name = ClientName(l); if (name != null) line = line.Replace("{c" + l + "}", name); }
            return line;
        }

        /// <summary>"H" for the host, "C" for C1 (as before tables), "C2"/"C3" for the others; "C" for a joined player with no letter.</summary>
        string RoleOf(int playerId)
        {
            if (playerId == Session.HostId) return "H";
            for (int l = 2; l < MaxTable; l++) if (_playerOfLetter.ContainsKey(l) && PlayerOfLetter(l) == playerId) return "C" + l;
            return "C";
        }

        /// <summary>"pick ... owned &lt;who&gt;": H the host's, C any joined player's, C1..C3 that copy's.</summary>
        bool OwnedFits(int owner, string owned)
        {
            if (owned == null) return true;
            if (owned == "H") return owner == Session.HostId;
            if (owned == "C") return owner != Session.HostId;
            int l;
            return ClientRole(owned, out l) && l > 0 && owner != Session.HostId && owner == PlayerOfLetter(l);
        }

        /// <summary>"owner-is &lt;unit&gt; C2": that joined copy's player controls the unit.</summary>
        string OwnerIsLetter(Net.PartySlot slot, int letter)
        {
            if (slot == null) return "fail: no such party member";
            int owner = OwnerOfSlot(slot), want = PlayerOfLetter(letter);
            bool ok = want != Session.HostId && owner == want;
            return (ok ? "ok: " : "fail: ") + slot.Name + " is controlled by " + _session.PlayerName(owner) + (ok ? "" : ", not C" + letter + (want == Session.HostId ? " (no such joined copy)" : ""));
        }

        /// <summary>The result file's line for a table of three or four copies: every joined copy's build.</summary>
        IEnumerable<string> TableLines()
        {
            if (_tableSize <= 2 && _clientCopies.Count <= 1) return Enumerable.Empty<string>();
            return new[] { "TABLE " + _tableSize + " copies: " + string.Join("; ", _clientCopies.OrderBy(kv => kv.Key).Select(kv => "C" + kv.Key + " " + (kv.Value == null ? "(not known)" : kv.Value.Text)).ToArray()) };
        }

        /// <summary>Host: every joined copy the step waited for has answered (or the time is over): record the answers.</summary>
        void ClientStepAnswered()
        {
            var replies = _stepReplies.ToList();
            bool many = _awaitLetters.Count > 1;
            _stepReplies.Clear(); _awaitLetters.Clear();
            if (_script[_step].StartsWith("mode-check ", StringComparison.Ordinal))
            {
                bool stopped = false;
                foreach (var r in replies)
                {
                    string answer = string.Join(" ", r.Value.Skip(2).ToArray());
                    if (!stopped && r.Value[0] == "done" && ModeRefused(answer))
                    {
                        if (ModeRetryLater()) { _waitingReply = false; return; }
                        ModeStop(many ? "C" + r.Key : "client", answer); stopped = true;
                    }
                }
                if (!stopped) Say("scenario " + ScenarioOf(_step) + ": host " + Short(_modeHost) + "; " + string.Join("; ", replies.Select(r => (many ? "C" + r.Key : "client") + " " + Short(string.Join(" ", r.Value.Skip(2).ToArray()))).ToArray()));
                _waitingReply = false; _step++; _nextAt = _clock;
                return;
            }
            bool retryC = _script[_step].StartsWith("retry ");
            if (retryC) _retryFor = Number(_script[_step].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries), 1, 20) * _slow;   // audit T8
            if (retryC && !many && replies.Count == 1 && replies[0].Value[0] == "done" && RetryAgain(true, replies[0].Value[2])) { _waitingReply = false; return; }
            var last = new Dictionary<int, string>();
            foreach (var r in replies)
            {
                string[] p = r.Value;
                bool ok = p[0] == "done" ? p[2].StartsWith("ok") : p[2] == "ok";
                string text = string.Join(" ", p.Skip(2).ToArray());
                if (ok && p[0] == "state" && text.Contains(Resyncparts.Marker) && !Resyncparts.DeliberateDrift(ScenarioLines(_step)))
                {
                    ok = false;   // thread "resyncparts": in step only because the host resent what drifted: the drift is a sync bug
                    text += " -- in step only after an automatic resend: the live sync missed a change (see the DESYNC lines and diff-*.txt)";
                }
                if (p[0] == "done")
                {
                    last[r.Key] = text;
                    if (r.Key == 1) { _lastC = text; SteamClientAnswered(_script[_step], text); }   // a client away on purpose (Steam mode)
                }
                if (!ok && p[0] == "state") text += Checkwait.HostNote(text, _session.HostDigestWhy);   // PC rerun 2026-12-14: the host's own reason
                string head = _script[_step] + " -> " + (many ? "C" + r.Key + ": " : "");
                string settled = p[0] == "done" ? Cleanupskip.Settle(Cleanupskip.AlwaysVerb(_script[_step]), p[2]) : null;   // a joined copy's always line (src/Cleanupskip.cs)
                if (settled != null && Cleanupskip.AlwaysVerb(_script[_step]) != null) Record(true, head + settled);
                else if (p[0] == "done" && IsSkip(p[2])) RecordSkip(head + text, SkipReason(p[2]));
                else Record(ok, head + text + RetryNote(retryC));
            }
            if (last.Count > 0) _lastCs = last;
            _waitingReply = false; _step++; _nextAt = _clock + 0.5f;
        }

        /// <summary>#427: the main character's unit id as the host's game names it ("main-character" answers "ok: &lt;id&gt; ..."), or null.</summary>
        string MainCharacterId()
        {
            string answer;
            try { answer = _game.BotAction(new[] { "main-character" }, _session); }
            catch (Exception) { return null; }
            if (answer == null || !answer.StartsWith("ok: ", StringComparison.Ordinal)) return null;
            string[] t = answer.Substring(4).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            return t.Length > 0 ? t[0] : null;
        }

        /// <summary>
        /// #427: "cleanup [fight]" (host): the game kills what the bot spawned and enemies still fighting, ends the fight,
        /// clears the death's door marks the bot made ("bot-cleanup", src/Game/GameBridge.Botcleanup.cs); then every party
        /// member goes back to its owner at the steps' start (the host when that player left). "fight": the game's
        /// kills and the end of the fight only. Rules: src/Botcleanup.cs.
        /// </summary>
        string Cleanup(string[] w)
        {
            bool fightOnly;
            string bad = Botcleanup.ParseWords(w, out fightOnly);
            if (bad != null) return bad;
            if (_settle != null && _settle.Step == _step) return CleanupSettle();
            _settle = null;
            string game;
            try { game = _game.BotAction(fightOnly ? new[] { "bot-cleanup", "fight" } : new[] { "bot-cleanup" }, _session); }
            catch (Exception ex) { game = "fail: " + ex.GetType().Name + ": " + ex.Message; }
            var names = new List<string>();
            int given = 0;
            if (!fightOnly && _session.Mode == SessionMode.Host)
            {
                var now = _session.Party.Where(p => !string.IsNullOrEmpty(p.UnitId)).Select(p => new KeyValuePair<string, int>(p.UnitId, _session.OwnerOf(p.UnitId))).ToList();
                var present = new HashSet<int>(_session.Players.Select(p => p.Id));
                foreach (var kv in Botcleanup.GiveBack(now, _ownersAtStart, present, Session.HostId))
                {
                    _session.Assign(kv.Key, kv.Value);
                    given++;
                    Net.PartySlot slot = _session.Party.FirstOrDefault(p => p.UnitId == kv.Key);
                    names.Add((slot != null ? slot.Name : kv.Key) + " to " + _session.PlayerName(kv.Value));
                }
            }
            string answer = Botcleanup.Answer(game, given, names, fightOnly);
            if (Botcleanup.Killed(game) <= 0 || _session.Mode != SessionMode.Host) return answer;
            // #450: the host's game applies the deaths on its next unpaused tick and the joined copy follows two
            // corrections later. A cleanup made while paused (deaths-door) left the joined copy with a living enemy in a
            // fight. Let the game run until the deaths are applied and sent, then pause it again if it was paused.
            _settle = new CleanupWait { Step = _step, Answer = answer, Since = _clock, WasPaused = GamePaused };
            if (_settle.WasPaused) { GamePaused = false; Say("cleanup: unpausing while the deaths are applied and sent"); }
            _stepHeld = true;
            return "";
        }

        sealed class CleanupWait { public int Step; public string Answer; public float Since; public bool WasPaused; public int Unpaused; }
        /// <summary>#450: the game's pause, through the session's game interface (false and unchanged when it has none).</summary>
        bool GamePaused
        {
            get { var g = _game as IGame; return g != null && g.Paused; }
            set { var g = _game as IGame; if (g != null && g.Paused != value) g.Paused = value; }
        }
        CleanupWait _settle;   // #450: a cleanup letting its kills settle
        bool _stepHeld;        // #450: the H action is not done yet; the same step runs again shortly

        /// <summary>#450: one look while the cleanup lets the game run; the step's answer when done.</summary>
        string CleanupSettle()
        {
            string waitingAnswer;
            try { waitingAnswer = _game.BotAction(new[] { "bot-cleanup-waiting" }, _session); }
            catch (Exception ex) { waitingAnswer = "fail: " + ex.Message; }
            bool failed;
            string note = Botcleanup.Settle(_clock - _settle.Since, Botcleanup.Waiting(waitingAnswer), _settle.WasPaused, out failed);
            if (note == null)
            {
                // Paused meanwhile (an auto-pause, a relayed pause): the deaths still need a tick. Run A on 0.9.4: this
                // was done only when the game was paused at the cleanup's start, and 17 deaths waited 15 s for nothing.
                if (GamePaused) { GamePaused = false; _settle.Unpaused++; }
                _stepHeld = true;
                return "";
            }
            if (failed) note += " (last look: " + (waitingAnswer ?? "no answer") + (_settle.Unpaused > 0 ? "; unpaused " + _settle.Unpaused + " time(s) meanwhile" : "") + ")";
            if (_settle.WasPaused) GamePaused = true;
            string answer = Botcleanup.WithSettle(_settle.Answer, note, failed);
            _settle = null;
            return answer;
        }

        /// <summary>
        /// #253/#245: the party member "pick" means. <paramref name="wanted"/>: alternatives separated by '|', tried in
        /// order; each is a party index, a name (exact, then contained, case ignored) or "any". <paramref name="owned"/>:
        /// "H" only the host's characters, "C" only another player's, null any. Returns null and the index, or why not.
        /// </summary>
        string PickMember(List<Net.PartySlot> party, string wanted, string owned, out int index, Func<int, bool> avoid = null)
        {
            index = -1;
            // #427: with avoid (the main character; PC rerun round 4: a member who may not cast) every alternative is tried
            // without the avoided members first, then with them.
            for (int pass = avoid == null ? 1 : 0; pass < 2; pass++)
            {
                bool allowAvoided = pass == 1;
#if COOP_MUT
                if (Mut.On("bot_pick_main_not_avoided")) allowAvoided = true;
#endif
                Func<int, bool> fits = i => OwnedFits(OwnerOfSlot(party[i]), owned) && (allowAvoided || !avoid(i));
                foreach (string alt in wanted.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int n;
                    if (int.TryParse(alt, out n)) { if (n >= 0 && n < party.Count && fits(n)) { index = n; return null; } continue; }
                    for (int i = 0; i < party.Count && index < 0; i++) if (alt == "any" || string.Equals(party[i].Name, alt, StringComparison.OrdinalIgnoreCase)) if (fits(i)) index = i;
                    for (int i = 0; i < party.Count && index < 0; i++) if (party[i].Name != null && party[i].Name.IndexOf(alt, StringComparison.OrdinalIgnoreCase) >= 0) if (fits(i)) index = i;
                    if (index >= 0) return null;
                }
            }
            return "no party member like '" + wanted + "'" + (owned == null ? "" : " controlled by " + (owned == "H" ? "the host" : owned == "C" ? "a joined player" : owned))
                + " (party: " + string.Join(", ", party.Select(p => p.Name + "=" + RoleOf(OwnerOfSlot(p))).ToArray()) + ")";
        }

        /// <summary>"pick ... caster": the game says the member at this index may not cast spells (src/Castready.cs); answers kept in <paramref name="seen"/>.</summary>
        bool CastBlocked(int index, Dictionary<int, string> seen)
        {
            string answer;
            if (!seen.TryGetValue(index, out answer))
            {
                try { answer = _game.BotAction(new[] { "cast-blocked", index.ToString(System.Globalization.CultureInfo.InvariantCulture) }, _session); }
                catch (Exception ex) { answer = "fail: " + ex.Message; }
                seen[index] = answer ?? "";
            }
            return Castready.Blocked(answer);
        }

        /// <summary>#253: puts the values "pick" chose into a script line ({name}, {name.owner}); unknown tokens stay.</summary>
        string FillVars(string line)
        {
            _filledOutOfParty.Clear();
            if (line == null || line.IndexOf('{') < 0) return line;
            string scope = ScenarioOf(_step) + "|";   // a name holds only in the scenario that picked it
            List<string> ids = null;
            foreach (var kv in _vars)
            {
                if (!kv.Key.StartsWith(scope, StringComparison.Ordinal)) continue;
                string token = "{" + kv.Key.Substring(scope.Length) + "}", value = kv.Value, unit;
                if (line.IndexOf(token, StringComparison.Ordinal) < 0) continue;
                // the member's index now, not the one picked (a party screen puts a member taken out and back at the end)
                if (_pickUnit.TryGetValue(kv.Key, out unit))
                {
                    string name; _vars.TryGetValue(kv.Key + ".name", out name);
                    value = Pickfollow.Index(value, unit, ids ?? (ids = _session.Party.Select(p => p.UnitId).ToList()), name);
                    if (!string.IsNullOrEmpty(name) && value == name) _filledOutOfParty.Add(name);   // nightly 2026-12-15: an always give-back on a member taken out
                }
                line = line.Replace(token, value);
            }
            return line;
        }

        Net.PartySlot SlotFor(string unit)
        {
            int index;
            if (int.TryParse(unit, out index)) return index >= 0 && index < _session.Party.Count ? _session.Party[index] : null;
            return _session.Party.FirstOrDefault(s => string.Equals(s.Name, unit, StringComparison.OrdinalIgnoreCase));
        }

        static float Number(string[] w, int i, float fallback)
        {
            float v;
            return w.Length > i && float.TryParse(w[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        void Record(bool ok, string text) { Record(ok ? 0 : 1, text); }

        /// <param name="verdict">0 passed, 1 failed, 2 skipped (nothing to act on in this save).</param>
        void Record(int verdict, string text)
        {
            // #159: in a soak one rule decides what a harmless answer is ("nothing to do here now", also when the action
            // says it with "fail:"), so the run line and the soak section count the same steps the same way.
            if (verdict == 1 && _soakPlan != null && SoakStats.IsBenign(text)) verdict = 2;
            bool ok = verdict == 0;
            if (ok) _passed++; else if (verdict == 1) _failed++; else _skipped++;
            string scenario = ScenarioOf(_step);
            int[] counts;
            if (!_scenarioCounts.TryGetValue(scenario, out counts)) { counts = new int[3]; _scenarioCounts[scenario] = counts; _scenarioOrder.Add(scenario); }
            counts[verdict]++;
            if (verdict == 1 && _soakPlan == null && scenario != "main" && !_skipScenarios.ContainsKey(scenario)) { string dead = DeadEnd(text); if (dead != null) _skipScenarios[scenario] = dead + " (an earlier FAIL: " + (text.Length > 70 ? text.Substring(0, 70) + "..." : text) + ")"; }
            float[] clock;
            if (!_scenarioClock.TryGetValue(scenario, out clock)) { clock = new float[] { _clock, _clock }; _scenarioClock[scenario] = clock; }
            clock[1] = _clock;
            string line = (ok ? "PASS " : verdict == 1 ? "FAIL " : "SKIP ") + "step " + _step + " [" + scenario + ":" + (_step < _lineIndex.Count ? _lineIndex[_step] : -1) + "]: " + text;
            if (_soakPlan != null) { SoakRecord(ok, scenario, text, line, verdict == 2); Say(line); return; }   // thread "soak": counted, not listed
            _results.Add(line);
            Say(line);
        }

        // ---- #54: machine-readable scenario headers
        /// <summary>What a "# needs:" line may ask for (the game's `needs <kind> <radius>` action counts them around the party).</summary>
        public static readonly string[] NeedKinds = { "vendor", "talker", "enemy", "trap", "container", "stairs" };

        /// <summary>
        /// The items of a header line "# name: a; b, c" (the name in lower case exactly, so the prose "# Needs: ..."
        /// lines stay prose), or null when the line is not that header. Items are separated by ';' or ','.
        /// </summary>
        public static List<string> HeaderList(string line, string name)
        {
            if (line == null) return null;
            string t = line.Trim();
            if (!t.StartsWith("#", StringComparison.Ordinal)) return null;
            t = t.Substring(1).TrimStart();
            if (!t.StartsWith(name + ":", StringComparison.Ordinal)) return null;
            return t.Substring(name.Length + 1).Split(';', ',').Select(x => string.Join(" ", x.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))).Where(x => x.Length > 0).ToList();
        }

        /// <summary>The answer to a "needs" step counts as met unless the game says the save lacks it ("fail:" or "skip:" with a reason of its own).</summary>
        public static bool NeedMet(string result)
        {
            if (result == null || result.StartsWith("ok", StringComparison.Ordinal)) return true;
#if COOP_MUT
            if (Mut.On("bot_needmet_fail")) return true;
#endif
            return result.IndexOf("unknown action", StringComparison.OrdinalIgnoreCase) >= 0 || result.IndexOf("unknown bot action", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // ---- #279: the game mode at a scenario's start
        /// <summary>Modes a scenario may start in when its file has no "# mode:" line. A pause is always fine.</summary>
        public const string DefaultStartModes = "Default";
        /// <summary>Modes that stop a scenario's steps when open underneath the current one (a window, a menu, a conversation, ...).</summary>
        public static readonly string[] BlockingModes = { "FullScreenUi", "EscMode", "Dialog", "Cutscene", "CutsceneGlobalMap", "Rest", "Kingdom", "KingdomSettlement", "GameOver", "BugReport" };

        /// <summary>"GlobalMap, Default" or "GlobalMap,Default" as a list; empty: DefaultStartModes. "Pause" is always added.</summary>
        public static List<string> ModeList(string text)
        {
            var list = (string.IsNullOrEmpty(text) ? DefaultStartModes : text).Split(',', ';', ' ').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            if (!list.Contains("Pause")) list.Add("Pause");
            return list;
        }

        /// <summary>
        /// Null when a copy whose current game mode is <paramref name="current"/>, with the modes <paramref name="active"/>
        /// on its stack, may start a scenario that allows <paramref name="allowed"/>; else why not, in words.
        /// </summary>
        public static string ModeVerdict(string current, IEnumerable<string> active, IList<string> allowed)
        {
            if (!allowed.Contains(current ?? "")) return "the game is in mode " + current + ", not " + string.Join(" or ", allowed.Where(m => m != "Pause").ToArray());
            string under = (active ?? Enumerable.Empty<string>()).FirstOrDefault(m => BlockingModes.Contains(m) && !allowed.Contains(m));
#if COOP_MUT
            if (Mut.On("bot_mode_under_ignored")) return null;
#endif
            return under == null ? null : "mode " + under + " is open under the " + current;
        }

        /// <summary>
        /// The scenario's allowed start modes ("# mode: GlobalMap" in its file), as one word for the "mode-check" step.
        /// q886 (ch2-camp-rest "cannot start: ... mode GlobalMap" after ch1-thylacine-fork's "always" loaded a world-map
        /// fixture): a scenario with a "# fixture:" header loads its own save before its first step, so it may also start on
        /// the world map; a "# mode:" line still wins.
        /// </summary>
        public static string StartModesOf(IEnumerable<string> lines)
        {
            bool fixture = false;
            foreach (string line in lines)
            {
                List<string> modes = HeaderList(line, "mode");
                if (modes != null && modes.Count > 0) return string.Join(",", modes.ToArray());
                List<string> fx = HeaderList(line, "fixture");
                if (fx != null && fx.Count > 0) fixture = true;
            }
            return fixture ? DefaultStartModes + ",GlobalMap" : DefaultStartModes;
        }

        /// <summary>A "mode-check" answer that stops the scenario: "fail: ..." other than an unknown action (an older build).</summary>
        public static bool ModeRefused(string result) { return result != null && result.StartsWith("fail", StringComparison.Ordinal) && !NeedMet(result); }

        /// <summary>#279: one copy is not in a mode the scenario can start in: one FAIL that says so, the rest of the scenario skipped.</summary>
        void ModeStop(string who, string result)
        {
            string scenario = ScenarioOf(_step);
            string text = result.Substring(result.IndexOf(':') + 1).Trim();
            Record(false, "scenario " + scenario + " cannot start: the " + who + "'s copy: " + text + " (close it first: close-trade, fullscreen off, end-dialog)");
            if ((_soakPlan == null || scenario.StartsWith(CycleLabel, StringComparison.Ordinal)) && scenario != "main" && !_skipScenarios.ContainsKey(scenario)) _skipScenarios[scenario] = "the " + who + "'s copy was not in the mode this scenario starts in";
        }

        string _modeHost;
        int _modeStep = -1;
        float _modeSince;

        /// <summary>
        /// 2026-12-11 (rng-gens NOT-RUN after rest-encounter: "the host's copy was not in the mode this scenario starts in",
        /// PC run 2026-12-10-fix-threads-pairs-1): the mode check used to refuse at the first look, though the scenario before
        /// ends with a backup-load and its "wait 45" can be shorter than a load plus its arrival cutscene. A refused check is
        /// asked again every 3 s for <see cref="ModeSettleSeconds"/> before it stops the scenario. True: asked again.
        /// </summary>
        bool ModeRetryLater()
        {
            if (_modeStep != _step) { _modeStep = _step; _modeSince = _clock; }
            if (_clock - _modeSince >= ModeSettleSeconds * _slow) return false;
            _nextAt = _clock + 3f;
            return true;
        }

        /// <summary>How long a refused mode check is repeated before the scenario is skipped.</summary>
        public static float ModeSettleSeconds = 60f;

        /// <summary>A mode-check answer without its "ok: ", cut to a line's length.</summary>
        static string Short(string answer)
        {
            string t = (answer ?? "").StartsWith("ok: ", StringComparison.Ordinal) ? answer.Substring(4) : (answer ?? "");
            return t.Length > 160 ? t.Substring(0, 160) + "..." : t;
        }

        /// <summary>True for a bot action's answer "skip: &lt;reason&gt;": the save has nothing for this step to act on.</summary>
        public static bool IsSkip(string result) { return result != null && result.StartsWith("skip", StringComparison.Ordinal); }

        static string SkipReason(string result)
        {
            int colon = result.IndexOf(':');
            string why = (colon >= 0 ? result.Substring(colon + 1) : "").Trim();
            return why == "" ? "an earlier step was skipped" : why;
        }

        /// <summary>
        /// A step that was not counted as passed or failed. With a reason (a "skip:" answer) the rest of its scenario
        /// is skipped too, since those steps depend on it; not in the run's own lines ("main") and not in a soak,
        /// where the steps do not hang together.
        /// </summary>
        void RecordSkip(string text, string startsWith)
        {
            string scenario = ScenarioOf(_step);
            // PC fixture job 2026-12-15: a build recipe that skips never reached its point: a FAIL, and the rest is not run
            string asFail = _soakPlan == null ? Buildstrict.SkipAsFail(scenario, text, startsWith != null) : null;
            if (asFail != null)
            {
                if (!_skipScenarios.ContainsKey(scenario)) _skipScenarios[scenario] = Buildstrict.RestWhy(startsWith);
                Record(1, asFail);
                return;
            }
            // a soak's random steps go on after a skip; a cycle scenario's rest is skipped as in a normal run (its label is new each time)
            if (startsWith != null && (_soakPlan == null || scenario.StartsWith(CycleLabel, StringComparison.Ordinal)) && scenario != "main" && !_skipScenarios.ContainsKey(scenario)) _skipScenarios[scenario] = startsWith;
            Record(2, text);
        }

        /// <summary>
        /// Puts the players' names into a script line: {host} is the host's name, {client} the (first) other
        /// player's, as the session knows them. A name that is not known leaves its token as it is.
        /// </summary>
        public static string FillNames(string line, string host, string client)
        {
            if (line == null || line.IndexOf('{') < 0) return line;
            if (!string.IsNullOrEmpty(host)) line = line.Replace("{host}", host);
            if (!string.IsNullOrEmpty(client)) line = line.Replace("{client}", client);
            return line;
        }

        // ---------------------------------------------------------------- client

        void RunClient()
        {
            float inPhase = _clock - _phaseSince;
            if (_phase == "boot")
            {
                if (_session.Mode == SessionMode.Offline && !(_steamKind != null && _session.Rejoining) && _clock >= _nextAt)
                {
                    _nextAt = _clock + (ClientJoinNow() ? JoinEvery : 2);   // by TCP, or (Steam mode) through the lobby in steam-lobby.txt
                }
                if (_session.WithHost) { Say("joined and in the game"); Enter("serve"); }
                else if (inPhase > 900) { Say("could not join and get into the game in fifteen minutes"); Finish(false); }
                return;
            }

            if (_soakPlan != null) SoakClientTick();   // thread "soak": samples and stop checks for the host
            if (_rejoinStep != null)
            {
                if (_turnAwait)
                {
                    if (_session.Mode != SessionMode.Offline)
                    {
                        if (_clock - _turnSince > HoldLimit(600)) { Say("the host did not end the session in " + HoldLimit(600).ToString("0") + " s"); _turnAwait = false; _rejoinStep = null; Finish(false); }
                        return;
                    }
                    _turnAwait = false; _turnSeen = _session.TurnNotice; _turnKept = _session.TurnKeptPath;   // before Join clears the line
                    Say("the host ended the session: " + _turnSeen);
                    _rejoinAt = _clock + 5; _phaseSince = _clock + 65; _nextAt = _clock + 5;
                    return;
                }
                if (_clock < _rejoinAt) return;
                // (a dropped connection reconnects by itself: Rejoining; joining anew then would cut that short)
                if (_session.Mode == SessionMode.Offline && !_session.Rejoining && _clock >= _nextAt) _nextAt = _clock + (ClientJoinNow() ? JoinEvery : 2);
                if (_session.WithHost)
                {
                    string answer = "ok: left and rejoined";
                    if (_turnSeen != null) answer = (!string.IsNullOrEmpty(_turnKept) ? "ok: kept '" + Path.GetFileName(_turnKept) + "'; " : "fail: no hand-over save kept; ") + _turnSeen;   // #396
                    _turnSeen = null; _turnKept = null;
                    _session.SendBot("done|" + Mine(_rejoinStep) + "|" + answer);
                    Say("step " + _rejoinStep + ": rejoined");
                    _rejoinStep = null; _phaseSince = _clock;
                }
                else if (_clock - _rejoinAt > HoldLimit(300)) { Say("could not rejoin in " + HoldLimit(300).ToString("0") + " s"); _rejoinStep = null; Finish(false); }   // #397
                return;
            }

            if (ClientAwayTick()) return;   // Steam mode: away from the session on purpose (steam-expect-drop, steam-ask-again)

            // Tell the host we are ready until it starts giving orders.
            if (!_clientAnnounced && _clock >= _nextAt) { _nextAt = _clock + 3; _readyWelcome = _session.WelcomeCount; _session.SendBot("ready|0@" + _pid + "|" + DescribeSelf()); }   // #427: with this copy's build
            // Sweep B10: after each later Welcome (a reconnect, maybe under a new player id) say "ready" once more, so the
            // host maps this copy's letter to its new id by the copy id instead of guessing by id order.
            else if (_clientAnnounced && _session.Mode == SessionMode.Client && _session.Welcomed && _session.WelcomeCount != _readyWelcome) { _readyWelcome = _session.WelcomeCount; _session.SendBot("ready|0@" + _pid + "|" + DescribeSelf()); }

            if (_checkStep >= 0 && _clock > _checkDeadline)
            {
                _session.SendBot("state|" + Mine(_checkStep.ToString()) + "|differs|" + _lastReport + Checkwait.Note(_lastReport, _session.DigestWaitWhy) + DiffDetail(_lastReport));
                _checkStep = -1;
            }

            while (_inbox.Count > 0)
            {
                string[] p = _inbox.Dequeue().Value.Split(new[] { '|' }, 3);
                if (p.Length < 3) continue;
                _clientAnnounced = true;
                if (p[0] == "metrics") { _session.SendBot("metrics|" + Mine(p[1]) + "|" + EncodeMetrics(Counters())); continue; }
                if (p[0] == "dump") { Say("the host asks for a state dump: state-dump " + p[2] + " -> " + GameAct(new[] { "state-dump", p[2] })); continue; }
                if (p[0] == "letter")
                {
                    // Tables: the host names this copy C1, C2 or C3 ("letter|0|<copy id> <n>"); lines for other letters are not this copy's.
                    string[] lw = p[2].Split(' ');
                    int lc, ln;
                    if (lw.Length == 2 && int.TryParse(lw[0], out lc) && lc == _pid && int.TryParse(lw[1], out ln) && ln != _letter) { _letter = ln; Say("this copy is C" + ln + " in this run"); }
                    continue;
                }
                if ((p[0] == "do" || p[0] == "check") && !ForMe(ref p[2])) continue;   // a line for another joined copy of the table
                if (p[0] == "begin")
                {
                    // #190: the host's bot starts a scenario; this copy's counters start anew too. No answer is sent.
                    RestoreSwitches();   // the last scenario's switches as it found them
                    try { _game.BotAction(new[] { "fresh-counters", p[2] }, _session); } catch (Exception) { }
                    MarkHeard();   // log-seen and marker-seen look from here
                    _session.StoryFixes.Mark();   // run A: storyfix-done/print count from here
                    continue;
                }
                if (p[0] == "do" && p[2].StartsWith("soak-drop"))
                {
                    // thread "soak": the connection closes as a network failure would; the session reconnects by itself
                    bool dropped = _session.DropConnectionForTest();
                    Say("step " + p[1] + ": dropping the connection (" + (dropped ? "closed" : "nothing to close") + "); waiting to be back");
                    _rejoinStep = p[1]; _rejoinAt = _clock + 1; _phaseSince = _clock + 61; _nextAt = _clock + 30;
                    return;
                }
                if (p[0] == "do" && p[2].StartsWith("turn-await"))
                {
                    // #396: the host ends the session with a hand-over; wait for that end, then rejoin and answer
                    Say("step " + p[1] + ": waiting for the host's hand-over and the end of the session");
                    _turnAwait = true; _turnSince = _clock; _turnSeen = null; _turnKept = null;
                    _rejoinStep = p[1]; _rejoinAt = _clock; _phaseSince = _clock + 600;
                    return;
                }
                if (p[0] == "do" && Hostfreeze.IsRejoinStep(p[2]))   // q940g001: not rejoinhold-*
                {
                    // Leave and come back: the answer is sent once this copy is joined and in the game again.
                    float pause = Number(p[2].Split(' '), 1, 5);
                    Say("step " + p[1] + ": leaving for " + pause + " s, then rejoining");
                    _session.Stop();
                    _rejoinStep = p[1]; _rejoinAt = _clock + pause; _phaseSince = _clock + pause + 60;   // keeps the 'session ended' check quiet meanwhile
                    return;
                }
                if (p[0] == "do")
                {
                    string result;
                    try { string[] words = p[2].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); RememberSwitches(words); result = PhaseAction(words, _session) ?? SoakAction(words) ?? SteamAction(words) ?? GameAct(words); }
                    catch (Exception ex) { result = "fail: " + ex.Message; }
                    Say("step " + p[1] + ": " + p[2] + " -> " + result);
                    _session.SendBot("done|" + Mine(p[1]) + "|" + result);
                }
                else if (p[0] == "check")
                {
                    int n; float limit;
                    int.TryParse(p[1], out n);
                    float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out limit);
                    _checkStep = n; _checkDeadline = _clock + limit; _lastReport = Checkwait.NoCheck;
                }
                else if (p[0] == "end")
                {
                    // The end of an earlier run can still be on its way when this copy has already started the next
                    // one (it saw the new run.txt first): that is not this run's end.
                    if (!p[2].StartsWith("run " + _runId + " ", StringComparison.Ordinal)) { Say("ignored the end of another run: " + p[2]); continue; }
                    Say("the host finished the run: " + p[2]); Finish(true);
                }
            }
            if (_session.Mode == SessionMode.Offline && inPhase > 5)
            {
                // A soak that put a simulated network in: the host's copy leaves its old session once it sees the run
                // (SoakRestartSession). If this copy had joined that old session again meanwhile, join the new one.
                if (_soakWrapped && !_clientAnnounced && !_session.Rejoining) { Say("the host's session ended before the run began there; joining again"); Enter("boot"); _nextAt = _clock + 3; return; }
                // A dropped connection reconnects by itself (Rejoining): wait for it instead of ending the run (PC run
                // 2026-12-07: the session came back on its own two seconds later, but the bot had stopped).
                if (_session.Rejoining && (_lostSince < 0 || _clock - _lostSince < HoldLimit(300)))
                {
                    if (_lostSince < 0) { _lostSince = _clock; Say("lost the host; waiting up to " + HoldLimit(300).ToString("0") + " s for the automatic reconnect"); }
                    return;
                }
                Say(_lostSince >= 0 ? Hostfreeze.LostHostEnd(_clock - _lostSince, HoldLimit(300), _session.Rejoining, _session.LeaveNotice) : "the session ended"); Finish(false);
            }
            else if (_lostSince >= 0 && _session.Mode == SessionMode.Client && _session.Welcomed) { Say("back with the host after " + (_clock - _lostSince).ToString("0") + " s (automatic reconnect); going on"); _lostSince = -1; }
        }

        /// <summary>
        /// Bot action "phase [expected]" (thread "phases"), on either copy. Without a name: "ok:" and the phases. With one:
        /// a client passes when its own phase is that; the host when every player as it sees them is (Hosting and
        /// HostLoading are checked against the host itself). Null for any other action.
        /// </summary>
        /// <summary>Switch "rejoinhold" (src/Rejoinhold.cs), test bot verbs (both copies): "rejoinhold [state]", "rejoinhold-mark", "rejoinhold-expect resumed|noload|holding|pauses N|noholds".
        /// Null when the words are not one of these.</summary>
        public static string RejoinHoldAction(string[] w, Session session)
        {
            if (w == null || w.Length == 0 || session == null) return null;
            switch (w[0])
            {
                case "rejoinhold":
                    return "ok: " + session.RejoinHoldReport;
                case "rejoinhold-mark":
                    session.RejoinHoldMark();
                    return "ok: marked (" + session.RejoinHoldReport + ")";
                case "rejoinhold-expect":
                {
                    if (w.Length < 2) return "fail: rejoinhold-expect needs resumed, noload, holding, noholds or pauses N";
                    string state = session.RejoinHoldReport;
                    bool ok;
                    switch (w[1])
                    {
                        case "resumed": ok = session.RejoinHoldsResumedSinceMark > 0; break;
                        case "noload": ok = session.SavesLoadedSinceMark == 0; break;
                        case "holding": ok = session.RejoinHolding; break;
                        case "noholds": ok = session.RejoinHoldsSinceMark == 0; break;
                        case "pauses":
                        {
                            int n;
                            if (w.Length < 3 || !int.TryParse(w[2], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n)) return "fail: rejoinhold-expect pauses needs a number";
                            ok = session.DropPausesSinceMark >= n;
                            break;
                        }
                        default: return "fail: unknown rejoinhold-expect '" + w[1] + "'";
                    }
                    return (ok ? "ok: " : "fail: ") + w[1] + " (" + state + ")";
                }
                case "stall":
                {
                    // The host's own short stall: this copy's main thread does nothing for N seconds (max 120), as a
                    // long frame, a slow save or a hitch would. Only the test bot calls it.
                    double s;
                    if (w.Length < 2 || !double.TryParse(w[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out s) || s <= 0 || s > 120) return "fail: stall needs seconds (0-120)";
                    session.BotStall(s);
                    return "ok: stalled " + s.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " s";
                }
            }
            return null;
        }

        public static string PhaseAction(string[] w, Session session)
        {
            { string feature = FeatureAction(w, session); if (feature != null) return feature; }   // thread "switches"
            { string parts = SavePartsAction(w, session); if (parts != null) return parts; }   // #25
            if (w != null && w.Length > 0 && w[0] == "decisions")
            {
                // #433: the host decision channel's counters. "decisions <domain> noskip" (review 2026-12-08): fails when an
                // item of that domain went as a skip (host: Skipped; joined copy: HostSkipped).
                // Audit 2026-12-08: "min <n>" fails unless at least n items of the domain went (host: Sent) or came and were
                // used (joined copy: Used), so a scenario whose rolls never reached the channel cannot pass on 0 = 0;
                // "noown" fails when the joined copy rolled any of its own (the host's result was not there).
                string report = session.DecisionsReport(w.Length > 1 ? w[1] : null);
                bool host = session.Mode == SessionMode.Host;
                DecisionCounters dc = w.Length > 1 ? (host ? session.DecideHost.Counters(w[1]) : session.DecideStore.Counters(w[1])) : null;
                for (int i = 2; i < w.Length; i++)
                {
                    if (w[i] == "noskip")
                    {
                        int skips = host ? dc.Skipped : dc.HostSkipped;
                        if (skips > 0) return "fail: " + skips + " " + w[1] + " item(s) went as skips (" + report + ")";
                    }
                    else if (w[i] == "noown")
                    {
                        if (!host && dc.Own > 0) return "fail: this copy rolled " + dc.Own + " " + w[1] + " item(s) itself (" + report + ")";
                    }
                    else if (w[i] == "min" && i + 1 < w.Length)
                    {
                        int least;
                        if (!int.TryParse(w[++i], out least)) return "fail: decisions <domain> [noskip] [noown] [min <n>]";
                        int went = host ? dc.Sent : dc.Used;
                        if (went < least) return "fail: only " + went + " " + w[1] + " item(s) " + (host ? "sent" : "used") + ", wanted at least " + least + " (" + report + ")";
                    }
                    else return "fail: decisions <domain> [noskip] [noown] [min <n>] (not '" + w[i] + "')";
                }
                return "ok: " + report;
            }
            { string turn = TurnAction(w, session); if (turn != null) return turn; }   // #396
            { string sw = BotSwitches.Action(w, session); if (sw != null) return sw; }   // diskroom, requestwait, partymemory (src/Botswitches.cs)
            { string rh = RejoinHoldAction(w, session); if (rh != null) return rh; }   // switch "rejoinhold" (src/Rejoinhold.cs)
            if (w == null || w.Length == 0 || w[0] != "phase") return null;
            string summary = session.PhaseSummary();
            if (w.Length < 2) return "ok: " + summary;
            SessionPhase want;
            if (!PhaseRules.TryParse(w[1], out want)) return "fail: unknown phase '" + w[1] + "'";
            bool ok;
            if (session.Mode == SessionMode.Host && want != SessionPhase.Hosting && want != SessionPhase.HostLoading)
            {
                var players = session.PlayerPhases;
                ok = players.Count > 0 && players.Values.All(p => p == want);
            }
            else ok = session.Phase == want;
            return (ok ? "ok: " : "fail: expected " + want + "; ") + summary;
        }

        /// <summary>
        /// Bot actions of #396 (taking turns at hosting), on either copy: "turn-check" (a kept hand-over save and who
        /// controls whom for this campaign are on this copy), "turn-load" (host: load the newest kept save),
        /// "turn-owners" (host: every joined player controls what their stored line names). "H turn-end" is handled
        /// by the host's steps themselves. Null for any other action.
        /// </summary>
        public static string TurnAction(string[] w, Session session)
        {
            if (w == null || w.Length == 0) return null;
            if (w[0] == "turn-check") return session.TurnCheckReport();
            if (w[0] == "turn-load") return session.TurnLoadKept();
            if (w[0] == "turn-owners") return session.TurnOwnersCheck();
            if (w[0] == "turn-end") return "fail: turn-end is a host step of its own: write 'H turn-end'";   // handled in HostSteps
            return null;
        }

        /// <summary>
        /// Review 2026-12-08: a "feature" step remembers the switch as it was before the scenario first changed it (every
        /// switch for "feature all|safe"). The switches are written to switches.txt on every change, so a scenario that ended
        /// with "always ... feature x off" left a switch that is on by default off for every later scenario, run and game
        /// start on that test copy. Each copy puts them back itself before the next scenario named in run.txt and at the
        /// end of the run (RestoreSwitches); scenarios pulled in by "include" share one scenario's switches.
        /// </summary>
        void RememberSwitches(string[] w) { _switchesBefore.Remember(w); }   // nightly 2026-12-13: every switch, "#~" default lines too

        /// <summary>Puts back every switch a scenario changed (see RememberSwitches), one log line each; then forgets them.</summary>
        void RestoreSwitches()
        {
            List<string> back = _switchesBefore.Restore((name, on) => _session.SetFeature(name, on, "test bot: back as the scenario found it"));
            if (back.Count > 0) Say("switches put back as the scenario found them: " + string.Join(", ", back.ToArray()));
        }

        /// <summary>
        /// Bot actions of thread "switches", on either copy, in or out of a game:
        ///   features                         every switch as name=on|off
        ///   feature &lt;name|all|safe&gt; on|off   switch one (or all; "feature safe on" is safe mode) on this copy
        ///   feature-expect &lt;name&gt; on|off      fails unless the switch is so
        /// Null for any other action.
        /// </summary>
        public static string FeatureAction(string[] w, Session session)
        {
            if (w == null || w.Length == 0) return null;
            if (w[0] == "features") return "ok: " + FeatureSwitches.Summary() + "; " + FeatureSwitches.List();
            if (w[0] != "feature" && w[0] != "feature-expect") return null;
            if (w.Length < 3 || (w[2] != "on" && w[2] != "off")) return "fail: " + w[0] + " <name> on|off (names: " + string.Join(", ", FeatureSwitches.All.Select(f => f.Name).ToArray()) + ")";
            bool on = w[2] == "on";
            if (w[0] == "feature-expect")
            {
                FeatureInfo f = FeatureSwitches.Find(w[1]);
                if (f == null) return "fail: no feature '" + w[1] + "'";
                bool now = FeatureSwitches.On(f.Name);   // as the mod acts: off when blocked for this run (hookcheck)
                return (now == on ? "ok: " : "fail: ") + "feature " + f.Name + " is " + (now ? "on" : "off") + (f.Blocked != null ? " for this run (" + f.Blocked + ")" : "");
            }
            if (w[1] == "all") return session.SetAllFeatures(on, "test bot");
            if (w[1] == "safe") return session.SetAllFeatures(!on, "test bot, safe mode " + w[2]);
            return session.SetFeature(w[1], on, "test bot");
        }

        /// <summary>
        /// Bot action "save-parts" (#25), on either copy: the host answers with the last save handoff's breakdown (size,
        /// the share unchanged since the save sent before to the same players, player/party/history/statistic/header and
        /// every area); before the first handoff, and on a joined copy, it says so. Always "ok:". Null for any other action.
        /// </summary>
        public static string SavePartsAction(string[] w, Session session)
        {
            if (w != null && w.Length > 0 && w[0] == "save-delta") return SaveDeltaAction(w, session);
            if (w == null || w.Length == 0 || w[0] != "save-parts") return null;
            if (session.Mode != SessionMode.Host) return "ok: only the host measures the saves it sends";
            return "ok: " + (session.LastSaveParts == "" ? "no save sent in this session yet" : session.LastSaveParts);
        }

        /// <summary>Bot action "save-delta [parts|whole]" (#25 step 2), on either copy: the counters of the changed-parts handoff.</summary>
        public static string SaveDeltaAction(string[] w, Session session)
        {
            if (session.Mode == SessionMode.Offline) return "skip: not in a session";
            if (!FeatureSwitches.On(FeatureSwitches.SaveParts)) return "skip: switch savedelta is off on this copy";
            string report = session.PartsReport();
            if (w.Length < 2) return "ok: " + report;
            if (w[1] == "pack-always")   // savepack, tests: a fast link (TCP on one machine) never pays for packing; this packs anyway
            {
                if (session.Mode != SessionMode.Host) return "ok: only the host decides whether to pack";
                if (w.Length < 3 || (w[2] != "on" && w[2] != "off")) return "fail: save-delta pack-always on|off";
                session.PackAlways = w[2] == "on";
                return "ok: the host packs " + (session.PackAlways ? "whatever the link's speed" : "only when it pays") + "; " + report;
            }
            if (w[1] == "packed")   // savepack: the last save went (host) or came (joined copy) packed
            {
                if (!FeatureSwitches.On(FeatureSwitches.SavePack)) return "skip: switch savepack is off on this copy";
                bool packed = session.Mode == SessionMode.Host ? session.LastPartsNote.Contains(": packed") : session.LastReceivedPacked;
                return (packed ? "ok: " : "fail: expected the last save packed; ") + report;
            }
            if (w[1] != "parts" && w[1] != "whole") return "fail: save-delta takes 'parts', 'whole', 'packed' or 'pack-always on|off', not '" + w[1] + "'";
            bool parts = session.Mode == SessionMode.Host ? session.LastPartsNote.StartsWith("parts:", StringComparison.Ordinal) : session.LastReceivedAsParts;
            if (session.Mode == SessionMode.Host && session.LastPartsNote == "") return "fail: no save sent with the switch on yet; " + report;
            if (session.Mode != SessionMode.Host && session.PartsRebuilt + session.PartsRebuildMisses == 0 && w[1] == "parts") return "fail: no save came as parts yet; " + report;
            return (parts == (w[1] == "parts") ? "ok: " : "fail: expected the last save " + w[1] + "; ") + report;
        }

        // ---------------------------------------------------------------- settle (speed, 2026-12-09)

        /// <summary>The load verb of the host step just before script line <paramref name="i"/> ("H backup-load x",
        /// "always H fixture-load y"), or null when that step loads nothing or the wait is not right after it.</summary>
        string LoadStepBefore(int i)
        {
            if (i <= 0 || i > _script.Count || File.Exists(Path.Combine(_folder, FullWaitsFile))) return null;
            string[] p = _script[i - 1].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length > 0 && p[0] == "always") p = p.Skip(1).ToArray();
            return p.Length > 1 && p[0] == "H" && SettleAfter.Contains(p[1]) ? p[1] : null;
        }

        /// <summary>True once a wait after a load may end: see QuickSettle. Says once how long the wait took.</summary>
        bool SettledEarly()
        {
            if (_settleCap <= 0) return false;
            bool quiet = _game.InGame && !_session.HandoffPending && !_session.AnyPlayerBusyLoading && _session.PlayerCount >= 2
                && _session.PlayerPhases.Count >= _session.PlayerCount - 1 && _session.PlayerPhases.Values.All(ph => ph == SessionPhase.InStep);
            if (!quiet) { _settleQuiet = -1; return false; }
            if (_settleQuiet < 0) _settleQuiet = _clock;
            if (_clock - _settleFrom < SettleMinSeconds || _clock - _settleQuiet < SettleQuietSeconds) return false;
            Say("wait " + _settleCap.ToString("0") + " after " + _settleAfter + " ended after " + (_clock - _settleFrom).ToString("0") + " s: every copy is back in step");
            _settleCap = 0; _nextAt = _clock;
            return true;
        }

        // ---------------------------------------------------------------- end

        void Finish(bool completed)
        {
            RestoreSwitches();
            if (_settle != null) { if (_settle.WasPaused) GamePaused = true; _settle = null; _stepHeld = false; }   // #450: a run ended during a cleanup's wait leaves the pause as it found it
            string summary = "run " + _runId + (completed ? " finished" : " stopped early") + ": " + _passed + " passed, " + _failed + " failed" + (_skipped > 0 ? ", " + _skipped + " skipped" : "");
            bool soakRun = _soakPlan != null;   // thread "soak": its own result file
            if (_role == Role.Host)
            {
                _session.SendBot("end|0|" + summary);
                List<string> metrics = new List<string>();
                try { metrics = MetricsLines(); } catch (Exception ex) { metrics.Add("METRICS failed: " + ex.Message); }
                foreach (string m in metrics) Say(m);
                bool scenarios = _scenarioOrder.Count > 1 || _lineScenario.Any(s => s != "main");
                var heads = scenarios ? _scenarioOrder.Select(n => "SCENARIO " + n + ": " + _scenarioCounts[n][0] + " passed, " + _scenarioCounts[n][1] + " failed"
                    + (_scenarioCounts[n][2] > 0 ? ", " + _scenarioCounts[n][2] + " skipped" + (_skipScenarios.ContainsKey(n) ? " (" + _skipScenarios[n] + ")" : "") : "")
                    + NotTestedSuffix(_scenarioCounts[n][0], _scenarioCounts[n][1], _wrappers.Contains(n))) : Enumerable.Empty<string>();
                // Audit 2026-12-08: a scenario that recorded no step at all (a file of comments only) used to leave no line,
                // and one whose steps were all skipped read like a quiet pass. Both are listed by name.
                if (scenarios) heads = heads.Concat(NotTestedLines(_lineScenario.Where(n => n != "main" && !_wrappers.Contains(n)).Distinct(), _scenarioCounts)).ToList();
                // Seconds from a scenario's first answer to its last (waits and retries included), so slow scenarios show in the result file.
                if (scenarios) heads = heads.Concat(_scenarioOrder.Where(n => _scenarioClock.ContainsKey(n)).Select(n => "SCENARIOTIME " + n + ": " + (int)Math.Round(_scenarioClock[n][1] - _scenarioClock[n][0]) + " s")).ToList();
                try
                {
                    Directory.CreateDirectory(_folder);
                    if (soakRun) SoakWriteResult(completed, summary, metrics);
                    else File.WriteAllLines(Path.Combine(_folder, "result-" + _runId + ".txt"), LogScrub.CleanLines(new[] { summary + Botcleanup.VersionLine(_hostCopy ?? Botcleanup.Parse(DescribeSelf()), _clientCopy) }.Concat(TableLines()).Concat(heads).Concat(_results).Concat(metrics)));   // #325: no player names; #427: both builds
                }
                catch (Exception ex) { _game.Log("BOT could not write the result file: " + ex.Message); }
            }
            if (soakRun) SoakEnd();
            Say(summary);
            try { File.WriteAllText(Path.Combine(_folder, "done-" + _runId + "-" + _pid + ".txt"), LogScrub.Clean(summary)); } catch (Exception) { }
            _runId = null; _role = Role.None; _phase = ""; _markScenario = null; _finishing = false; _away = null;
            if (soakRun) SoakClear();
        }

        /// <summary>
        /// Thread "hostfreeze" (src/Hostfreeze.cs): called on the stall watch's thread when this copy's game finished no
        /// frame for Hostfreeze.ResultSeconds. The main thread is stuck, so the run can never end by itself and the runner
        /// would see only "no result file" and blame the chunk's first scenario. Host only, once per run, not in a soak;
        /// the main thread is not running, so reading the run's lists here does not race it. If the game wakes up later,
        /// the run goes on and its own Finish writes the file again. True when the file was written.
        /// </summary>
        public bool WriteFrozenResult(string why)
        {
            string run = _runId;
            if (run == null || _role != Role.Host || _soakPlan != null || _frozenWritten == run) return false;
            _frozenWritten = run;
            try
            {
                var scenarios = _scenarioOrder.ToArray().Where(n => _scenarioCounts.ContainsKey(n)).Select(n => new KeyValuePair<string, int[]>(n, _scenarioCounts[n])).ToList();
                List<string> lines = Hostfreeze.FrozenResult(run, _passed, _failed, _skipped, _step, ScenarioOf(_step), why, scenarios, _results.ToArray());
                Directory.CreateDirectory(_folder);
                File.WriteAllLines(Path.Combine(_folder, "result-" + run + ".txt"), LogScrub.CleanLines(lines));
                return true;
            }
            catch (Exception) { return false; }
        }

        // ---------------------------------------------------------------- scenarios

        static bool IsScenarioList(string line) { return line.StartsWith("scenarios:", StringComparison.OrdinalIgnoreCase); }

        /// <summary>The run's id: the first line, or for a run.txt that starts with "scenarios:" one made from the file's time.</summary>
        /// <summary>The run.txt lines with a leading "soak-..." run id dropped when the soak line follows it. The PC queue's soak
        /// job (tools/pcqueue, tablerun.ps1) writes its own id first so it can wait for result-&lt;id&gt;.txt; before 2026-12-14 the
        /// bot refused that (SoakNotFirst) and the 4-hour soak ended after 2 minutes. Any other id before a soak line is still refused.</summary>
        public static string[] SoakIdLines(string[] lines)
        {
            if (lines.Length > 1 && lines[0].StartsWith("soak-", StringComparison.Ordinal) && lines[0].IndexOf(' ') < 0 && SoakPlan.IsSoakLine(lines[1]))
                return lines.Skip(1).ToArray();
            return lines;
        }

        static string RunIdOf(string[] lines, DateTime written)
        {
            if (lines.Length == 0) return null;
            if (SoakIdLines(lines) != lines) return lines[0];   // "soak-<id>" + soak line: the given id
            if (SoakPlan.IsSoakLine(lines[0])) return "soak-" + written.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);   // thread "soak"
            return IsScenarioList(lines[0]) ? "scenarios-" + written.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) : lines[0];
        }

        List<string> ScenarioFolders()
        {
            return new List<string> { Path.Combine(_folder, "scenarios"), Path.Combine(_modFolder, "scenarios") };
        }

        /// <summary>
        /// The run A deploy gap (0.9.4): scenario files were copied to the test copies by hand, so five were missing and
        /// any copy could be older than the build. tools/build-mcs.sh now builds every tests/scenarios/*.txt into the DLL
        /// (resource "KingmakerCoop.scenarios.&lt;name&gt;.txt"). The built-in file wins; a file in a scenarios folder is
        /// used only for a name the DLL does not carry (a scenario tried out locally: give it a new name). A folder copy
        /// that differs from the built-in one is logged once and not used.
        /// </summary>
        public static Func<string, string[]> BuiltInScenario = ReadBuiltInScenario;

        public const string SoakNotFirst = "a soak line must be the first line of run.txt, with no run id before it: the soak's id is made from the file's time";

        public const string ScenarioResourcePrefix = "KingmakerCoop.scenarios.";

        static string[] ReadBuiltInScenario(string name)
        {
            try
            {
                using (Stream s = typeof(TestBot).Assembly.GetManifestResourceStream(ScenarioResourcePrefix + name + ".txt"))
                {
                    if (s == null) return null;
                    using (var r = new StreamReader(s)) return SplitLines(r.ReadToEnd());
                }
            }
            catch (Exception) { return null; }
        }

        internal static string[] SplitLines(string text)
        {
            string[] lines = (text ?? "").Replace("\r\n", "\n").Split('\n');
            return lines.Length > 0 && lines[lines.Length - 1].Length == 0 ? lines.Take(lines.Length - 1).ToArray() : lines;
        }

        readonly HashSet<string> _scenarioCopyNoted = new HashSet<string>();

        /// <summary>A scenario's lines: the one built into the DLL, else the first folder copy; null if neither exists.</summary>
        string[] ScenarioText(string name)
        {
            string[] builtIn = null;
            try { builtIn = BuiltInScenario != null ? BuiltInScenario(name) : null; } catch (Exception) { }
            string file = ScenarioFolders().Select(f => Path.Combine(f, name + ".txt")).FirstOrDefault(File.Exists);
            string[] copy = null;
            if (file != null) try { copy = File.ReadAllLines(file); } catch (Exception) { }
            bool differs;
            string[] text = PickScenario(builtIn, copy, out differs);
            if (differs && _scenarioCopyNoted.Add(name))
                _game.Log("BOT scenario " + name + ": the copy in " + Path.GetDirectoryName(file) + " differs from the one built into the mod; the built-in one runs");
            return text;
        }

        /// <summary>
        /// "answer seek &lt;what&gt;": the answer whose way to &lt;what&gt; is shortest (distances per answer, int.MaxValue for
        /// none), the first of equals; -1 when no answer leads there. Run A on 0.9.4 (dialog-check-decide): with no way to a
        /// check the game part still chose answer 0, which here opened the trade window and ended the conversation.
        /// </summary>
        public static int SeekPick(IList<int> distances)
        {
            int best = int.MaxValue, pick = -1;
            for (int n = 0; distances != null && n < distances.Count; n++)
                if (distances[n] < best) { best = distances[n]; pick = n; }
            return pick;
        }

        /// <summary>
        /// Run C (2026-12-07): "items.state: host=3:.. here=4:.." said only that the item states differed. When a state
        /// check fails on a key that has a detail action, the client's answer carries that action's answer too.
        /// </summary>
        public static readonly KeyValuePair<string, string>[] DiffDetails = { new KeyValuePair<string, string>("items.state:", "itemstate-diff") };

        string DiffDetail(string report) { return DiffDetail(report, w => _game.BotAction(w, _session)); }

        /// <summary>The detail to add to a failed state check's answer ("" when no key of DiffDetails is in it).</summary>
        public static string DiffDetail(string report, Func<string[], string> act)
        {
            if (string.IsNullOrEmpty(report)) return "";
            var parts = new List<string>();
            foreach (var d in DiffDetails)
            {
                if (report.IndexOf(d.Key, StringComparison.Ordinal) < 0) continue;
                string answer;
                try { answer = act(new[] { d.Value }); } catch (Exception ex) { answer = "fail: " + ex.Message; }
                if (!string.IsNullOrEmpty(answer)) parts.Add(d.Value + ": " + answer);
            }
            return parts.Count == 0 ? "" : " [" + string.Join("; ", parts.ToArray()) + "]";
        }

        /// <summary>The built-in lines win; a folder copy is used only when nothing is built in. differs: a folder copy
        /// exists beside a built-in one and is not the same text (trailing spaces and line ends ignored).</summary>
        public static string[] PickScenario(string[] builtIn, string[] copy, out bool differs)
        {
            differs = builtIn != null && copy != null
                && !builtIn.Select(l => l.TrimEnd()).SequenceEqual(SplitLines(string.Join("\n", copy)).Select(l => l.TrimEnd()));
            return builtIn ?? copy;
        }

        /// <summary>The script lines of the scenario the given step belongs to.</summary>
        IEnumerable<string> ScenarioLines(int step)
        {
            string name = ScenarioOf(step);
            for (int i = 0; i < _script.Count && i < _lineScenario.Count; i++) if (_lineScenario[i] == name) yield return _script[i];
        }

        string ScenarioOf(int step) { return step >= 0 && step < _lineScenario.Count ? _lineScenario[step] : _lineScenario.Count > 0 ? _lineScenario[_lineScenario.Count - 1] : "main"; }

        /// <summary>Turns run.txt's lines into the script: "include x" and "scenarios: x,y" pull in scenario files.</summary>
        void ExpandScript(IEnumerable<string> body)
        {
            _script = new List<string>(); _lineScenario = new List<string>(); _lineIndex = new List<int>();
            _fixtureCheckFailedIn = null; _fixtureCheckFailedWhy = null;
            Expand(body, "main", 0);
        }

        void Expand(IEnumerable<string> lines, string scenario, int depth)
        {
            int index = 0;
            bool resumed = true;   // false after an include: the next own line marks this scenario again
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                // #54: "# needs: vendor 40; enemy 120" in a scenario file asks the host for each before its first step
                // chapter fixtures: "# fixture: ch2-kingdom chapter 2" loads the test copy's save "Coop fixture ch2-kingdom" first (src/Fixture.cs)
                if (scenario != "main") foreach (string fx in HeaderList(line, "fixture") ?? new List<string>()) { var fsteps = Fixture.Steps(fx); if (fsteps.Count == 0) Add("missing-fixture " + fx, scenario, 0); foreach (string st in fsteps) Add(st, scenario, -1); }
                if (scenario != "main") foreach (string need in HeaderList(line, "needs") ?? new List<string>()) Add("H needs " + need, scenario, -1);
                if (scenario != "main") foreach (string pl in HeaderList(line, "players") ?? new List<string>()) Add("players " + pl, scenario, -1);   // tables: "# players: 3"
                if (line.Length == 0 || line.StartsWith("#")) continue;
                List<string> names = null;
                if (IsScenarioList(line)) names = line.Substring("scenarios:".Length).Split(',').Select(n => n.Trim()).Where(n => n.Length > 0).ToList();
                else if (line.StartsWith("include ")) names = new List<string> { line.Substring(8).Trim() };
                if (names != null)
                {
                    foreach (string name in names) Include(name, depth);
                    resumed = false;
                    continue;
                }
                if (!resumed) { Add("scenario " + scenario, scenario, -1); resumed = true; }
                Add(line, scenario, index++);
            }
        }

        void Include(string name, int depth)
        {
            if (_script.Count > 0) Add("wait " + ScenarioSettleSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture), _lineScenario[_lineScenario.Count - 1], -1);
            Add("scenario " + name, name, -1);
            if (depth == 0) Add("fresh-counters " + name, name, -1);   // #190: scenarios named in run.txt do not inherit counters
            string[] text = name.IndexOfAny(new[] { '/', '\\' }) >= 0 || depth > 3 ? null : ScenarioText(name);
            if (text == null) { Add("missing-scenario " + name, name, 0); return; }
            if (depth == 0) Add("mode-check " + name + " " + StartModesOf(text), name, -1);   // #279: both copies in the mode the scenario starts in
            int from = _lineScenario.Count;
            Expand(text, name, depth + 1);
            for (int i = from; i < _lineScenario.Count; i++) if (_lineScenario[i] != name) { _wrappers.Add(name); break; }   // it includes others
        }

        void Add(string line, string scenario, int index) { _script.Add(line); _lineScenario.Add(scenario); _lineIndex.Add(index); }

        /// <summary>
        /// A joined copy's message to the host bot, split at its '|'s: "done|step|result" keeps the whole result in [2],
        /// '|'s inside it included (q886 objects-same: "out 0 | state ..." came back as "out 0  state ..." because the
        /// fourth piece was joined back with a space); other kinds ("state|step|ok|report", "ready|...") split into at
        /// most four pieces as before.
        /// </summary>
        public static string[] SplitReply(string text)
        {
            string[] p = (text ?? "").Split(new[] { '|' }, 4);
            if (p.Length == 4 && p[0] == "done") return new[] { p[0], p[1], p[2] + "|" + p[3] };
            return p;
        }

        /// <summary>
        /// The <paramref name="count"/> words after the word <paramref name="word"/> in a result, or null. The result's
        /// words lose a ';', ',' or ':' at their ends, and so does <paramref name="word"/>: "expect-same ok:" reads the
        /// word after "ok:" (#427/#429: it compared "ok:" with "ok" and never matched).
        /// </summary>
        /// <summary>
        /// The start of "dialog-state"'s answer when no conversation is open here (the game part adds the mode and
        /// counters). It carries "cue none" as two words, so "expect-same cue" passes when every copy has none (they agree
        /// the conversation is over) and fails when one copy still has a cue. q886 rerun 2026-12-09: the words were
        /// "(cue none", which WordsAfter does not read as "cue", so two closed copies failed on '(no 'cue')' (n-dialog,
        /// day-triggered-talk, dialog-check-chain/-decide/-twice).
        /// </summary>
        /// <summary>
        /// "pick <party index> <part of an object's name> [metres] [or-none]" is the game part's object pick (a member uses the
        /// nearest object), not the bot's "pick <name> <member>": a variable is never named by a number. Hollow-pass round
        /// 2026-12-16 (candle-puzzle, "H pick {hosts} candle" -> "pick 2 candle"): the host's line was read as a variable pick and
        /// skipped with "no party member like 'candle'"; only "C pick" lines ever reached the object pick.
        /// </summary>
        public static bool IsObjectPick(string[] w)
        {
            return w != null && w.Length >= 3 && w[0] == "pick" && w[1].Length > 0 && w[1].All(char.IsDigit);
        }

        public static string NoConversationHead(bool wantedOpen)
        {
            return wantedOpen ? "fail: no conversation is open here (it ended at once or never began); cue none (mode " : "ok: no conversation; cue none (mode ";
        }

        public static string WordsAfter(string text, string word, int count)
        {
            word = (word ?? "").Trim(';', ',', ':');
            string[] t = (text ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim(';', ',', ':')).ToArray();
            for (int i = 0; i < t.Length; i++)
                if (t[i] == word) return i + 1 < t.Length ? string.Join(" ", t.Skip(i + 1).Take(Math.Max(1, count)).ToArray()) : "";
            return null;
        }

        /// <summary>Null when an expect-min line reads well, else why not.</summary>
        public static string ExpectMinUsage(string[] w)
        {
            double n;
            bool okN = w.Length > 2 && double.TryParse(w[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out n);
            int extra = w.Length - 3;
            bool orSkip = w.Length > 3 && w[w.Length - 1] == "or-skip";
            string who = w.Length > 3 && w[3] != "or-skip" ? w[3] : null;
            if (!okN || extra > 2 || (who != null && who != "H" && who != "C" && who != "both") || (extra == 2 && !orSkip) || (extra == 1 && who == null && !orSkip))
                return "expect-min <word> <n> [H|C|both] [or-skip]";
            return null;
        }

        /// <summary>True when the number right after <paramref name="word"/> in <paramref name="result"/> is at least
        /// <paramref name="least"/>. A missing result or word, or a word not followed by a number ("none", "nomark"), is
        /// below any minimum above 0. <paramref name="got"/> is what was read, for the result line.</summary>
        public static bool AtLeast(string result, string word, double least, out string got)
        {
            if (result == null) { got = "(no answer yet)"; return false; }
            string after = WordsAfter(result, word, 1);
            if (after == null) { got = "(no '" + word + "')"; return false; }
            got = after;
            double v;
            if (!double.TryParse(after, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) v = 0;
            return v >= least;
        }

        /// <summary>The end of a scenario's SCENARIO line: " -- NOT TESTED" when it passed and failed nothing, unless it only includes other scenarios (lag-heavy, lag-moderate):
        /// their steps count under the included ones, so 0 and 0 is how a wrapper looks (full suite 2026-12-09 listed both as "no steps").</summary>
        public static string NotTestedSuffix(int passed, int failed, bool wrapper)
        {
            if (passed + failed > 0) return "";
            return wrapper ? " (a wrapper: its steps count under the scenarios it includes)" : " -- NOT TESTED";
        }

        /// <summary>Lines for the result file: scenarios of the run that passed and failed no step (all skipped, or no
        /// step at all), by name. Empty when every scenario tested something.</summary>
        public static List<string> NotTestedLines(IEnumerable<string> names, Dictionary<string, int[]> counts)
        {
            var empty = new List<string>(); var none = new List<string>();
            foreach (string n in names)
            {
                int[] c;
                if (!counts.TryGetValue(n, out c)) none.Add(n);
                else if (c[0] + c[1] == 0) empty.Add(n);
            }
            var lines = new List<string>();
            foreach (string n in none) lines.Add("SCENARIO " + n + ": no steps ran -- NOT TESTED");
            if (empty.Count + none.Count > 0) lines.Add("NOT TESTED: " + string.Join(", ", empty.Concat(none).ToArray()) + " (" + (empty.Count + none.Count) + " scenario(s) passed and failed nothing: every step skipped, or none ran)");
            return lines;
        }

        // ---------------------------------------------------------------- metrics

        /// <summary>This copy's counters now: the game's (IBotGame.Metrics) and the session's.</summary>
        Dictionary<string, double> Counters()
        {
            var m = new Dictionary<string, double>();
            try { Dictionary<string, double> g = _game.Metrics(); if (g != null) foreach (var kv in g) m[kv.Key] = kv.Value; }
            catch (Exception ex) { _game.Log("BOT could not read the game's counters: " + ex.Message); }
            m["saves.loaded"] = _session.SavesLoaded;
            m["story.resyncs"] = _session.StoryResyncs;
            m["saveask.total"] = _session.SaveAsks.Total;   // #430 step 0: whole-save asks by cause
            foreach (var kv in _session.SaveAsks.Counts()) m["saveask." + kv.Key] = kv.Value;
            m["story.repairs.asked"] = _session.StoryRepairsAsked;
            m["story.repairs.applied"] = _session.StoryRepairsApplied;
            foreach (var kv in _session.StoryFixes.Metrics()) m[kv.Key] = kv.Value;   // storyfix.<key>.tried|done|fallback
            m["catchup.asked"] = _session.CatchUpsAsked;
            m["catchup.applied"] = _session.CatchUpsApplied;
            m["catchup.fallback"] = _session.CatchUpFallbacks;
            m["resync.auto"] = _session.AutoResyncs;   // thread "resyncparts"
            m["resync.targeted"] = _session.TargetedResyncs;
            m["resync.targeted.fixed"] = _session.TargetedResyncsFixed;
            m["refusals.sent"] = _session.RefusalsSent;
            m["refusals.received"] = _session.RefusalsReceived;
            m["statecheck.done"] = _session.StateChecksDone;
            m["statecheck.differing"] = _session.StateChecksDiffering;
            m["rtt_ms"] = Math.Round(_session.RoundTripSeconds * 1000);
            return m;
        }

        static string EncodeMetrics(Dictionary<string, double> m)
        {
            return string.Join(";", m.Select(kv => kv.Key + "=" + kv.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).ToArray());
        }

        static Dictionary<string, double> DecodeMetrics(string text)
        {
            var m = new Dictionary<string, double>();
            foreach (string part in (text ?? "").Split(';'))
            {
                int eq = part.IndexOf('=');
                double v;
                if (eq > 0 && double.TryParse(part.Substring(eq + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) m[part.Substring(0, eq)] = v;
            }
            return m;
        }

        /// <summary>Host: note the counters now and ask the client for its own; <paramref name="scenario"/> runs from here (null = the end).</summary>
        void BeginMark(string scenario)
        {
            DumpIfFailed(_marks.Count > 0 ? _marks[_marks.Count - 1].Scenario : null);
            _markScenario = scenario ?? "(end)";
            _markId++;
            _markDeadline = _clock + MetricsAnswerSeconds;
            _resultsAtMark = _results.Count;
            _marks.Add(new Mark { Scenario = _markScenario, Clock = _clock, Host = Counters() });
            if (_session.PlayerCount >= 2) _session.SendBot("metrics|" + _markId + "|");
            else _markDeadline = _clock;
        }

        /// <summary>
        /// Host, at a scenario's end (thread "savemodel"): when it failed, every copy writes its state as save files
        /// ("state-dump", GameBridge.StateHash.cs) under the same tag, so tools/savemodel can run the mod's statehash code
        /// on both in the cloud. Each copy at most once per scenario; the game answers "skip" when it is not in a game.
        /// </summary>
        void DumpIfFailed(string scenario)
        {
            int[] counts;
            if (scenario == null || scenario == "(end)" || !_scenarioCounts.TryGetValue(scenario, out counts) || counts[1] == 0) return;
            string tag = StateDumpTag(_runId, scenario);
            Say("scenario " + scenario + " failed: state-dump " + tag + " -> " + GameAct(new[] { "state-dump", tag }));
            if (_session.PlayerCount >= 2) _session.SendBot("dump|0|" + tag);
        }

        /// <summary>The folder tag of a scenario's state dumps: run and scenario, letters, digits and '-' only.</summary>
        public static string StateDumpTag(string runId, string scenario)
        {
            string t = (runId ?? "run") + "-" + (scenario ?? "");
            return new string(t.Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray());
        }

        void PollMark()
        {
            while (_inbox.Count > 0)
            {
                string[] p = _inbox.Dequeue().Value.Split(new[] { '|' }, 3);
                string mid; int ml;
                if (p.Length == 3 && p[0] == "metrics" && SplitStep(p[1], out mid, out ml) && ml == 1 && mid == _markId.ToString()) { _marks[_marks.Count - 1].Client = DecodeMetrics(p[2]); _markDeadline = _clock; }   // C1's counters (tables: the others are not kept)
            }
            if (_clock < _markDeadline) return;
            if (_marks[_marks.Count - 1].Client == null) Say("no counters from the client in time for the metrics");
            _markScenario = null; _nextAt = _clock + 0.5f;
            if (_finishing) Finish(true);
        }

        /// <summary>The METRICS lines: per minute of run time, for the whole run and (with scenarios) each scenario.</summary>
        List<string> MetricsLines()
        {
            var lines = new List<string>();
            if (_marks.Count == 0) return lines;
            if (_marks[_marks.Count - 1].Scenario != "(end)")
                _marks.Add(new Mark { Scenario = "(end)", Clock = _clock, Host = Counters() });   // stopped early: the client's are not known
            var all = Enumerable.Range(0, _marks.Count - 1).ToList();
            lines.Add(MetricsLine("run", "host", all, m => m.Host));
            lines.Add(MetricsLine("run", "client", all, m => m.Client));
            var names = _marks.Take(_marks.Count - 1).Select(m => m.Scenario).Distinct().ToList();
            if (names.Count > 1 || names.Any(n => n != "main"))
                foreach (string name in names)
                {
                    var segments = all.Where(i => _marks[i].Scenario == name).ToList();
                    lines.Add(MetricsLine("scenario:" + name, "host", segments, m => m.Host));
                    lines.Add(MetricsLine("scenario:" + name, "client", segments, m => m.Client));
                }
            return lines;
        }

        /// <summary>
        /// One line: the counters' rise over the given segments (mark i to mark i+1) per minute; keys ending in _ms
        /// are levels (the value at the end). A counter that went down (the session restarted) counts from zero.
        /// </summary>
        string MetricsLine(string scope, string side, List<int> segments, Func<Mark, Dictionary<string, double>> pick)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            double seconds = 0;
            var sum = new SortedDictionary<string, double>(StringComparer.Ordinal);
            var level = new SortedDictionary<string, double>(StringComparer.Ordinal);
            int missing = 0;
            foreach (int i in segments)
            {
                Dictionary<string, double> a = pick(_marks[i]), b = pick(_marks[i + 1]);
                if (a == null || b == null) { missing++; continue; }
                seconds += _marks[i + 1].Clock - _marks[i].Clock;
                foreach (var kv in b)
                {
                    if (kv.Key.EndsWith("_ms") || SoakReport.IsLevel(kv.Key)) { level[kv.Key] = kv.Value; continue; }
                    double before;
                    if (!a.TryGetValue(kv.Key, out before) || kv.Value < before) before = 0;
                    double total;
                    sum.TryGetValue(kv.Key, out total);
                    sum[kv.Key] = total + kv.Value - before;
                }
            }
            string head = "METRICS " + scope + " " + side;
            if (missing == segments.Count) return head + " (no counters" + (side == "client" ? " from the client" : "") + ")";
            double minutes = Math.Max(seconds / 60.0, 1.0 / 60);
            var parts = new List<string> { "minutes=" + (seconds / 60.0).ToString("0.00", inv) };
            foreach (var kv in sum) parts.Add(kv.Key + "=" + (kv.Value / minutes).ToString("0.00", inv));
            foreach (var kv in level) parts.Add(kv.Key + "=" + kv.Value.ToString("0", inv));
            if (missing > 0) parts.Add("(" + missing + " of " + segments.Count + " parts without counters)");
            return head + " " + string.Join(" ", parts.ToArray());
        }
    }
}
