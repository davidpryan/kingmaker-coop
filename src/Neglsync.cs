using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The negative-levels part (src/Game/GameBridge.Neglsync.cs) belongs to the switch "neglsync" (see OwnerPart).</summary>
        static readonly OwnerPart NeglsyncOwners = new OwnerPart(FeatureSwitches.NeglSync, "src/Neglsync.cs")
            .Files("GameBridge.Neglsync.cs");
    }

    /// <summary>
    /// Thread "neglsync" (switch "neglsync", both copies), free of game types. PC runs q944-2 and q940x002/x003
    /// (2026-12-10, scenarios energy-drain and reload-state): the host's character had 1 negative level, the joined
    /// copy 0. The corrections copied the host's NegativeLevelsBuff (MatchBuffs), but a negative level is not that
    /// buff: it is an entry of UnitPartNegativeLevels, and the part puts the buff on and sets its penalty
    /// (NegativeLevelComponent.Apply(count)). The copied buff had no entry behind it, so it gave no penalty and the
    /// count stayed 0 (the state check's info.party.&lt;who&gt;.negl is report-only, so nothing corrected it).
    ///
    /// The host's game is the truth: once a second the host looks at every unit's negative levels, split into permanent
    /// and not permanent (Temporary and SaveOrBecamePermanent), with the longest seconds left of the latter. It sends a
    /// unit's line when it changes, party members again every <see cref="Abil.ResendSeconds"/>, and every line again
    /// when a player arrives or loads (lesson 8: a third or fourth player). A unit with none is "" (an enemy that never
    /// had any costs nothing; one whose levels went is sent "" once). A joined copy keeps the host's last line per unit
    /// and, when its own count differs from it in two looks in a row (a line still on its way is not fought), adds or
    /// takes levels through the game's own part. While the switch is on, MatchBuffs leaves the negative-levels buff to
    /// the part on both copies (the host does not send it, a joined copy neither adds nor removes it).
    /// </summary>
    public sealed class Neglsync
    {
        public const string Topic = "neglsync";
        public const double TickSeconds = 1;
        /// <summary>Tries for one host line on one unit that leave the count where it was (the game refuses: a dead unit,
        /// an immunity) before this copy gives up on that line until the host's line changes.</summary>
        public const int MaxTries = 3;
        /// <summary>Most levels added or taken in one go (a unit has far fewer in play; a bad line cannot loop).</summary>
        public const int MaxStep = 40;

        /// <summary>One unit's levels: permanent, not permanent, and the longest seconds left of the latter (0: none or endless).</summary>
        public struct Levels
        {
            public int Permanent, Temporary, Seconds;
            public Levels(int permanent, int temporary, int seconds) { Permanent = Math.Max(0, permanent); Temporary = Math.Max(0, temporary); Seconds = Math.Max(0, seconds); }
            public int Count { get { return Permanent + Temporary; } }
            public bool Same(Levels o) { return Permanent == o.Permanent && Temporary == o.Temporary; }
            public override string ToString() { return Permanent + " permanent, " + Temporary + " temporary"; }
        }

        /// <summary>The line compared for "changed": "" for none, else "permanent,temporary".</summary>
        public static string Line(Levels l)
        {
            if (l.Count == 0) return "";
            return l.Permanent.ToString(CultureInfo.InvariantCulture) + "," + l.Temporary.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>The value sent: the line, with ",seconds" when there are temporary levels with an end.</summary>
        public static string Value(Levels l)
        {
            string line = Line(l);
            if (line == "" || l.Temporary == 0 || l.Seconds <= 0) return line;
            return line + "," + l.Seconds.ToString(CultureInfo.InvariantCulture);
        }

        static bool Small(string s, out int n)
        {
            n = 0;
            if (string.IsNullOrEmpty(s) || s.Length > 9) return false;
            return int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out n);
        }

        /// <summary>A sent value back; "" is none. False for anything else (then nothing changes).</summary>
        public static bool TryParse(string v, out Levels l)
        {
            l = new Levels();
            if (v == null) return false;
            if (v == "") return true;
            string[] p = v.Split(',');
            if (p.Length < 2 || p.Length > 3) return false;
            int perm, temp, secs = 0;
            if (!Small(p[0], out perm) || !Small(p[1], out temp)) return false;
            if (p.Length == 3 && !Small(p[2], out secs)) return false;
            if (perm > MaxStep || temp > MaxStep) return false;
            l = new Levels(perm, temp, secs);
            return true;
        }

        // ---- host
        /// <summary>One unit as the host sees it.</summary>
        public struct HostUnit
        {
            public string Id; public bool Party; public Levels Levels;
            public HostUnit(string id, bool party, Levels levels) { Id = id; Party = party; Levels = levels; }
        }

        readonly AbilTable _sent = new AbilTable();
        int _sentPoint = -1;
        public int Sent { get; private set; }

        /// <summary>
        /// Host, once a second with two or more players: the lines to send now (unit id = value), or null. `units` is
        /// every unit looked at this second; `resendPoint` is Session.ResendPoint (a player arrived or loaded: all again).
        /// </summary>
        public Dictionary<string, string> HostLook(double now, int resendPoint, IEnumerable<HostUnit> units)
        {
            if (resendPoint != _sentPoint) { _sentPoint = resendPoint; _sent.Forget(); }
            var here = new HashSet<string>(StringComparer.Ordinal);
            Dictionary<string, string> send = null;
            foreach (HostUnit u in units)
            {
                if (string.IsNullOrEmpty(u.Id) || !here.Add(u.Id)) continue;
                if (!_sent.Due(u.Id, Line(u.Levels), u.Party, now)) continue;
                if (send == null) send = new Dictionary<string, string>(StringComparer.Ordinal);
                send[u.Id] = Value(u.Levels);
            }
            _sent.Trim(here);
            if (send != null) Sent++;
            return send;
        }

        // ---- joined copy
        readonly Dictionary<string, Levels> _host = new Dictionary<string, Levels>(StringComparer.Ordinal);
        readonly Dictionary<string, string> _seen = new Dictionary<string, string>(StringComparer.Ordinal);   // unit -> "here|host" seen at the last look
        readonly Dictionary<string, int> _tries = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<string, string> _triedSig = new Dictionary<string, string>(StringComparer.Ordinal);   // unit -> the difference the tries count
        public int Received { get; private set; }
        public int Bad { get; private set; }
        public int Fixes { get; private set; }
        public int GaveUp { get; private set; }

        /// <summary>The units the host has sent a line for (a joined copy looks at these only).</summary>
        public ICollection<string> Units { get { return _host.Keys; } }

        /// <summary>The host's last line for a unit (false: none sent).</summary>
        public bool HostHas(string id, out Levels l) { return _host.TryGetValue(id ?? "", out l); }

        /// <summary>Joined copy: the host's message. Returns how many lines were read; an unreadable line is left out.</summary>
        public int OnMessage(Dictionary<string, string> v)
        {
            if (v == null) return 0;
            int read = 0;
            foreach (var kv in v)
            {
                Levels l;
                if (string.IsNullOrEmpty(kv.Key) || !TryParse(kv.Value, out l)) { Bad++; continue; }
                Levels old;
                if (!_host.TryGetValue(kv.Key, out old) || !old.Same(l)) { _tries.Remove(kv.Key); _triedSig.Remove(kv.Key); }   // a new host line: try again
                _host[kv.Key] = l;
                read++;
            }
            if (read > 0) Received++;
            return read;
        }

        /// <summary>What a joined copy does to one unit now.</summary>
        public sealed class Plan
        {
            public int AddPermanent, AddTemporary, RemovePermanent, RemoveTemporary;
            /// <summary>Seconds for added temporary levels (0: no end).</summary>
            public int Seconds;
            public Levels Host, Here;
            public bool Any { get { return AddPermanent + AddTemporary + RemovePermanent + RemoveTemporary > 0; } }
            public override string ToString()
            {
                var parts = new List<string>();
                if (RemoveTemporary > 0) parts.Add("took " + RemoveTemporary + " temporary");
                if (RemovePermanent > 0) parts.Add("took " + RemovePermanent + " permanent");
                if (AddPermanent > 0) parts.Add("added " + AddPermanent + " permanent");
                if (AddTemporary > 0) parts.Add("added " + AddTemporary + " temporary" + (Seconds > 0 ? " (" + Seconds + " s left)" : ""));
                return string.Join(", ", parts.ToArray());
            }
        }

        /// <summary>The steps that turn `here` into `host`: temporary levels taken first (they cost nothing to give back).</summary>
        public static Plan Steps(Levels here, Levels host)
        {
            var p = new Plan { Host = host, Here = here, Seconds = host.Seconds };
            if (here.Temporary > host.Temporary) p.RemoveTemporary = Math.Min(MaxStep, here.Temporary - host.Temporary);
            if (here.Permanent > host.Permanent) p.RemovePermanent = Math.Min(MaxStep, here.Permanent - host.Permanent);
            if (host.Permanent > here.Permanent) p.AddPermanent = Math.Min(MaxStep, host.Permanent - here.Permanent);
            if (host.Temporary > here.Temporary) p.AddTemporary = Math.Min(MaxStep, host.Temporary - here.Temporary);
            return p;
        }

        /// <summary>
        /// Joined copy, once a second per unit the host has a line for: the steps to take now, or null. A difference is
        /// acted on when the same difference was seen at the last look too; after <see cref="MaxTries"/> tries that change
        /// nothing for one host line this copy stops until the host's line changes.
        /// </summary>
        public Plan ClientLook(string id, Levels here)
        {
            Levels host;
            if (string.IsNullOrEmpty(id) || !_host.TryGetValue(id, out host)) return null;
            if (here.Same(host)) { _seen.Remove(id); _tries.Remove(id); _triedSig.Remove(id); return null; }
            string sig = Line(here) + "|" + Line(host);
            string last;
            bool twice = _seen.TryGetValue(id, out last) && last == sig;
#if COOP_MUT
            if (Mut.On("neglsync_no_wait")) twice = true;
#endif
            _seen[id] = sig;
            if (!twice) return null;
            int tries;
            string tried;
            if (!_triedSig.TryGetValue(id, out tried) || tried != sig) { _triedSig[id] = sig; _tries.Remove(id); }   // another difference: tries count afresh
            _tries.TryGetValue(id, out tries);
            if (tries > MaxTries) return null;
            if (tries == MaxTries) { _tries[id] = MaxTries + 1; GaveUp++; return null; }
            _tries[id] = tries + 1;
            _seen.Remove(id);   // the next look starts afresh after this change
            Fixes++;
            return Steps(here, host);
        }

        /// <summary>A unit this copy cannot find: forget its waiting difference.</summary>
        public void Missing(string id) { if (id != null) _seen.Remove(id); }

        /// <summary>A new session, or none.</summary>
        public void Reset()
        {
            _sent.Forget(); _sentPoint = -1; Sent = 0;
            _host.Clear(); _seen.Clear(); _tries.Clear(); _triedSig.Clear(); Received = 0; Bad = 0; Fixes = 0; GaveUp = 0;
        }
    }

    public static partial class Topicdrift
    {
        static readonly TopicPart NeglsyncTopics = new TopicPart("src/Neglsync.cs").Add(
            T(Neglsync.Topic, TopicKind.State).Resent(Abil.ResendSeconds));
    }
}
