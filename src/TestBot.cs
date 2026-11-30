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
    /// Script lines:  H|C <action> [args]   |   wait <seconds>   |   expect-instep <seconds>
    /// Actions: move <unit> <dx> <dz>, attack <unit>, loot-body <unit>, loot-chest <unit>, take-all,
    ///          unequip <unit>, reequip, pause, unpause, and for the host only: assign <unit> C|H, handoff.
    ///          phase [expected]: the session's phases (thread "phases"); with a phase name it fails unless this copy
    ///          (a client) or every player as the host sees them (the host; Hosting/HostLoading: the host itself) is in it.
    /// <unit> is a party member's name or its number in the party list (0 = first).
    /// </summary>
    /// <summary>What the bot needs from the running game. Implemented by GameBridge; faked in the tests.</summary>
    public interface IBotGame
    {
        bool InGame { get; }
        bool AtMainMenu { get; }
        /// <summary>In a game that cannot be played on (for example the game-over screen).</summary>
        bool Stuck { get; }
        string LoadLatestCoopSave();
        string BotAction(string[] words, Session session);
        void Log(string text);
    }

    public class TestBot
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
        readonly string _folder, _dll;
        readonly int _pid;   // which copy of the game this is: the process id, or a stand-in given by a test
        readonly DateTime _dllStamp;
        readonly Queue<KeyValuePair<int, string>> _inbox = new Queue<KeyValuePair<int, string>>();

        float _poll, _clock;
        string _runId;
        Role _role = Role.None;
        List<string> _script;
        string _phase = "";
        int _step, _passed, _failed;
        float _phaseSince, _nextAt, _replyDeadline, _lastNudge, _lastInGame, _busySince, _quietSince, _rejoinAt;
        string _rejoinStep, _seenRun;
        float _seenRunAt;
        bool _waitingReply, _loadAsked, _clientAnnounced;
        int _checkStep = -1;
        float _checkDeadline;
        string _lastReport = "";
        readonly List<string> _results = new List<string>();

        public string Status { get; private set; }
        public bool Enabled { get; private set; }

        /// <param name="modFolder">The mod's own folder (holds the DLL and the autotest folder).</param>
        /// <param name="reload">Asks the mod manager to reload this mod; null if that is not possible.</param>
        /// <param name="copyId">For tests that run two bots in one process: tells them apart. 0 = the process id.</param>
        public TestBot(string modFolder, Action reload, Session session, IBotGame game, int copyId = 0)
        {
            _reload = reload; _session = session; _game = game;
            _pid = copyId != 0 ? copyId : System.Diagnostics.Process.GetCurrentProcess().Id;
            _folder = Path.Combine(modFolder, "autotest");
            _dll = Path.Combine(modFolder, "KingmakerCoop.dll");
            try { _dllStamp = File.GetLastWriteTimeUtc(_dll); } catch (Exception) { }
            Status = "";
            session.BotMessage = (from, text) => _inbox.Enqueue(new KeyValuePair<int, string>(from, text));
            session.StateChecked = report =>
            {
                _lastReport = report;
                if (_checkStep >= 0 && report.StartsWith("State check: in step")) { session.SendBot("state|" + _checkStep + "|ok|" + report); _checkStep = -1; }
            };
        }

        void Say(string text) { _game.Log("BOT " + text); Status = text; }

        public void Tick(float dt)
        {
            _clock += dt;
            _poll += dt;
            if (_poll >= 2f)
            {
                _poll = 0;
                try
                {
                    Enabled = File.Exists(Path.Combine(_folder, "enable.txt"));
                    if (!Enabled) return;
                    if (ReloadIfDllChanged()) return;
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

        bool ReloadIfDllChanged()
        {
            if (_reload == null || !File.Exists(_dll)) return false;
            DateTime now = File.GetLastWriteTimeUtc(_dll);
            if (now == _dllStamp || (DateTime.UtcNow - now).TotalSeconds < 3) return false;
            Say("the mod's DLL changed on disk; reloading it");
            _reload();
            return true;
        }

        /// <summary>A run.txt older than this when a copy first sees it is left alone.</summary>
        public static int StaleRunMinutes = 30;

        bool NewRunWaiting()
        {
            string file = Path.Combine(_folder, "run.txt");
            if (!File.Exists(file)) return false;
            string first = File.ReadAllLines(file).Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0 && !l.StartsWith("#"));
            return first != null && first != _runId && !File.Exists(Path.Combine(_folder, "done-" + first + "-" + _pid + ".txt"));
        }

        void LookForRun()
        {
            string file = Path.Combine(_folder, "run.txt");
            if (!File.Exists(file)) return;
            string[] lines = File.ReadAllLines(file).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("#")).ToArray();
            if (lines.Length == 0) return;
            string id = lines[0];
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
            _script = (lines.Length > 1 ? lines.Skip(1) : DefaultScript.Split('\n')).ToList();
            _step = 0; _passed = 0; _failed = 0; _results.Clear(); _waitingReply = false; _loadAsked = false; _clientAnnounced = false; _checkStep = -1;

            if (_session.Mode == SessionMode.Host) _role = Role.Host;
            else if (_session.Mode == SessionMode.Client && _session.Welcomed) _role = Role.Client;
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
                if (_role == Role.Host) { try { File.WriteAllText(Path.Combine(_folder, "host.txt"), _pid.ToString()); } catch (Exception) { } }
            }
            Enter("boot");
            Say("run " + id + " started as " + _role + " (" + _script.Count + " script lines)");
        }

        void Enter(string phase) { _phase = phase; _phaseSince = _clock; _nextAt = _clock; }

        void Run()
        {
            if (_role == Role.Host) RunHost(); else RunClient();
        }

        // ---------------------------------------------------------------- host

        void RunHost()
        {
            float inPhase = _clock - _phaseSince;
            switch (_phase)
            {
                case "boot":
                    if (_game.InGame && !_game.Stuck) { Enter("host"); break; }
                    if (!_loadAsked && inPhase > 5 && (_game.AtMainMenu || _game.Stuck))
                    {
                        _loadAsked = true;
                        Say("at the main menu: " + _game.LoadLatestCoopSave());
                    }
                    if (inPhase > 300) { Say("gave up waiting to be in a game"); Finish(false); }
                    break;

                case "host":
                    if (_session.Mode == SessionMode.Offline) _session.StartHost(Net.Protocol.DefaultPort, "Host bot");
                    if (_session.Mode == SessionMode.Host) { Say("hosting; waiting for the other copy"); Enter("await-client"); }
                    else if (inPhase > 20) { Say("could not host: " + _session.Status); Finish(false); }
                    break;

                case "await-client":
                    while (_inbox.Count > 0) if (_inbox.Dequeue().Value == "ready") { Say("the client is in the game; starting the script"); _lastInGame = _clock; _busySince = _clock; _quietSince = _clock; Enter("steps"); return; }
                    if (inPhase > 600) { Say("no client became ready in ten minutes"); Finish(false); }
                    break;

                case "steps":
                    HostSteps();
                    break;
            }
        }

        void HostSteps()
        {
            if (_waitingReply)
            {
                while (_inbox.Count > 0)
                {
                    string[] p = _inbox.Dequeue().Value.Split(new[] { '|' }, 4);
                    if (p.Length >= 3 && (p[0] == "done" || p[0] == "state") && p[1] == _step.ToString())
                    {
                        bool ok = p[0] == "done" ? p[2].StartsWith("ok") : p[2] == "ok";
                        Record(ok, _script[_step] + " -> " + string.Join(" ", p.Skip(2).ToArray()));
                        _waitingReply = false; _step++; _nextAt = _clock + 0.5f;
                        return;
                    }
                }
                if (_script[_step].StartsWith("expect-instep") && _clock - _lastNudge > 2f) { _lastNudge = _clock; _session.SendDigestNow(); }
                if (_clock > _replyDeadline)
                {
                    Record(false, _script[_step] + " -> no answer from the client in time");
                    _waitingReply = false; _step++;
                }
                return;
            }

            _inbox.Clear();
            if (_game.InGame) _lastInGame = _clock;
            else if (_clock - _lastInGame > 60) { Record(false, "the host has been out of the game for a minute before step " + _step); Finish(false); return; }
            if (_clock < _nextAt) return;
            // Never act while a save is on its way to the client or being loaded there: the step would hit a loading screen.
            // The players' phases also cover a player still loading after the host stopped waiting for their Ready
            // (a 150 s loading screen was seen) and one loading for another reason (thread "phases").
            if ((_session.HandoffPending || _session.AnyPlayerBusyLoading) && _clock - _busySince < 240) { _quietSince = _clock; return; }
            if (_clock - _quietSince < 3) return;
            _busySince = _clock;
            if (_step >= _script.Count) { Finish(true); return; }
            if (_session.PlayerCount < 2) { Record(false, "the client left before step " + _step); Finish(false); return; }

            string line = _script[_step];
            string[] w = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (w[0] == "wait")
            {
                _nextAt = _clock + Number(w, 1, 3);
                _step++;
            }
            else if (w[0] == "expect-instep")
            {
                float limit = Number(w, 1, 20);
                _session.SendDigestNow(); _lastNudge = _clock;
                _session.SendBot("check|" + _step + "|" + limit.ToString(System.Globalization.CultureInfo.InvariantCulture));
                _waitingReply = true; _replyDeadline = _clock + limit + 10;
            }
            else if (w[0] == "C" && w.Length > 1)
            {
                _session.SendBot("do|" + _step + "|" + string.Join(" ", w.Skip(1).ToArray()));
                _waitingReply = true; _replyDeadline = _clock + (w[1] == "rejoin" ? 360 : 30);
            }
            else if (w[0] == "H" && w.Length > 1)
            {
                string result;
                try { result = HostAction(w.Skip(1).ToArray()); }
                catch (Exception ex) { result = "fail: " + ex.GetType().Name + ": " + ex.Message; _game.Log("BOT action failed: " + ex); }
                Record(result.StartsWith("ok"), line + " -> " + result);
                _step++; _nextAt = _clock + 0.5f;
            }
            else { Record(false, "cannot read script line: " + line); _step++; }
        }

        string HostAction(string[] w)
        {
            if (w[0] == "assign" && w.Length >= 3)
            {
                Net.PartySlot slot = SlotFor(w[1]);
                if (slot == null) return "fail: no party member '" + w[1] + "'";
                int owner = w[2] == "C" ? _session.Players.Where(p => p.Id != Session.HostId).Select(p => p.Id).DefaultIfEmpty(Session.HostId).First() : Session.HostId;
                _session.Assign(slot.UnitId, owner);
                return "ok: " + slot.Name + " now belongs to " + _session.PlayerName(owner);
            }
            if (w[0] == "handoff") { _session.RequestHandoff("the test asked for it"); return "ok: save requested"; }
            return PhaseAction(w, _session) ?? _game.BotAction(w, _session);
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

        void Record(bool ok, string text)
        {
            if (ok) _passed++; else _failed++;
            string line = (ok ? "PASS " : "FAIL ") + "step " + _step + ": " + text;
            _results.Add(line);
            Say(line);
        }

        // ---------------------------------------------------------------- client

        void RunClient()
        {
            float inPhase = _clock - _phaseSince;
            if (_phase == "boot")
            {
                if (_session.Mode == SessionMode.Offline && _clock >= _nextAt)
                {
                    _nextAt = _clock + 8;
                    _session.Join("127.0.0.1", Net.Protocol.DefaultPort, "Client bot");
                }
                if (_session.Mode == SessionMode.Client && _session.Welcomed && _game.InGame && !_session.AreaMismatch) { Say("joined and in the game"); Enter("serve"); }
                else if (inPhase > 900) { Say("could not join and get into the game in fifteen minutes"); Finish(false); }
                return;
            }

            if (_rejoinStep != null)
            {
                if (_clock < _rejoinAt) return;
                if (_session.Mode == SessionMode.Offline && _clock >= _nextAt) { _nextAt = _clock + 8; _session.Join("127.0.0.1", Net.Protocol.DefaultPort, "Client bot"); }
                if (_session.Mode == SessionMode.Client && _session.Welcomed && _game.InGame && !_session.AreaMismatch)
                {
                    _session.SendBot("done|" + _rejoinStep + "|ok: left and rejoined");
                    Say("step " + _rejoinStep + ": rejoined");
                    _rejoinStep = null; _phaseSince = _clock;
                }
                else if (_clock - _rejoinAt > 300) { Say("could not rejoin in five minutes"); _rejoinStep = null; Finish(false); }
                return;
            }

            // Tell the host we are ready until it starts giving orders.
            if (!_clientAnnounced && _clock >= _nextAt) { _nextAt = _clock + 3; _session.SendBot("ready"); }

            if (_checkStep >= 0 && _clock > _checkDeadline)
            {
                _session.SendBot("state|" + _checkStep + "|differs|" + _lastReport);
                _checkStep = -1;
            }

            while (_inbox.Count > 0)
            {
                string[] p = _inbox.Dequeue().Value.Split(new[] { '|' }, 3);
                if (p.Length < 3) continue;
                _clientAnnounced = true;
                if (p[0] == "do" && p[2].StartsWith("rejoin"))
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
                    try { string[] words = p[2].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); result = PhaseAction(words, _session) ?? _game.BotAction(words, _session); }
                    catch (Exception ex) { result = "fail: " + ex.Message; }
                    Say("step " + p[1] + ": " + p[2] + " -> " + result);
                    _session.SendBot("done|" + p[1] + "|" + result);
                }
                else if (p[0] == "check")
                {
                    int n; float limit;
                    int.TryParse(p[1], out n);
                    float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out limit);
                    _checkStep = n; _checkDeadline = _clock + limit; _lastReport = "(no state check arrived)";
                }
                else if (p[0] == "end") { Say("the host finished the run: " + p[2]); Finish(true); }
            }
            if (_session.Mode == SessionMode.Offline && inPhase > 5) { Say("the session ended"); Finish(false); }
        }

        /// <summary>
        /// Bot action "phase [expected]" (thread "phases"), on either copy. Without a name: "ok:" and the phases. With one:
        /// a client passes when its own phase is that; the host when every player as it sees them is (Hosting and
        /// HostLoading are checked against the host itself). Null for any other action.
        /// </summary>
        public static string PhaseAction(string[] w, Session session)
        {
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

        // ---------------------------------------------------------------- end

        void Finish(bool completed)
        {
            string summary = "run " + _runId + (completed ? " finished" : " stopped early") + ": " + _passed + " passed, " + _failed + " failed";
            if (_role == Role.Host)
            {
                _session.SendBot("end|0|" + summary);
                try
                {
                    Directory.CreateDirectory(_folder);
                    File.WriteAllLines(Path.Combine(_folder, "result-" + _runId + ".txt"), new[] { summary }.Concat(_results).ToArray());
                }
                catch (Exception ex) { _game.Log("BOT could not write the result file: " + ex.Message); }
            }
            Say(summary);
            try { File.WriteAllText(Path.Combine(_folder, "done-" + _runId + "-" + _pid + ".txt"), summary); } catch (Exception) { }
            _runId = null; _role = Role.None; _phase = "";
        }
    }
}
