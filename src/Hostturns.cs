// Issue #396: taking turns at hosting. When the host ends a session with "End session and hand over" (opt-in switch
// "hostturns"), it saves once more, sends that save to every joined player with who-controls-whom (party memory, #21)
// and the campaign id, waits for each to say what it did with it, then stops. A joined copy with the switch on keeps
// the save as a file of its own in its normal saves folder ("Coop handed over <date> <time>.zks", never replaced or
// cleaned up by the mod) and the memory as party-<campaign>.txt in its mod folder, so when that player hosts from
// the save, everyone gets back the characters they had, matched by identity (Steam id, or the name without Steam).
// Game-free: the names, the messages' values, the memory with the host's own line, and the lines on screen. The
// session part is in src/Session.cs ("#396" region).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    public static class Hostturns
    {
        /// <summary>Host -> client: the session ends; the next save is the hand-over (values: see EndValues).</summary>
        public const string EndTopic = "hostturns.end";   // audit 2026-12-08 A3: was "turns.end", the same name as the turn-based end of turn (GameBridge.Turns.cs)
        /// <summary>Client -> host: what was done with the handed-over save ("file": the kept file name, "" none; "why").</summary>
        public const string KeptTopic = "hostturns.kept";
        /// <summary>The start of every kept file's name. Not the received file's name, nor the pattern the mod's clean-up of
        /// its own "Coop sync" saves accepts (CoopSaveRules), so neither ever replaces or removes a kept save.</summary>
        public const string FilePrefix = "Coop handed over ";
        /// <summary>Host: how long to wait for every player's answer before stopping anyway (real seconds before scaling).</summary>
        public const double WaitSeconds = 300;
        /// <summary>Host: how long a save may take to be written before the newest existing one is sent instead.</summary>
        public const double SaveSeconds = 60;

        /// <summary>"Coop handed over 2026-12-02 21-30.zks", with " (2)", " (3)"... when that name is taken. Only
        /// letters, digits, spaces, '-' and brackets: valid on every system the game runs on.</summary>
        public static string KeptFileName(DateTime localTime, Func<string, bool> taken)
        {
            string stem = FilePrefix + localTime.ToString("yyyy-MM-dd HH-mm", CultureInfo.InvariantCulture);
            string name = stem + ".zks";
            for (int n = 2; taken != null && taken(name) && n < 1000; n++) name = stem + " (" + n + ").zks";
            return name;
        }

        public static bool IsKeptFileName(string fileName)
        {
            return fileName != null && fileName.StartsWith(FilePrefix, StringComparison.Ordinal) && fileName.EndsWith(".zks", StringComparison.OrdinalIgnoreCase)
                && fileName.IndexOfAny(new[] { '/', '\\' }) < 0;
        }

        /// <summary>
        /// The memory to hand over: the joined and departed players' lines as the host keeps them, plus a line for the
        /// host itself (its memory key) with the party members the host controls now. A unit another line claims (a
        /// player who left, whose characters fell back to the host) stays with that line: whoever joins first must not
        /// take it. Lines under the host's own key are merged into its line.
        /// </summary>
        public static Dictionary<string, List<string>> WithHost(IDictionary<string, List<string>> others, string hostKey, IEnumerable<string> hostUnits)
        {
            var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            if (others != null)
                foreach (KeyValuePair<string, List<string>> kv in others)
                    if (!string.IsNullOrEmpty(kv.Key) && kv.Value != null && kv.Value.Count > 0) result[kv.Key] = kv.Value.ToList();
            if (string.IsNullOrEmpty(hostKey) || hostUnits == null) return result;
            var claimed = new HashSet<string>(result.Where(kv => kv.Key != hostKey).SelectMany(kv => kv.Value), StringComparer.Ordinal);
#if COOP_MUT
            if (Mut.On("turns_host_takes_claimed")) claimed.Clear();   // twin: a departed player's characters go to the old host's line too
#endif
            List<string> mine;
            if (!result.TryGetValue(hostKey, out mine)) mine = new List<string>();
            mine = mine.Union(hostUnits.Where(u => !string.IsNullOrEmpty(u) && !claimed.Contains(u))).ToList();
            if (mine.Count > 0) result[hostKey] = mine; else result.Remove(hostKey);
            return result;
        }

        /// <summary>The values of the EndTopic message.</summary>
        public static Dictionary<string, string> EndValues(string campaign, string memory, string hostName, string saveName)
        {
            return new Dictionary<string, string> { { "campaign", campaign ?? "" }, { "memory", memory ?? "" }, { "host", hostName ?? "" }, { "save", saveName ?? "" } };
        }

        /// <summary>Reads EndValues; false when the campaign is missing (nothing is stored then, the save is still kept).</summary>
        public static bool ReadEnd(Dictionary<string, string> v, out string campaign, out string memory, out string hostName)
        {
            campaign = Get(v, "campaign"); memory = Get(v, "memory"); hostName = Get(v, "host");
            return PartyMemory.FileName(campaign) != null;
        }

        static string Get(Dictionary<string, string> v, string key) { string s; return v != null && v.TryGetValue(key, out s) && s != null ? s : ""; }

        // ---- lines on screen

        public static string ClientKeptLine(string keptFile, string hostName, bool memoryStored)
        {
            string host = string.IsNullOrEmpty(hostName) ? "the host" : hostName;
            return host + " ended the session and handed over the last save: it is in your saves folder as '" + keptFile + "' (yours to keep; the mod never replaces or removes it)."
                + " To host next time: Load Game, load that save, then Host."
                + (memoryStored ? " Who controls whom came with it: when " + host + " joins, they get their characters back." : " Who controls whom did not come with it: assign the characters again when the others join.");
        }

        public static string ClientNotKeptLine(string receivedFile, string hostName, string why)
        {
            string host = string.IsNullOrEmpty(hostName) ? "the host" : hostName;
            return host + " ended the session and handed over the last save; it is in your saves folder only as '" + receivedFile + "', which the next save you receive replaces"
                + (string.IsNullOrEmpty(why) ? "" : " (" + why + ")") + ". To host next time from it, load it before you join anyone again.";
        }

        public const string SwitchOffWhy = "turn on 'Taking turns at hosting' in Features to keep a copy of your own";

        /// <summary>Host: after the hand-over. <paramref name="answers"/>: player name -> kept file ("" not kept, "!" could not store it, null no answer).</summary>
        public static string HostDoneLine(string saveName, IList<KeyValuePair<string, string>> answers)
        {
            var parts = new List<string>();
            foreach (KeyValuePair<string, string> a in answers ?? new List<KeyValuePair<string, string>>())
                parts.Add(a.Value == null ? a.Key + " did not answer" : a.Value == "!" ? a.Key + " could not store it" : a.Value == "" ? a.Key + " has it only as the received save" : a.Key + " kept it as '" + a.Value + "'");
            string who = answers == null || answers.Count == 0 ? "nobody was joined any more" : string.Join("; ", parts.ToArray());
            return "Session ended. Your last save" + (string.IsNullOrEmpty(saveName) ? "" : " ('" + saveName + "')") + " was handed over: " + who + "."
                + " Next time another player can host from it; you join and get your characters back. Before you host again yourself, load the save they last handed you (yours may be older).";
        }
    }
}
