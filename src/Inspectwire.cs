using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// Issue #384 (switch "inspecthost", both copies), free of game types. Knowledge checks on monsters (what the inspect
    /// tooltip and the enemy info show) are rolled by InspectUnitsManager.TryMakeKnowledgeCheck with each copy's own dice,
    /// and the result is kept in the save as one check value per unit blueprint (UnitInfo.m_CheckValue; the parts shown
    /// follow from it: SetCheck keeps the highest value and unlocks parts up to KnownPartsCount).
    /// Here the host's table is the truth: the host sends each blueprint whose check value rose (and the whole table when
    /// a player joins); a joined copy that has heard from the host rolls no knowledge check of its own and raises its
    /// value for a blueprint to the host's (never lowers it: SetCheck keeps the highest, and the host's save at the next
    /// hand-off brings the host's table anyway).
    /// In the terms of docs/design/host-decisions.md this is a *state* (latest/highest wins, resent), not a decision to
    /// pair: key = unit blueprint, no wait (the joined copy never rolls, it shows nothing new until the host's value
    /// comes), a late value is simply applied. It needs no step of that design.
    /// </summary>
    public sealed class Inspectwire
    {
        public const string Topic = "inspect.known";
        /// <summary>Entries per message at most; the rest go in the next tick.</summary>
        public const int Cap = 64;
        /// <summary>The host's table is looked at this often (seconds).</summary>
        public const double Every = 1.0;
        /// <summary>An empty message every this many seconds, so a joined copy knows the host sends (and a lost one is redone).</summary>
        public const double ResendSeconds = 30;

        // ---- host
        readonly Dictionary<string, int> _sent = new Dictionary<string, int>(StringComparer.Ordinal);
        int _sentPlayers, _sentArrivals;
        double _sentAt = double.NegativeInfinity;
        /// <summary>Host: messages and entries sent so far.</summary>
        public int Sent { get; private set; }
        public int EntriesSent { get; private set; }

        /// <summary>
        /// Host: the message to send now, or null. <paramref name="table"/> is blueprint id to check value (values of 0 or
        /// less are not sent). Sends what rose since it was last sent; all of it again when the number of players rose; an
        /// empty message every <see cref="ResendSeconds"/>. Nothing while alone.
        /// </summary>
        public Dictionary<string, string> HostTick(double now, IDictionary<string, int> table, int players, int arrivals = 0)
        {
            if (players < 2) { _sentPlayers = players; _sentArrivals = arrivals; _sent.Clear(); return null; }
            if (players > _sentPlayers || arrivals != _sentArrivals) _sent.Clear();   // a new player: everything again
            _sentPlayers = players; _sentArrivals = arrivals;
            var keys = new List<string>();
            if (table != null)
                foreach (var kv in table)
                {
                    int was;
                    if (string.IsNullOrEmpty(kv.Key) || kv.Value <= 0) continue;
                    if (_sent.TryGetValue(kv.Key, out was) && was >= kv.Value) continue;
                    keys.Add(kv.Key);
                }
            if (keys.Count == 0 && now - _sentAt < ResendSeconds && now >= _sentAt) return null;
            keys.Sort(StringComparer.Ordinal);   // the same ones first every time
            var msg = new Dictionary<string, string>();
            int n = 0;
            foreach (string k in keys)
            {
                if (n >= Cap) break;
                int v = table[k];
                msg["g" + n.ToString(CultureInfo.InvariantCulture)] = k;
                msg["c" + n.ToString(CultureInfo.InvariantCulture)] = v.ToString(CultureInfo.InvariantCulture);
                _sent[k] = v;
                n++;
            }
            msg["n"] = n.ToString(CultureInfo.InvariantCulture);
            _sentAt = now; Sent++; EntriesSent += n;
            return msg;
        }

        // ---- client
        /// <summary>Client: the host has sent in this session (from then on this copy rolls no knowledge check itself).</summary>
        public bool HostSends { get; private set; }
        public int Received { get; private set; }
        /// <summary>Client: values not yet written into the game (the game was loading, the blueprint was not found yet).</summary>
        public readonly Dictionary<string, int> Pending = new Dictionary<string, int>(StringComparer.Ordinal);
        /// <summary>Client: values written / knowledge checks of its own skipped.</summary>
        public int Applied, Skipped;

        /// <summary>Client: take the host's message. False when it cannot be read (it is then ignored, nothing changes).</summary>
        public bool OnMessage(Dictionary<string, string> v)
        {
            string ns; int n;
            if (v == null || !v.TryGetValue("n", out ns) || !int.TryParse(ns, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) || n < 0 || n > Cap) return false;
            var got = new List<KeyValuePair<string, int>>();
            for (int i = 0; i < n; i++)
            {
                string g, cs; int c;
                string si = i.ToString(CultureInfo.InvariantCulture);
                if (!v.TryGetValue("g" + si, out g) || string.IsNullOrEmpty(g) || !v.TryGetValue("c" + si, out cs)
                    || !int.TryParse(cs, NumberStyles.Integer, CultureInfo.InvariantCulture, out c) || c <= 0) return false;
                got.Add(new KeyValuePair<string, int>(g, c));
            }
            foreach (var kv in got) Merge(Pending, kv.Key, kv.Value);
            HostSends = true; Received++;
            return true;
        }

        /// <summary>Keeps the higher value for a blueprint (what SetCheck does in the game).</summary>
        public static void Merge(Dictionary<string, int> into, string key, int value)
        {
            int was;
            if (!into.TryGetValue(key, out was) || value > was) into[key] = value;
        }

        /// <summary>Client: the host's value is to be written here (it is higher than this copy's).</summary>
        public static bool Raise(int here, int host) { return host > here; }

        /// <summary>Whether this copy leaves a knowledge check to the host: a joined copy whose host decides outcomes, switch on, host heard from.</summary>
        public static bool LeaveToHost(bool client, bool hostDecides, bool switchOn, bool hostSends)
        {
            return client && hostDecides && switchOn && hostSends;
        }

        public void Reset()
        {
            _sent.Clear(); _sentPlayers = 0; _sentArrivals = 0; _sentAt = double.NegativeInfinity; Sent = EntriesSent = 0;
            HostSends = false; Received = 0; Pending.Clear(); Applied = Skipped = 0;
        }
    }
}
