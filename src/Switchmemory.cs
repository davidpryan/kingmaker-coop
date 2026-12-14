using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// The test bot's memory of the feature switches a scenario changed, as they were before it (TestBot.RememberSwitches and
    /// RestoreSwitches use it; review 2026-12-08, full suite 2026-12-09). Game-free.
    ///
    /// Nightly run of 2026-12-13 (chunk q70d844631015): after the "switches" scenario, time-weather-leg and toggles failed with
    /// the weather and toggles switches off on the copies ("switch off", "FightDefensivelyToggleAbility is off" on the host).
    /// Cause: the memory read the switches from FeatureSwitches.Format() and skipped every line that starts with "#". Since
    /// switches.txt schema 1, a switch at its default is written as a "#~ name=value" line, so at "feature safe on" (every
    /// switch at its default) nothing was remembered. At the next "feature all on" the switches were all off and written as
    /// plain lines, so they were remembered then, as off, and put back off before the next scenario: every switch stayed off
    /// on both copies for the rest of the chunk. Now the memory takes every switch's own value (FeatureSwitches.All and
    /// OptIn), whatever the file's text looks like.
    /// </summary>
    public sealed class SwitchMemory
    {
        readonly Dictionary<string, bool> _before = new Dictionary<string, bool>(StringComparer.Ordinal);

        /// <summary>Switches remembered so far (name, value before the scenario changed it).</summary>
        public IDictionary<string, bool> Before { get { return _before; } }
        public int Count { get { return _before.Count; } }

        /// <summary>Every switch's own value (what the player chose, not a host override or a block), opt-ins included.</summary>
        public static Dictionary<string, bool> Snapshot()
        {
            var d = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (FeatureInfo f in FeatureSwitches.All.Concat(FeatureSwitches.OptIn)) d[f.Name] = f.On;
            return d;
        }

        /// <summary>
        /// Before a step runs: for "feature &lt;name|all|safe&gt; on|off" remember the switches it may change as they are now,
        /// unless already remembered in this scenario, and write them to switches.txt.before. True when the step was one.
        /// </summary>
        public bool Remember(string[] w)
        {
            if (w == null || w.Length < 3 || w[0] != "feature" || (w[2] != "on" && w[2] != "off")) return false;
            if (w[1] == "all" || w[1] == "safe")
            {
                foreach (var kv in Snapshot()) if (!_before.ContainsKey(kv.Key)) _before[kv.Key] = kv.Value;
                FeatureSwitches.WriteBefore(_before);   // full suite 2026-12-09: survives a game that stops mid-scenario
                return true;
            }
            FeatureInfo one = FeatureSwitches.Find(w[1]);
            if (one == null) return true;
            if (!_before.ContainsKey(one.Name)) { _before[one.Name] = one.On; FeatureSwitches.WriteBefore(_before); }
            return true;
        }

        /// <summary>
        /// Puts back every remembered switch whose value differs, through <paramref name="set"/> (name, value; it answers
        /// "ok..." or why not), then forgets them and deletes switches.txt.before. Returns "name=on|off" for each put back.
        /// </summary>
        public List<string> Restore(Func<string, bool, string> set)
        {
            var back = new List<string>();
            if (_before.Count == 0) return back;
            foreach (var kv in _before)
            {
                FeatureInfo f = FeatureSwitches.Find(kv.Key);
                if (f == null || f.On == kv.Value) continue;
                string r = set(kv.Key, kv.Value) ?? "";
                back.Add(kv.Key + "=" + (kv.Value ? "on" : "off") + (r.StartsWith("ok", StringComparison.Ordinal) ? "" : " (" + r + ")"));
            }
            _before.Clear();
            FeatureSwitches.ClearBefore();
            return back;
        }
    }
}
