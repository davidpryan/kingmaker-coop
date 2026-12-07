using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Kingmaker;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "romancecheck" part (risk #26, src/Romancecheck.cs holds the rule). Report only, nothing is changed.
    // Romance counters are expected to live in unlockable flags (the game's RomanceIncrease/Decrease/SetMinimum/SetMaximum/Lock
    // actions and BlueprintRomanceCounter: exact values, [-1;-1] = ended). "story.flags" compares and repairs every flag already;
    // this part lists the flags whose name says romance, as "info.story.romance", so a difference is named. The first look also logs
    // the members of the game's BlueprintRomanceCounter type (found by name, by reflection) so the game run says where the value lives.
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

        void RomanceDigestKeys(Dictionary<string, string> d)
        {
            if (!FeatureSwitches.On(FeatureSwitches.RomanceCheck)) return;
            float now = Time.realtimeSinceStartup;
            if (now - _romanceAt > 5f) { _romanceAt = now; _romanceText = RomanceRead(); }
            d[Romancecheck.Key] = _romanceText;
        }

        string RomanceRead()
        {
            var counters = new List<KeyValuePair<string, string>>();
            foreach (var kv in Game.Instance.Player.UnlockableFlags.UnlockedFlags)
            {
                if (kv.Key == null || !Romancecheck.LooksLikeRomance(kv.Key.name)) continue;
                counters.Add(new KeyValuePair<string, string>(kv.Key.name, kv.Value.ToString(CultureInfo.InvariantCulture)));
            }
            _romanceFound = counters.Count + " romance flag(s)";
            if (!_romanceSaid)
            {
                _romanceSaid = true;
                string members = "type not found";
                try
                {
                    foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        Type t = asm.GetTypes().FirstOrDefault(x => x.Name == "BlueprintRomanceCounter");
                        if (t == null) continue;
                        members = string.Join(",", t.GetFields().Select(f => f.Name).Concat(t.GetProperties().Select(p => p.Name)).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray());
                        break;
                    }
                }
                catch (Exception ex) { members = "not read: " + ex.Message; }
                Log("Co-op: romance counters, first look (report only): " + _romanceFound + "; BlueprintRomanceCounter members: " + members);
            }
            return Romancecheck.Text(counters);
        }

        string BotRomance(string[] w)
        {
            if (w.Length == 0 || w[0] != "romance-print") return null;
            if (!FeatureSwitches.On(FeatureSwitches.RomanceCheck)) return "skip: switch romancecheck is off here";
            _romanceAt = -100;
            var d = new Dictionary<string, string>();
            RomanceDigestKeys(d);
            string host = null;
            if (Session != null && Session.Mode == SessionMode.Client && Session.LastHostDigest != null) Session.LastHostDigest.TryGetValue(Romancecheck.Key, out host);
            string report = Romancecheck.Report(host, d[Romancecheck.Key]);
            return "ok: " + _romanceFound + "; value [" + d[Romancecheck.Key] + "]" + (report != null ? "; " + report : "");
        }
#else
        void RomanceDigestKeys(Dictionary<string, string> d) { }
        string BotRomance(string[] w) { return null; }
#endif
        #endregion
    }
}
