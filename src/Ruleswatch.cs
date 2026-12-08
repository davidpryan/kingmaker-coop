using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Weak-spot list 2026-12-08 item 9 (switch "ruleswatch"), free of game types. The rules settings that each
    /// computer keeps for itself (difficulty options such as damage to the party, encumbrance and dead companions stay
    /// dead; the kingdom options; turn-based mode and auto end of turn; the auto-pause options; the game language) are
    /// compared by "Check before playing", which "precheckauto" runs by itself only after a join. A player who changed
    /// one in the game's options mid-session played on with other rules than the others, and nobody was told.
    /// Now every copy watches its own settings: when they changed and then stayed the same for SteadySeconds, that copy
    /// starts the check by itself (a joined copy's run goes to the host, which asks every other copy), so what to fix
    /// shows in every window concerned. The host also runs it again every RecheckSeconds while players are with it,
    /// for anything the watch cannot see. The difficulty options also go into the state check as a report-only key
    /// (RulesKey), so a desync report shows them side by side.
    /// </summary>
    public static class RuleswatchRules
    {
        /// <summary>The state check's report-only key: the difficulty options and mode ("diff" and "diffmode" facts).</summary>
        public const string RulesKey = "info.rules";
        /// <summary>How often a copy reads its own settings.</summary>
        public const double PollSeconds = 5;
        /// <summary>A change counts once the settings stayed the same this long (a player clicking through the options).</summary>
        public const double SteadySeconds = 8;
        /// <summary>The host's run for everyone, this often while players are with it.</summary>
        public const double RecheckSeconds = 25 * 60;
        /// <summary>Why the run was started, as the notice says it ("Check before playing (run by itself &lt;why&gt;)").</summary>
        public const string WhyChanged = "after a setting changed", WhyRecheck = "on its half-hourly round";

        /// <summary>The facts the watch compares, in this order (all from the precheck's facts).</summary>
        public static readonly string[] WatchedFacts = { DifficultyRules.ValuesKey, DifficultyRules.ModeKey, "tb", "autoend", AutopauseRules.ValuesKey, "lang" };

        /// <summary>The watched facts as one text ("key=value" lines); "" when none could be read.</summary>
        public static string Print(Dictionary<string, string> facts)
        {
            if (facts == null) return "";
            var parts = new List<string>();
            bool any = false;
            foreach (string k in WatchedFacts)
            {
                string v; facts.TryGetValue(k, out v);
                if (!string.IsNullOrEmpty(v)) any = true;
                parts.Add(k + "=" + (v ?? ""));
            }
            return any ? string.Join("\n", parts.ToArray()) : "";
        }

        /// <summary>The state check's info.rules value: difficulty options and mode ("" when unread).</summary>
        public static string StateValue(Dictionary<string, string> facts)
        {
            string values = "", mode = "";
            if (facts != null) { facts.TryGetValue(DifficultyRules.ValuesKey, out values); facts.TryGetValue(DifficultyRules.ModeKey, out mode); }
            values = values ?? ""; mode = mode ?? "";
            if (values == "" && mode == "") return "";
            return (mode == "" ? "?" : mode.Replace(' ', '_')) + " " + values.Replace(' ', '_');
        }

        /// <summary>The watched facts that differ between two prints, for the log line ("lang, diff").</summary>
        public static string Changed(string before, string now)
        {
            Dictionary<string, string> a = Parse(before), b = Parse(now);
            var keys = WatchedFacts.Where(k => Get(a, k) != Get(b, k)).ToList();
            return keys.Count == 0 ? "nothing" : string.Join(", ", keys.ToArray());
        }

        static string Get(Dictionary<string, string> d, string k) { string v; return d.TryGetValue(k, out v) ? v : ""; }

        static Dictionary<string, string> Parse(string print)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string line in (print ?? "").Split('\n'))
            {
                int eq = line.IndexOf('=');
                if (eq > 0) d[line.Substring(0, eq)] = line.Substring(eq + 1);
            }
            return d;
        }
    }

    /// <summary>Every copy's watch. Tick every frame (or often); the exchange does the run.</summary>
    public sealed class RulesWatch
    {
        readonly Session _session;
        readonly Func<PrecheckExchange> _exchange;
        readonly Func<double> _clock;
        readonly Func<string> _print;
        string _baseline;          // the settings the others last saw (at the start of play or the last run)
        string _seen;              // the newest read
        double _seenSince;         // when _seen was first read
        double _lastPoll = -1e9;
        double _lastRecheck = double.NaN;

        /// <summary>The game layer: false while the test bot drives this copy and has not asked for automatic runs.</summary>
        public Func<bool> Allowed = () => true;
        public Action<string> Log = _ => { };
        /// <summary>Runs started because this copy's settings changed.</summary>
        public int ChangeRuns { get; private set; }
        /// <summary>The host's periodic runs.</summary>
        public int Rechecks { get; private set; }
        public string LastChange { get; private set; } = "";

        public RulesWatch(Session session, Func<PrecheckExchange> exchange, Func<double> clock, Func<string> print)
        {
            _session = session; _exchange = exchange; _clock = clock; _print = print;
        }

        double Now { get { try { return _clock(); } catch (Exception) { return 0; } } }

        /// <summary>True while this copy plays with others: a host with a player, a welcomed joined copy playing along.</summary>
        bool Together
        {
            get
            {
                if (_session == null) return false;
                if (_session.Mode == SessionMode.Host) return _session.PlayerCount > 1;
                return _session.Mode == SessionMode.Client && _session.Welcomed && PrecheckautoRules.Playing(_session.Phase);
            }
        }

        public void Tick()
        {
            double now = Now;
            if (!Together) { _baseline = null; _seen = null; _lastRecheck = double.NaN; return; }
            if (_session.Mode == SessionMode.Host && double.IsNaN(_lastRecheck)) _lastRecheck = now;
            if (now - _lastPoll < RuleswatchRules.PollSeconds) return;
            _lastPoll = now;
            string p;
            try { p = _print != null ? _print() ?? "" : ""; } catch (Exception) { p = ""; }
            if (p == "") return;   // not readable now (a menu, a load): keep what was known
            if (_baseline == null) { _baseline = p; _seen = p; _seenSince = now; return; }
            if (p != _seen) { _seen = p; _seenSince = now; }
            if (!FeatureSwitches.On(FeatureSwitches.RulesWatch)) { _baseline = p; return; }
            bool allowed; try { allowed = Allowed == null || Allowed(); } catch (Exception) { allowed = false; }
            if (!allowed) return;
            PrecheckExchange x = _exchange != null ? _exchange() : null;
            if (x == null || x.Running) return;
            if (_seen != _baseline && now - _seenSince >= RuleswatchRules.SteadySeconds)
            {
                string what = RuleswatchRules.Changed(_baseline, _seen);
                if (!x.StartAuto(RuleswatchRules.WhyChanged)) return;
                _baseline = _seen; ChangeRuns++; LastChange = what;
                if (_session.Mode == SessionMode.Host) _lastRecheck = now;   // that run checked everyone
                try { Log("Co-op: a rules setting changed on this copy (" + what + "): running Check before playing by itself with the others"); } catch (Exception) { }
                return;
            }
            if (_session.Mode == SessionMode.Host && now - _lastRecheck >= RuleswatchRules.RecheckSeconds)
            {
                if (!x.StartAuto(RuleswatchRules.WhyRecheck)) return;
                _lastRecheck = now; Rechecks++;
                try { Log("Co-op: running Check before playing by itself (every " + (RuleswatchRules.RecheckSeconds / 60).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " min while players are here)"); } catch (Exception) { }
            }
        }

        /// <summary>Any finished run, pressed or not, showed the others this copy's settings as they are now.</summary>
        public void OnFinished(PrecheckExchange x)
        {
            if (x == null || _baseline == null) return;
            string p;
            try { p = _print != null ? _print() ?? "" : ""; } catch (Exception) { p = ""; }
            if (p != "") { _baseline = p; _seen = p; _seenSince = Now; }
            if (_session != null && _session.Mode == SessionMode.Host) _lastRecheck = Now;
        }
    }
}
