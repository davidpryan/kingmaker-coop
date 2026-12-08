using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// n-edge E7: a joined player's exit request was carried out while another player (a joined copy or the host) was in
    /// level-up or trading with a vendor. The area change ends that window, so the level-up or the deal on the buy table
    /// was lost and nobody was told why. Now the host refuses such an exit once, with a line naming who is busy, and
    /// carries out the same player's next exit request within <see cref="RepeatSeconds"/> ("click again to leave
    /// anyway"). Only the windows whose unfinished work is lost count (<see cref="Blocks"/>); inventory, character
    /// sheet, journal, map, Esc menu and the like close without loss. A loot window is not a full-screen window and has
    /// no activity code. Game-free; one instance in the host's GameBridge.
    /// </summary>
    public sealed class Exitbusy
    {
        /// <summary>How long after the warning the same player's next exit request goes through.</summary>
        public const double RepeatSeconds = 20;

        int _warned = -1;
        double _warnedAt = -1000;

        /// <summary>True for the activity codes whose window loses its work when the area changes.</summary>
        public static bool Blocks(string code)
        {
            code = Activity.Clean(code);
            return code == "levelup" || code == "vendor";
        }

        static string Doing(string code)
        {
            return Activity.Clean(code) == "levelup" ? "is levelling up" : "is trading with a vendor";
        }

        /// <summary>
        /// Host: <paramref name="asker"/> asks for an exit; <paramref name="others"/> are every other player in the
        /// session, the host included (id, name, activity code). Returns null to carry the exit out, else the refusal
        /// line ("P4 is levelling up; click the exit again within 20 s to leave anyway"). A refusal arms the repeat for
        /// that asker; the repeat that goes through disarms it.
        /// </summary>
        public string Refuse(int asker, IEnumerable<KeyValuePair<int, KeyValuePair<string, string>>> others, double now)
        {
            var busy = new List<string>();
            if (others != null)
                foreach (var o in others)
                {
                    if (o.Key == asker || !Blocks(o.Value.Value)) continue;
                    string name = string.IsNullOrEmpty(o.Value.Key) ? "another player" : o.Value.Key;
                    busy.Add(name + " " + Doing(o.Value.Value));
                }
            if (busy.Count == 0) return null;
            if (_warned == asker && now - _warnedAt <= RepeatSeconds && now >= _warnedAt)
            {
                _warned = -1; _warnedAt = -1000;
                return null;
            }
            _warned = asker; _warnedAt = now;
            string who = busy.Count == 1 ? busy[0] : string.Join(", ", busy.GetRange(0, busy.Count - 1).ToArray()) + " and " + busy[busy.Count - 1];
            return who + " (leaving the area would close that window and lose the unfinished work); click the exit again within "
                + RepeatSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " s to leave anyway";
        }

        /// <summary>Host: the session ended or the area changed; no warning stands.</summary>
        public void Clear() { _warned = -1; _warnedAt = -1000; }
    }
}
