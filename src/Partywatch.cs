using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Issue #311: when the party changes outside the party screen (a recruit in a conversation, a companion leaving, a
    /// mercenary, members left behind for a scene), nobody was told who controls whom. A newcomer belongs to the host
    /// (Session.OwnerOf falls back to the host), and a player whose characters all left had nothing to control without
    /// knowing why. This class is the game-free part, run on the host about once a second with the party's ids:
    /// it finds who joined, and which player went from owning party members to owning none because members left,
    /// and words the lines. The first list after a reset (a load, the host out of the game) is only taken as the base,
    /// so a rebuilt party list says nothing. Lines only: who owns what does not change.
    /// </summary>
    public sealed class Partywatch
    {
        public const string NoteTopic = "party.note";
        /// <summary>Seconds after a reset in which party changes only move the base (the party list is rebuilt after a load).</summary>
        public const double QuietSeconds = 5;
        /// <summary>The line a player gets when none of their characters is in the party any more.</summary>
        public const string NoneLeftLine = "none of your characters is in the party now; ask the host to hand you one (mod window)";

        /// <summary>What one look at the party found: lines for the host's player and, per player id, a note for that player.</summary>
        public sealed class Result
        {
            public readonly List<string> HostLines = new List<string>();
            public readonly List<KeyValuePair<int, string>> Notes = new List<KeyValuePair<int, string>>();
            public readonly List<string> Joined = new List<string>(), Left = new List<string>();
            public bool Empty { get { return HostLines.Count == 0 && Notes.Count == 0; } }
        }

        HashSet<string> _party;          // null: no base yet
        Dictionary<int, int> _owned = new Dictionary<int, int>();
        double _quietUntil = double.MinValue;

        /// <summary>Lines made so far (for the bot and the tests).</summary>
        public int Said { get; private set; }
        /// <summary>The newest line made for the host's player ("" none).</summary>
        public string LastHostLine { get; private set; }

        public Partywatch() { LastHostLine = ""; }

        /// <summary>Forget the base: the next list is taken as it is, and changes say nothing for QuietSeconds.</summary>
        public void Reset(double now)
        {
            _party = null; _owned.Clear();
            _quietUntil = now + QuietSeconds;
        }

        /// <summary>The host's line for a newcomer.</summary>
        public static string JoinedLine(string name)
        {
            return (string.IsNullOrEmpty(name) ? "A new companion" : name) + " joined the party (yours; hand it to a player in the mod window)";
        }

        /// <summary>The host's line for a player who owns no party member any more.</summary>
        public static string HostNoneLine(string player)
        {
            return (string.IsNullOrEmpty(player) ? "A player" : player) + " has no character in the party now; hand them one in the mod window";
        }

        /// <summary>
        /// One look at the party (host). <paramref name="party"/>: the party's unit ids now; <paramref name="nameOf"/>: a
        /// unit's name; <paramref name="ownerOf"/>: the owning player of a unit; <paramref name="players"/>: the connected
        /// players (ids) with their names; <paramref name="hostId"/>: the host's player id.
        /// </summary>
        public Result Look(IList<string> party, Func<string, string> nameOf, Func<string, int> ownerOf, IList<KeyValuePair<int, string>> players, int hostId, double now)
        {
            var r = new Result();
            if (party == null) return r;
            var current = new HashSet<string>(party, StringComparer.Ordinal);
            var owned = new Dictionary<int, int>();
            foreach (var p in players) owned[p.Key] = 0;
            foreach (string id in current)
            {
                int o = ownerOf(id);
                int n;
                if (owned.TryGetValue(o, out n)) owned[o] = n + 1;
            }
            bool baseOnly = _party == null || now < _quietUntil;
            if (!baseOnly)
            {
                foreach (string id in party) if (!_party.Contains(id) && !r.Joined.Contains(id)) r.Joined.Add(id);
                foreach (string id in _party) if (!current.Contains(id)) r.Left.Add(id);
                foreach (string id in r.Joined)
                    if (ownerOf(id) == hostId) r.HostLines.Add(JoinedLine(nameOf(id)));
                if (r.Left.Count > 0)
                    foreach (var p in players)
                    {
                        int before;
                        if (p.Key == hostId || !_owned.TryGetValue(p.Key, out before) || before == 0 || owned[p.Key] != 0) continue;
                        r.Notes.Add(new KeyValuePair<int, string>(p.Key, NoneLeftLine));
                        r.HostLines.Add(HostNoneLine(p.Value));
                    }
            }
            _party = current; _owned = owned;
            Said += r.HostLines.Count + r.Notes.Count;
            if (r.HostLines.Count > 0) LastHostLine = r.HostLines[r.HostLines.Count - 1];
            return r;
        }
    }
}
