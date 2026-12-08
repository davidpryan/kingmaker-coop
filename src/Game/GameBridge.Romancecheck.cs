using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "romancecheck" part (risk #26, src/Romancecheck.cs holds the rule). Report only, nothing is changed.
    // A romance counter (BlueprintRomanceCounter) is three unlockable flags: CounterFlag (the value), MinValueFlag, MaxValueFlag (read from the IL,
    // see RomanceRead). "story.flags" compares and repairs every flag already; this part lists each started counter by its blueprint name,
    // as "info.story.romance" ("name=value[min,max]"), so a difference is named.
    //
    // Bot action: romance-print   the key's value on this copy, the first-look text, and the report against the host's value.
    // Set a counter on one copy with the existing "set-flag <name> <value>" and read it with "get-flag <name>".
    public partial class GameBridge
    {
        #region romancecheck
#if !COOP_STUBS
        string _romanceText = "";
        float _romanceAt = -100;
        string _romanceFound = "not looked yet";
        bool _romanceSaid;
        System.Collections.IList _romanceCounters;   // BlueprintRomanceCounter, listed once; IList so no field names a feature-only game type (tools/coretypes)
        readonly Dictionary<string, string> _romanceFlags = new Dictionary<string, string>();   // counter blueprint name -> its CounterFlag name

        void RomanceDigestKeys(Dictionary<string, string> d)
        {
            if (!FeatureSwitches.On(FeatureSwitches.RomanceCheck)) return;
            float now = Time.realtimeSinceStartup;
            if (now - _romanceAt > 5f)
            {
                _romanceAt = now;
                // Review 2026-12-08: report only, so a failure here must not stop the state check (the call in GetDigest is not guarded).
                try { _romanceText = RomanceRead(); }
                catch (Exception ex) { Once("romancecheck", "Co-op: romance counters could not be read for the state check: " + ex.Message); }
            }
            d[Romancecheck.Key] = _romanceText;
        }

        // IL (Mono.Cecil, 2026-12-07): BlueprintRomanceCounter has three BlueprintUnlockableFlag fields, CounterFlag, MinValueFlag and
        // MaxValueFlag; the counter IS CounterFlag's value (Increase = CounterFlag.Value = min(value+n, MaxValueFlag.Value), Decrease = max(.., MinValueFlag.Value),
        // Lock sets all three to -1, IsLocked = CounterFlag.Value < 0). So story.flags already carries all of it; flag names need not say "romance".
        string RomanceRead()
        {
            var counters = new List<KeyValuePair<string, string>>();
            var manager = Game.Instance.Player.UnlockableFlags;
            // Review 2026-12-08: GetBlueprints walks every blueprint of the library (IL: LibraryScriptableObject.GetAllBlueprints);
            // the counters never change while the game runs, so they are listed once, not every 5 s on the main thread.
            if (_romanceCounters == null)
            {
                var found = new List<Kingmaker.Blueprints.BlueprintRomanceCounter>();
                foreach (var c in ResourcesLibrary.GetBlueprints<Kingmaker.Blueprints.BlueprintRomanceCounter>())
                    if (c != null && c.CounterFlag != null) found.Add(c);
                _romanceCounters = found;
            }
            int blueprints = 0;
            foreach (object o in _romanceCounters)
            {
                var c = (Kingmaker.Blueprints.BlueprintRomanceCounter)o;
                blueprints++;
                if (!manager.IsUnlocked(c.CounterFlag)) continue;   // not started: nothing to compare
                string min = c.MinValueFlag != null && manager.IsUnlocked(c.MinValueFlag) ? manager.GetFlagValue(c.MinValueFlag).ToString(CultureInfo.InvariantCulture) : "-";
                string max = c.MaxValueFlag != null && manager.IsUnlocked(c.MaxValueFlag) ? manager.GetFlagValue(c.MaxValueFlag).ToString(CultureInfo.InvariantCulture) : "-";
                _romanceFlags[c.name] = c.CounterFlag.name;
                counters.Add(new KeyValuePair<string, string>(c.name, manager.GetFlagValue(c.CounterFlag).ToString(CultureInfo.InvariantCulture) + "[" + min + "," + max + "]"));
            }
            _romanceFound = counters.Count + " started romance counter(s) of " + blueprints;
            if (!_romanceSaid) { _romanceSaid = true; Log("Co-op: romance counters, first look (report only): " + _romanceFound); }
            return Romancecheck.Text(counters);
        }

        string BotRomance(string[] w)
        {
            if (w.Length == 0 || (w[0] != "romance-print" && w[0] != "romance-bump" && w[0] != "romance-same")) return null;
            if (!FeatureSwitches.On(FeatureSwitches.RomanceCheck)) return "skip: switch romancecheck is off here";
            _romanceAt = -100;
            var d = new Dictionary<string, string>();
            RomanceDigestKeys(d);
            if (w[0] == "romance-bump")
            {
                // Add n (default 1) to the CounterFlag of the first started counter on this copy only, to test that the host's value wins.
                string first = d[Romancecheck.Key].Split(';')[0];
                string name = first.Contains("=") ? first.Substring(0, first.IndexOf('=')) : null;
                string flagName;
                if (name == null || !_romanceFlags.TryGetValue(name, out flagName)) return "skip: no started romance counter on this copy";
                var flag = ResourcesLibrary.GetBlueprints<BlueprintUnlockableFlag>().FirstOrDefault(f => f != null && f.name == flagName);
                if (flag == null) return "fail: no flag " + flagName;
                int n = 1;
                if (w.Length > 1) int.TryParse(w[1], out n);
                var manager = Game.Instance.Player.UnlockableFlags;
                int before = manager.GetFlagValue(flag);
                manager.SetFlagValue(flag, before + n);
                return "ok: counter " + name + " (flag " + flagName + ") " + before + " -> " + manager.GetFlagValue(flag) + " here";
            }
            string host = null;
            if (Session != null && Session.Mode == SessionMode.Client && Session.LastHostDigest != null) Session.LastHostDigest.TryGetValue(Romancecheck.Key, out host);
            string report = Romancecheck.Report(host, d[Romancecheck.Key]);
            if (w[0] == "romance-same") return report == null ? "ok: counters equal the host's" : "fail: " + report;
            return "ok: " + _romanceFound + "; value [" + d[Romancecheck.Key] + "]; flags [" + string.Join(",", _romanceFlags.Select(kv => kv.Key + ":" + kv.Value).ToArray()) + "]" + (report != null ? "; " + report : "");
        }
#else
        void RomanceDigestKeys(Dictionary<string, string> d) { }
        string BotRomance(string[] w) { return null; }
#endif
        #endregion
    }
}
