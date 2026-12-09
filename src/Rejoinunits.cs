using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Switch "rejoinunits" (host; 2026-12-08 PC run, travel-into-fight with C3 rejoining): a copy that comes back while
    /// already in the host's area gets the units the host made while it was away.
    ///
    /// A copy that rejoins from the host's area loads no save ("joined, already in this area: comparing state instead
    /// of sending a save"). Units the host made and announced in the meantime (a summon, a camp attacker, a unit from a
    /// level script, the test bot's spawn) never reached it: in the run, C3 showed `units.oneSided host only:
    /// FirstKobold` until the end. The one-sided check's last resort (the host's save, twice a session) is slow and
    /// limited (sync lessons, lesson 5). Here the host keeps the message it announced each made unit with, and when a
    /// copy rejoins in its area, sends that copy again the messages of the units still standing there, with today's
    /// positions. Each message's own handler on the joined copy makes the unit under the host's id, or does nothing when
    /// the unit is already there (every one of them checks the id first). No game types.
    /// </summary>
    public sealed class Rejoinunits
    {
        /// <summary>Units kept at most; the oldest are forgotten first.</summary>
        public const int Cap = 512;
        /// <summary>Messages sent again to one rejoining copy at most (the newest units).</summary>
        public const int MaxResend = 200;

        public struct Resend
        {
            public string Id, Topic;
            public Dictionary<string, string> Values;
        }

        sealed class Entry
        {
            public string Id, Area, Topic;
            public Dictionary<string, string> Values;
            public long Order;
        }

        readonly Dictionary<string, Entry> _byId = new Dictionary<string, Entry>(StringComparer.Ordinal);
        long _next;

        public int Count { get { return _byId.Count; } }

        /// <summary>Host: the unit <paramref name="id"/> was announced in <paramref name="area"/> with this message (copied).</summary>
        public void Note(string id, string area, string topic, Dictionary<string, string> values)
        {
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(topic) || values == null) return;
            _byId[id] = new Entry { Id = id, Area = area ?? "", Topic = topic, Values = new Dictionary<string, string>(values), Order = _next++ };
            if (_byId.Count <= Cap) return;
            Entry oldest = null;
            foreach (Entry e in _byId.Values) if (oldest == null || e.Order < oldest.Order) oldest = e;
            _byId.Remove(oldest.Id);
        }

        /// <summary>
        /// Host, a copy rejoined in <paramref name="area"/>: the messages to send it again, oldest first, at most
        /// <see cref="MaxResend"/> (the newest). <paramref name="standing"/> says whether the unit is still in the game and
        /// alive; one that is not is forgotten. <paramref name="gone"/>: how many were forgotten now.
        /// </summary>
        public List<Resend> For(string area, Func<string, bool> standing, out int gone)
        {
            gone = 0;
            var list = new List<Entry>();
            foreach (Entry e in new List<Entry>(_byId.Values))
            {
                if (e.Area != (area ?? "")) continue;
                bool up = false;
                try { up = standing != null && standing(e.Id); } catch (Exception) { up = false; }
#if COOP_MUT
                if (Mut.On("rejoinunits_dead_too")) up = true;
#endif
                if (!up) { _byId.Remove(e.Id); gone++; continue; }
                list.Add(e);
            }
            list.Sort((a, b) => a.Order.CompareTo(b.Order));
            if (list.Count > MaxResend) list.RemoveRange(0, list.Count - MaxResend);
            var result = new List<Resend>(list.Count);
            foreach (Entry e in list) result.Add(new Resend { Id = e.Id, Topic = e.Topic, Values = new Dictionary<string, string>(e.Values) });
            return result;
        }

        public void Clear() { _byId.Clear(); }
    }
}
