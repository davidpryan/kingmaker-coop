using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Game run C (2026-12-07), game-free: a toggle ability switched on the host by anything but a joined player's own
    /// click (the host's AI for a confused character or an away player's, the host's own player, the game itself) never
    /// reached the other copies: the state hash found "ActivatableAbilities[...].IsRunning: host=true here=false". Thread
    /// "toggles" (#14) only sent a joined player's clicks to the host. Now the host lists the party's toggles once a second
    /// and sends each one whose state changed since it last sent it ("toggles.state" with host=1); the other copies take
    /// it in both directions, except for a toggle this copy's player clicked in the last <see cref="OwnClickHold"/> s
    /// (their own "toggles.set" is on its way and the host's answer settles it).
    /// </summary>
    public sealed class Togglesync
    {
        /// <summary>Seconds a copy's own click on a toggle keeps the host's listed state for it from being taken.</summary>
        public const double OwnClickHold = 2.0;
        /// <summary>Entries kept at most (a unit leaving the party leaves its keys behind until the next Clear).</summary>
        public const int MaxKeys = 2048;

        readonly Dictionary<string, bool> _sent = new Dictionary<string, bool>(StringComparer.Ordinal);
        readonly Dictionary<string, double> _clicked = new Dictionary<string, double>(StringComparer.Ordinal);

        public static string Key(string unitId, string guid) { return (unitId ?? "") + "|" + (guid ?? ""); }

        /// <summary>
        /// Host: this listing's states (key -> on); returns the keys whose state differs from what was last sent (a key
        /// never sent counts as sent "off", so toggles that are off from the start are not all sent once).
        /// </summary>
        public List<KeyValuePair<string, bool>> Changes(IEnumerable<KeyValuePair<string, bool>> now)
        {
            var changes = new List<KeyValuePair<string, bool>>();
            if (now == null) return changes;
            foreach (var kv in now)
            {
                bool was;
                if (!_sent.TryGetValue(kv.Key, out was)) was = false;
                if (was == kv.Value) continue;
                if (_sent.Count >= MaxKeys && !_sent.ContainsKey(kv.Key)) _sent.Clear();
                _sent[kv.Key] = kv.Value;
                changes.Add(kv);
            }
            return changes;
        }

        /// <summary>Host: forget what was sent (a new session, a load): the next listing sends every toggle that is on.</summary>
        public void Clear() { _sent.Clear(); _clicked.Clear(); }

        /// <summary>A copy's own player clicked this toggle at <paramref name="now"/> (seconds).</summary>
        public void NoteOwnClick(string key, double now)
        {
            if (_clicked.Count >= MaxKeys) _clicked.Clear();
            _clicked[key] = now;
        }

        /// <summary>Whether this copy takes the host's listed state for the toggle now (not while its own click is fresh).</summary>
        public bool Takes(string key, double now)
        {
            double at;
            return !_clicked.TryGetValue(key, out at) || now - at >= OwnClickHold;
        }
    }
}
