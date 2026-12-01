using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "door" (issue #220): the death's door mark (a party member's first death in a fight; the next one
    /// before a rest is final) is the host's. Game-free part: the list the host sends, when it is sent, what the
    /// mark is after the mod's own revive, and the "differs twice in a row" rule. No game or Steam types here.
    /// </summary>
    public static class Door
    {
        /// <summary>Host: the list goes out when it changes, and again every ResendSeconds (a player who joined or loaded since).</summary>
        public const double ResendSeconds = 10, TickSeconds = 1;
        /// <summary>Joined copy: a difference is corrected once it was there in this many looks in a row (one look a second).</summary>
        public const int LooksBeforeSet = 2;

        /// <summary>The marked units' ids, sorted, comma-separated ("" = nobody is marked).</summary>
        public static string List(IEnumerable<string> ids)
        {
            var sorted = new List<string>();
            if (ids != null) foreach (string id in ids) if (!string.IsNullOrEmpty(id) && id.IndexOf(',') < 0 && !sorted.Contains(id)) sorted.Add(id);
            sorted.Sort(StringComparer.Ordinal);
            return string.Join(",", sorted.ToArray());
        }

        public static HashSet<string> Parse(string list)
        {
            var set = new HashSet<string>();
            if (!string.IsNullOrEmpty(list)) foreach (string id in list.Split(',')) if (id != "") set.Add(id);
            return set;
        }

        /// <summary>
        /// The mark after the mod stood a fallen character up to match the host (the game's revive call wipes it):
        /// the host's value when it is known, else what this copy had before the revive.
        /// </summary>
        public static bool AfterRevive(bool before, bool? hosts) { return hosts ?? before; }

        /// <summary>The state check's value.</summary>
        public static string KeyValue(bool marked) { return marked ? "yes" : "no"; }
    }

    /// <summary>Host: when the list is due.</summary>
    public sealed class DoorSend
    {
        string _last; double _at;
        public bool Due(string list, double now)
        {
            list = list ?? "";
#if COOP_MUT
            if (Mut.On("door_no_resend") && _last != null && _last == list) return false;
#endif
            if (_last != null && _last == list && now - _at < Door.ResendSeconds) return false;
            _last = list; _at = now;
            return true;
        }
        public void Forget() { _last = null; }
    }

    /// <summary>Joined copy: how many looks in a row each unit's mark has differed from the host's.</summary>
    public sealed class DoorWatch
    {
        readonly Dictionary<string, int> _looks = new Dictionary<string, int>();

        /// <summary>One look at one unit. True when the mark must now be set to the host's (the count starts again).</summary>
        public bool Look(string id, bool mine, bool hosts)
        {
            if (string.IsNullOrEmpty(id)) return false;
#if COOP_MUT
            if (Mut.On("door_match_keeps_count") && mine == hosts) return false;
#endif
            if (mine == hosts) { _looks.Remove(id); return false; }
            int n; _looks.TryGetValue(id, out n);
#if COOP_MUT
            if (Mut.On("door_first_look_sets")) { _looks.Remove(id); return true; }
#endif
            if (++n < Door.LooksBeforeSet) { _looks[id] = n; return false; }
            _looks.Remove(id);
            return true;
        }
        public void Forget() { _looks.Clear(); }
    }
}
