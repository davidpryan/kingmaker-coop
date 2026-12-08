using System;

namespace KingmakerCoop
{
    /// <summary>
    /// n-edge A5, A6/E6: two joined players ask the host for the same party-wide thing a moment apart (two different
    /// area exits, two different party picks). The host used to carry out both, so the second silently replaced the
    /// first while the first player had been told it was done. Now the host keeps the first choice, and who made it, for
    /// <see cref="HoldSeconds"/>; another player's different choice in that time is refused with a line naming the first.
    /// The same player may change their mind, and the same choice asked twice is answered as before. Game-free; one
    /// instance per kind of choice in the host's GameBridge.
    /// </summary>
    public sealed class Firstclaim
    {
        /// <summary>How long a player's choice stands against another player's different one.</summary>
        public readonly double HoldSeconds;

        string _key = "";
        int _by = -1;
        double _at = -1000;

        public Firstclaim(double holdSeconds) { HoldSeconds = holdSeconds; }

        /// <summary>What was chosen ("" unnamed) and by whom, for the refusal line.</summary>
        public string Name { get; private set; } = "";
        public string Who { get; private set; } = "";

        /// <summary>Host: true if <paramref name="asker"/>'s choice <paramref name="key"/> must be refused (see Name, Who).</summary>
        public bool Refuses(string key, int asker, double now) { return Refuses(key, asker, now, null); }

        /// <summary>Host: as above; with <paramref name="present"/>, a choice of a player who has left since does not
        /// refuse the others in their name (dropasks: nobody is left to protect, and the line would name someone gone).</summary>
        public bool Refuses(string key, int asker, double now, Func<int, bool> present)
        {
            if (_by < 0 || now - _at > HoldSeconds) return false;
#if COOP_MUT
            if (!Mut.On("firstclaim_gone_refuses"))   // twin: a gone player's claim still refuses the others
#endif
            if (present != null && !present(_by)) return false;
            return asker != _by && (key ?? "") != _key;
        }

        /// <summary>Host: a choice was carried out for <paramref name="asker"/>.</summary>
        public void Took(string key, string name, int asker, string who, double now)
        {
            _key = key ?? ""; Name = name ?? ""; _by = asker; Who = string.IsNullOrEmpty(who) ? "another player" : who; _at = now;
        }

        /// <summary>Host: the choice is over (the party left, the area changed).</summary>
        public void Clear() { _by = -1; _key = ""; Name = Who = ""; _at = -1000; }
    }

    /// <summary>
    /// n-edge A4: two players use the same lever, door or button within a round trip. The host ran the object's use
    /// once for each, so a toggling object ended where it started and its triggers fired twice. Now another player's use
    /// of an object the host used for someone else less than <see cref="WindowSeconds"/> ago is not run; the asker is
    /// told who used it. The same player using it again is run as before.
    /// </summary>
    public sealed class Recentuse
    {
        public const double WindowSeconds = 2;
        readonly System.Collections.Generic.Dictionary<string, double> _at = new System.Collections.Generic.Dictionary<string, double>(StringComparer.Ordinal);
        readonly System.Collections.Generic.Dictionary<string, int> _by = new System.Collections.Generic.Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>Host: the player who used <paramref name="key"/> less than WindowSeconds ago if it was not
        /// <paramref name="asker"/>, else -1 (run it).</summary>
        public int UsedBy(string key, int asker, double now)
        {
            double at; int by;
            if (key == null || !_at.TryGetValue(key, out at) || now - at >= WindowSeconds || !_by.TryGetValue(key, out by) || by == asker) return -1;
            return by;
        }

        /// <summary>Host: <paramref name="key"/> was used for <paramref name="asker"/>.</summary>
        public void Used(string key, int asker, double now)
        {
            if (key == null) return;
            if (_at.Count > 64) { foreach (string old in new System.Collections.Generic.List<string>(_at.Keys)) if (now - _at[old] >= WindowSeconds) { _at.Remove(old); _by.Remove(old); } }
            _at[key] = now; _by[key] = asker;
        }
    }
}
