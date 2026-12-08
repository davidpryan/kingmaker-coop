using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace KingmakerCoop
{
    /// <summary>
    /// Switch "syncpanel": the small on-screen list under the sync light, one row per player (host and joined),
    /// each with connection state, sync state and ping, so a player can tell when to press Sync to Host instead of
    /// guessing. Game-free: the session gathers the inputs (<c>Session.SyncRows</c>), this file turns them into rows,
    /// colours and words. Designed for more than two players: nothing here assumes a single player 2.
    /// Not run in the game yet.
    /// </summary>
    public static class Syncpanel
    {
        public enum Conn { Connected, Reconnecting, Disconnected }
        public enum Sync { InStep, Drifting, Loading, Fixing, Unknown }

        public struct Row
        {
            public int Id; public string Name; public bool IsHost, IsLocal;
            public Conn Conn; public Sync Sync;
            /// <summary>Smoothed round trip in whole ms, -1 when not measured (or not this copy's to know).</summary>
            public int PingMs;
            /// <summary>Differences counted in the last state check (Drifting only), else 0.</summary>
            public int Diffs;
            /// <summary>True when the differences have stayed (the light is red): the player should press Sync to Host.</summary>
            public bool Persistent;
            /// <summary>False when this copy cannot know the row's sync state (a joined copy looking at another joined player): the row then says only connection and ping.</summary>
            public bool SyncShown;
            /// <summary>U4: that player's activity code (src/Activity.cs: a window, the Esc menu, alt-tabbed), "" none or not known.</summary>
            public string Act;
        }

        /// <summary>A joined copy's light code ("ok", "load", "fix", "none", "diff:N", "red:N") as a sync state.</summary>
        public static Sync FromCode(string code, out int diffs, out bool persistent)
        {
            diffs = 0; persistent = false;
            if (code == "ok") return Sync.InStep;
            if (code == "load") return Sync.Loading;
            if (code == "fix") return Sync.Fixing;
            if (code != null)
            {
                int colon = code.IndexOf(':');
                if (colon > 0 && (code.StartsWith("diff") || code.StartsWith("red")))
                {
                    int.TryParse(code.Substring(colon + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out diffs);
                    persistent = code.StartsWith("red");
                    return Sync.Drifting;
                }
            }
            return Sync.Unknown;
        }

        public static int PingMs(double roundTripSeconds)
        {
            return roundTripSeconds < 0 ? -1 : (int)Math.Round(roundTripSeconds * 1000);
        }

        /// <summary>Colour level of a row: 0 grey (nothing known), 1 green, 2 yellow, 3 red. A slow link (over 400 ms) is yellow, a very slow one (over 1500 ms) red.</summary>
        public static int Level(Row r)
        {
            if (r.Conn == Conn.Disconnected) return 3;
            if (r.Conn == Conn.Reconnecting) return 2;
            int level = r.SyncShown ? 0 : (r.PingMs >= 0 ? 1 : 0);
            if (r.SyncShown) switch (r.Sync)
            {
                case Sync.InStep: level = 1; break;
                case Sync.Drifting: level = r.Persistent ? 3 : 2; break;
                case Sync.Loading: case Sync.Fixing: level = 2; break;
                default: level = 0; break;
            }
            if (r.PingMs > 1500) level = Math.Max(level, 3);
            else if (r.PingMs > 400) level = Math.Max(level, 2);
            return level;
        }

        public static string ConnWord(Conn c) { return c == Conn.Connected ? "connected" : c == Conn.Reconnecting ? "reconnecting" : "disconnected"; }

        public static string SyncWord(Row r)
        {
            switch (r.Sync)
            {
                case Sync.InStep: return "in sync";
                case Sync.Drifting: return "drifting (" + r.Diffs + (r.Diffs == 1 ? " difference" : " differences") + ")";
                case Sync.Loading: return "loading";
                case Sync.Fixing: return "catching up";
                default: return "no check yet";
            }
        }

        /// <summary>One row's text: "Name [host] (you): connected | in sync | 42 ms" (U4: then what that player has open,
        /// "| in the inventory"). A disconnected row says no more.</summary>
        public static string Line(Row r)
        {
            var sb = new StringBuilder();
            sb.Append(r.Name);
            if (r.IsHost) sb.Append(" [host]");
            if (r.IsLocal) sb.Append(" (you)");
            sb.Append(": ").Append(ConnWord(r.Conn));
            if (r.Conn == Conn.Connected)
            {
                if (r.SyncShown) sb.Append(" | ").Append(SyncWord(r));
                if (r.PingMs >= 0) sb.Append(" | ").Append(r.PingMs).Append(" ms");
                string doing = r.IsLocal ? "" : Activity.Describe(r.Act);   // U4: "P2: connected | 40 ms | in the inventory"
                if (doing != "") sb.Append(" | ").Append(doing);
            }
            return sb.ToString();
        }

        /// <summary>The advice for the panel's last line: empty when nothing needs the player.</summary>
        public static string Advice(IList<Row> rows, bool localIsHost)
        {
            foreach (Row r in rows)
            {
                if (!r.IsLocal) continue;
                if (r.Conn == Conn.Disconnected) return "Not connected to the host.";
                if (r.Conn == Conn.Reconnecting) return "Reconnecting to the host...";
                if (r.Sync == Sync.Drifting && r.Persistent && !localIsHost) return "Out of step: press Sync to Host in the mod window.";
            }
            if (localIsHost)
                foreach (Row r in rows)
                    if (!r.IsLocal && r.Sync == Sync.Drifting && r.Persistent) return r.Name + " is out of step and can press Sync to Host.";
            return "";
        }

        /// <summary>The panel's text for the bot: one row per line, then the advice if any.</summary>
        public static string Describe(IList<Row> rows, bool localIsHost)
        {
            string text = string.Join("; ", rows.Select(Line).ToArray());
            string advice = Advice(rows, localIsHost);
            return advice == "" ? text : text + "; " + advice;
        }

        /// <summary>One connected player as the tracker sees it: the id of this connection, who they are across
        /// connections (the host's identity key, or the name on a joined copy; empty: the id), and the name shown.</summary>
        public struct Seen
        {
            public int Id; public string Key; public string Name;
            public Seen(int id, string key, string name) { Id = id; Key = key; Name = name; }
        }

        /// <summary>Remembers who was connected, so a player who dropped stays on the list as disconnected for a while.
        /// Keyed by who the player is, not the connection's id (review M11): every join gets a new id, so a player who
        /// rejoins replaces their own "disconnected" row instead of showing twice.</summary>
        public sealed class Tracker
        {
            public const double KeepSeconds = 120;
            readonly Dictionary<string, KeyValuePair<int, string>> _seen = new Dictionary<string, KeyValuePair<int, string>>();   // key -> (last id, name)
            readonly Dictionary<string, double> _lostAt = new Dictionary<string, double>();

            public void Clear() { _seen.Clear(); _lostAt.Clear(); }

            static string KeyOf(int id, string key) { return string.IsNullOrEmpty(key) ? "#" + id : key; }

            /// <summary>The same, by id only (each id its own player).</summary>
            public List<KeyValuePair<int, string>> Gone(IEnumerable<KeyValuePair<int, string>> connected, double now)
            {
                return Gone(connected.Select(c => new Seen(c.Key, null, c.Value)), now);
            }

            /// <summary>The players who were seen and are not connected now (under any id), within <see cref="KeepSeconds"/>
            /// of vanishing, as (their last id, name), by id.</summary>
            public List<KeyValuePair<int, string>> Gone(IEnumerable<Seen> connected, double now)
            {
                var present = new HashSet<string>();
                foreach (Seen c in connected)
                {
                    string k = KeyOf(c.Id, c.Key);
                    present.Add(k); _seen[k] = new KeyValuePair<int, string>(c.Id, c.Name); _lostAt.Remove(k);
                }
                var result = new List<KeyValuePair<int, string>>();
                foreach (string k in _seen.Keys.ToList())
                {
                    if (present.Contains(k)) continue;
                    double at;
                    if (!_lostAt.TryGetValue(k, out at)) { at = now; _lostAt[k] = now; }
                    if (now - at > KeepSeconds) { _seen.Remove(k); _lostAt.Remove(k); continue; }
                    result.Add(_seen[k]);
                }
                result.Sort((a, b) => a.Key.CompareTo(b.Key));
                return result;
            }
        }
    }
}
