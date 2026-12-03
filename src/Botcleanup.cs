using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Game-free rules of the test bot's "cleanup" step and of the run's version line (#427).
    ///
    /// The 2026-12-02 game run: scenarios left their spawned units fighting, a death's door mark on the main character
    /// and party members with the joined player; a later scenario's "rest" failed in combat, the marked character went
    /// down again and the game ended. "H cleanup" (an "always" line at the end of every scenario that spawns, downs or
    /// assigns) puts that back:
    ///   - the host's game kills every unit the bot spawned that is still alive and every enemy still fighting the
    ///     party, ends combat when no enemy is left, clears the death's door marks of the members the bot downed and
    ///     stands them up (game action "bot-cleanup", src/Game/GameBridge.Botcleanup.cs);
    ///   - the bot gives every party member back to the player who had it when the run's steps began, or to the host
    ///     when that player has left or the member was not in the party then (<see cref="GiveBack"/>).
    /// "H cleanup fight" does only the first half without the marks (deaths-door rests after it: the rest is what must
    /// clear the mark there).
    ///
    /// The version line: every result file's first line names the mod version and protocol of both copies; a run is
    /// refused when a copy's running DLL is not the one on disk or the two copies run different versions
    /// (<see cref="VersionRefusal"/>).
    /// </summary>
    public static class Botcleanup
    {
        /// <summary>
        /// Who each party member must belong to after a cleanup: unit id -> player id, only for members whose owner
        /// changes. <paramref name="now"/>: the party now (unit id, its owner now). <paramref name="atStart"/>: owners
        /// when the run's steps began (null: none known, everything goes to the host). <paramref name="present"/>: the
        /// players in the session now.
        /// </summary>
        public static Dictionary<string, int> GiveBack(IEnumerable<KeyValuePair<string, int>> now, IDictionary<string, int> atStart, ICollection<int> present, int hostId)
        {
            var change = new Dictionary<string, int>();
            foreach (var kv in now ?? Enumerable.Empty<KeyValuePair<string, int>>())
            {
                if (string.IsNullOrEmpty(kv.Key)) continue;
                int want;
                if (atStart == null || !atStart.TryGetValue(kv.Key, out want)) want = hostId;
#if COOP_MUT
                if (Mut.On("botcleanup_owner_gone_kept")) { if (want != kv.Value) change[kv.Key] = want; continue; }
#endif
                if (want != hostId && (present == null || !present.Contains(want))) want = hostId;   // that player has left
                if (want != kv.Value) change[kv.Key] = want;
            }
            return change;
        }

        /// <summary>True when the cleanup should end combat itself: the party is still marked in combat and no enemy is left fighting.</summary>
        public static bool EndCombat(bool inCombat, int enemiesLeft)
        {
            return inCombat && enemiesLeft <= 0;
        }

        /// <summary>The words "cleanup" takes after itself; null when they are fine, else the "fail:" answer.</summary>
        public static string ParseWords(string[] w, out bool fightOnly)
        {
            fightOnly = false;
            for (int i = 1; i < (w == null ? 0 : w.Length); i++)
            {
                if (w[i] == "fight") fightOnly = true;
                else return "fail: cleanup [fight] (fight: only kill the bot's units and enemies still fighting and end the fight; no marks, no give-back)";
            }
            return null;
        }

        /// <summary>The answer of a cleanup: the game's part (null: this build's game has none) and the give-back.</summary>
        public static string Answer(string game, int given, IEnumerable<string> names, bool fightOnly)
        {
            string g = game ?? "";
            bool gameFailed = g.StartsWith("fail", StringComparison.Ordinal) && g.IndexOf("unknown action", StringComparison.OrdinalIgnoreCase) < 0;
            string gamePart = game == null || g.IndexOf("unknown action", StringComparison.OrdinalIgnoreCase) >= 0 ? "the game part is not in this build"
                : g.StartsWith("ok: ", StringComparison.Ordinal) ? g.Substring(4) : g.StartsWith("fail: ", StringComparison.Ordinal) ? g.Substring(6) : g;
            string back = fightOnly ? "" : "; " + (given == 0 ? "every party member is with its owner at the run's start" : "gave back " + given + " (" + string.Join(", ", (names ?? Enumerable.Empty<string>()).ToArray()) + ")");
            return (gameFailed ? "fail: " : "ok: ") + gamePart + back;
        }

        // ---- the run's version line

        /// <summary>What a bot says about its own copy in its "ready" message: "mod=0.8.8;protocol=17;dll=fresh|changed".</summary>
        public static string Describe(string modVersion, int protocol, bool dllChanged)
        {
            return "mod=" + Clean(modVersion) + ";protocol=" + protocol.ToString(System.Globalization.CultureInfo.InvariantCulture) + ";dll=" + (dllChanged ? "changed" : "fresh");
        }

        /// <summary>A copy as one bot described it (<see cref="Describe"/>); null fields stay null when not said.</summary>
        public sealed class Copy
        {
            public string Mod;
            public int Protocol = -1;
            public bool DllChanged;
            public bool Known { get { return Mod != null && Protocol >= 0; } }
            public string Text { get { return Known ? Mod + " (protocol " + Protocol + ")" + (DllChanged ? " with a newer DLL on disk" : "") : "(not known: an older build)"; } }
        }

        public static Copy Parse(string text)
        {
            var c = new Copy();
            foreach (string part in (text ?? "").Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string k = part.Substring(0, eq).Trim(), v = part.Substring(eq + 1).Trim();
                int n;
                if (k == "mod") c.Mod = v;
                else if (k == "protocol" && int.TryParse(v, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n)) c.Protocol = n;
                else if (k == "dll") c.DllChanged = v == "changed";
            }
            return c;
        }

        /// <summary>The words added to a result file's first line: " | host 0.8.8 (protocol 17); client ...".</summary>
        public static string VersionLine(Copy host, Copy client)
        {
            return " | host " + (host == null ? "(not known)" : host.Text) + "; client " + (client == null ? "(not joined)" : client.Text);
        }

        /// <summary>Null when a run may go on with these two copies; else why not, as one line for the result file.</summary>
        public static string VersionRefusal(Copy host, Copy client)
        {
            if (host != null && host.DllChanged) return "the host's copy runs an older DLL than the one on disk (the mod was not reloaded): restart that copy, then write run.txt again";
            if (client == null || !client.Known) return "the joined copy did not say its mod version (it runs an older build of the bot): install the same build on both copies and restart them";
            if (client.DllChanged) return "the joined copy runs an older DLL than the one on disk (the mod was not reloaded): restart that copy, then write run.txt again";
#if COOP_MUT
            if (Mut.On("botcleanup_version_ignored")) return null;
#endif
            if (host != null && host.Known && (host.Mod != client.Mod || host.Protocol != client.Protocol))
                return "the two copies run different builds: host " + host.Text + ", joined copy " + client.Text + ": install the same build on both and restart them";
            return null;
        }

        static string Clean(string v)
        {
            string t = (v ?? "").Trim().Replace(";", ",").Replace("|", "/").Replace("=", "-");
            return t == "" ? "(unknown)" : t;
        }
    }
}
