using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "influencecheck" part (issue #548, src/Influencecheck.cs holds the rule). Report only.
    // Companion influence was never compared between the copies. Where the game keeps it is NOT known (no game run yet), so this
    // part looks in the two places it could be, by name only (soft, by reflection, nothing is changed):
    //   1. public readable properties of a party unit and of its Descriptor whose name says influence or relationship;
    //   2. unlockable flags whose blueprint name says so (those are also in story.flags, which already compares them).
    // What it finds goes into the digest key info.companions.influence, and the first look logs how many of each it found, so the
    // game run says where the figure lives.
    //
    // Bot action: influence-print   the key's value on this copy, with what the first look found.
    public partial class GameBridge
    {
        #region influencecheck
#if !COOP_STUBS
        string _influenceText = "";
        float _influenceAt = -100;
        string _influenceFound = "not looked yet";
        bool _influenceSaid;

        void InfluenceDigestKeys(Dictionary<string, string> d)
        {
            if (!FeatureSwitches.On(FeatureSwitches.InfluenceCheck)) return;
            float now = Time.realtimeSinceStartup;
            if (now - _influenceAt > 5f) { _influenceAt = now; _influenceText = InfluenceRead(); }
            d[Influencecheck.Key] = _influenceText;
        }

        string InfluenceRead()
        {
            var figures = new List<KeyValuePair<string, string>>();
            int members = 0, flags = 0;
            Player player = Game.Instance.Player;
            foreach (UnitEntityData unit in player.AllCharacters)
            {
                if (unit == null || unit.Blueprint == null) continue;
                foreach (object holder in new object[] { unit, unit.Descriptor })
                {
                    if (holder == null) continue;
                    foreach (var p in holder.GetType().GetProperties())
                    {
                        if (!Influencecheck.LooksLikeInfluence(p.Name) || !p.CanRead || p.GetIndexParameters().Length > 0) continue;
                        if (!(p.PropertyType.IsPrimitive || p.PropertyType.IsEnum || p.PropertyType == typeof(string))) continue;
                        object v;
                        try { v = p.GetValue(holder, null); } catch (Exception) { continue; }
                        figures.Add(new KeyValuePair<string, string>(unit.Blueprint.name + "." + p.Name, Convert.ToString(v, CultureInfo.InvariantCulture)));
                        members++;
                    }
                }
            }
            foreach (var kv in player.UnlockableFlags.UnlockedFlags)
            {
                if (kv.Key == null || !Influencecheck.LooksLikeInfluence(kv.Key.name)) continue;
                figures.Add(new KeyValuePair<string, string>("flag." + kv.Key.name, kv.Value.ToString(CultureInfo.InvariantCulture)));
                flags++;
            }
            _influenceFound = members + " member(s), " + flags + " flag(s) named like influence";
            if (!_influenceSaid) { _influenceSaid = true; Log("Co-op: companion influence, first look (report only, #548): " + _influenceFound); }
            return Influencecheck.Text(figures);
        }

        string BotInfluence(string[] w)
        {
            if (w.Length == 0 || w[0] != "influence-print") return null;
            if (!FeatureSwitches.On(FeatureSwitches.InfluenceCheck)) return "skip: switch influencecheck is off here";
            _influenceAt = -100;
            var d = new Dictionary<string, string>();
            InfluenceDigestKeys(d);
            string host = null;
            if (Session != null && Session.Mode == SessionMode.Client && Session.LastHostDigest != null) Session.LastHostDigest.TryGetValue(Influencecheck.Key, out host);
            string report = Influencecheck.Report(host, d[Influencecheck.Key]);
            return "ok: " + _influenceFound + "; value [" + d[Influencecheck.Key] + "]" + (report != null ? "; " + report : "");
        }
#else
        void InfluenceDigestKeys(Dictionary<string, string> d) { }
        string BotInfluence(string[] w) { return null; }
#endif
        #endregion
    }
}
