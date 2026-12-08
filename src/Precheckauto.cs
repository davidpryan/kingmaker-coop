using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    /// <summary>
    /// Weak-spot sweep 2026-12-08 (switch "precheckauto"), free of game types. "Check before playing" compares what
    /// the join itself does not: game language, difficulty options, turn-based and auto-pause settings, the game's
    /// content, disk space. Playtesters skip the button, so two copies with different languages or difficulty played on
    /// with nothing said. Now the host runs the check by itself once a newly joined player has been in step for
    /// SettleSeconds (a rejoin counts as new), at most one run per GapSeconds, and every copy in the run puts what it
    /// found to fix into its window (the notice list and the warnings that stay). The exchange itself is
    /// PrecheckExchange (src/Session.cs): the run carries "auto=1" so the other copies know it was not pressed.
    /// </summary>
    public static class PrecheckautoRules
    {
        public const string AutoKey = "auto";
        /// <summary>Why an automatic run was started (weak-spot list item 9); none: "after a join".</summary>
        public const string WhyKey = "autowhy", WhyJoin = "after a join";
        /// <summary>A player in step this long is checked (their game settled, their facts are readable).</summary>
        public const double SettleSeconds = 15;
        /// <summary>At most one automatic run in this many seconds (a second joiner within it waits for the next).</summary>
        public const double GapSeconds = 60;
        public const string NoticeKind = "precheck";

        /// <summary>Which phases count as "playing along" for the settle clock.</summary>
        public static bool Playing(SessionPhase p) { return p == SessionPhase.InStep || p == SessionPhase.StoryBusy; }

        /// <summary>
        /// The window line for a finished automatic run: "" when nothing is to fix. A copy that did not answer (still
        /// loading, an older build) is left out: the run was not asked for, so that is no news for the player.
        /// </summary>
        public static string Notice(IEnumerable<PrecheckLine> lines) { return Notice(lines, WhyJoin); }

        /// <summary>The window line, with why the run was started ("after a join", "after a setting changed", ...).</summary>
        public static string Notice(IEnumerable<PrecheckLine> lines, string why)
        {
            var fix = (lines ?? new PrecheckLine[0]).Where(l => l != null && l.Mark == PrecheckLine.Fix && !NoAnswer(l)).ToList();
            if (fix.Count == 0) return "";
            string summary = PrecheckRules.Summary(fix);
            if (summary.StartsWith("Fix: ", StringComparison.Ordinal)) summary = summary.Substring(5);
            return "Check before playing (run by itself " + (string.IsNullOrEmpty(why) ? WhyJoin : why) + ") found: " + summary + ". Details: mod window > Check before playing";
        }

        static bool NoAnswer(PrecheckLine l)
        {
            string s = l.Short ?? "";
            return s.StartsWith("no answer from ", StringComparison.Ordinal) || s.StartsWith("no reply from ", StringComparison.Ordinal);
        }
    }

    /// <summary>The host's scheduler and every copy's result handling. Tick every frame; OnFinished from the exchange.</summary>
    public sealed class PrecheckAuto
    {
        readonly Session _session;
        readonly Func<PrecheckExchange> _exchange;
        readonly Func<double> _clock;
        readonly Dictionary<int, double> _playingSince = new Dictionary<int, double>();
        readonly HashSet<int> _checked = new HashSet<int>();
        double _lastRunAt = -1e9;

        /// <summary>The game layer: false while the test bot drives this copy and has not asked for it ("precheck-auto on"),
        /// so a run that nobody scripted never takes the place of a scenario's own "precheck".</summary>
        public Func<bool> Allowed = () => true;
        /// <summary>The game's log (one line per run and per result).</summary>
        public Action<string> Log = _ => { };
        public int Runs { get; private set; }
        public string LastNotice { get; private set; } = "";
        public int Results { get; private set; }

        public PrecheckAuto(Session session, Func<PrecheckExchange> exchange, Func<double> clock)
        {
            _session = session; _exchange = exchange; _clock = clock;
        }

        double Now { get { try { return _clock(); } catch (Exception) { return 0; } } }

        public void Tick()
        {
            if (_session == null || _session.Mode != SessionMode.Host) { _playingSince.Clear(); _checked.Clear(); return; }
            double now = Now;
            var here = new HashSet<int>();
            foreach (PlayerInfo p in _session.Players.ToList())
            {
                if (p.Id == Session.HostId) continue;
                here.Add(p.Id);
                if (PrecheckautoRules.Playing(_session.PlayerPhase(p.Id))) { if (!_playingSince.ContainsKey(p.Id)) _playingSince[p.Id] = now; }
                else _playingSince.Remove(p.Id);
            }
            // A player who left is checked again when they come back (they may have changed a setting meanwhile).
            foreach (int gone in _checked.Where(id => !here.Contains(id)).ToList()) _checked.Remove(gone);
            foreach (int gone in _playingSince.Keys.Where(id => !here.Contains(id)).ToList()) _playingSince.Remove(gone);
            if (!FeatureSwitches.On(FeatureSwitches.PrecheckAuto)) return;
            bool allowed; try { allowed = Allowed == null || Allowed(); } catch (Exception) { allowed = false; }
            if (!allowed) return;
            List<int> due = _playingSince.Where(kv => !_checked.Contains(kv.Key) && now - kv.Value >= PrecheckautoRules.SettleSeconds).Select(kv => kv.Key).ToList();
            if (due.Count == 0 || now - _lastRunAt < PrecheckautoRules.GapSeconds) return;
            PrecheckExchange x = _exchange();
            if (x == null || x.Running) return;
            if (!x.StartAuto(PrecheckautoRules.WhyJoin)) return;
            foreach (int id in due) _checked.Add(id);
            // Everyone playing along takes part in the run, so they count as checked too.
            foreach (KeyValuePair<int, double> kv in _playingSince) _checked.Add(kv.Key);
            _lastRunAt = now; Runs++;
            try { Log("Co-op: running Check before playing by itself (a player joined: " + string.Join(", ", due.Select(id => _session.PlayerName(id)).ToArray()) + ")"); } catch (Exception) { }
        }

        /// <summary>Every copy, from the exchange's Finished: an automatic run's problems go to the window.</summary>
        public void OnFinished(PrecheckExchange x)
        {
            if (x == null || !x.Auto || _session == null) return;
            Results++;
            string line = PrecheckautoRules.Notice(x.Lines, x.AutoWhy);
            LastNotice = line;
            if (line == "") { try { Log("Co-op: Check before playing (run by itself): " + x.Summary); } catch (Exception) { } return; }
            _session.Notices.Add(PrecheckautoRules.NoticeKind, line, _session.Now);
            if (_session.Warnings.Count < 20 && !_session.Warnings.Contains(line)) _session.Warnings.Add(line);
            try { Log("Co-op: " + line); } catch (Exception) { }
        }
    }
}
