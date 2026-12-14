using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The fact-data part (src/Game/GameBridge.Factdata.cs) belongs to the switch "factdata" (see OwnerPart).</summary>
        static readonly OwnerPart FactdataOwners = new OwnerPart(FeatureSwitches.FactData, "src/Factdata.cs")
            .Files("GameBridge.Factdata.cs");
    }

    /// <summary>
    /// Thread "factdata" (switch "factdata", both copies), free of game types. Found by the never-synced audit of
    /// 2026-12-11 (docs/research/never-synced.md), the same shape as the negative-levels bug (PR 950): the corrections copy
    /// a buff by its blueprint, but some buffs and characters carry numbers of their own that only the game's damage rule
    /// or a cast changes, and a joined copy skips RuleDealDamage.OnTrigger, so on that copy they never move:
    /// - temporary hit points (False Life, Aid, Vampiric Touch, ...): the buff's TemporaryHitPoints* component keeps a
    ///   modifier whose value the host's damage takes down (ModifiableValueTemporaryHitPoints.HandleDamage); a joined copy
    ///   showed the buff's full temporary hit points for its whole duration;
    /// - damage-resistance pools (Stoneskin, Protection from Energy, Resist Energy, ...): AddDamageResistanceBase.m_RemainPool,
    ///   spent by the host's damage (OnSpendPool), full on a joined copy;
    /// - kineticist burn (UnitPartKineticist.AcceptedBurn): taken on each copy's own run of a cast, compared by nothing,
    ///   and it decides on that copy whether a blast can be used at all;
    /// - (second audit) the conditions a grapple or swallow-whole part sets without a buff (see <see cref="HoldCantMove"/>):
    ///   a grappled or swallowed character could still walk and act on a joined copy, and a swallowed one stayed targetable;
    /// - (smaller gaps of the second audit, docs/research/never-synced.md rows 11-16) a copied buff's flags (from a spell,
    ///   not dispellable) and its poison / save-each-round counters, the death mark from stat damage, who has spotted a
    ///   stealthy unit, the ability uses left of units outside the party, party members' alignment and the respecs used.
    ///
    /// The host looks once a second at the party and every unit in combat and sends each unit's values as one line of
    /// "key=value" pairs: "burn", and "&lt;buff guid&gt;.t&lt;n&gt;" / "&lt;buff guid&gt;.p&lt;n&gt;" for the n-th
    /// temporary-hit-points / pool component of that buff (0 when spent, so "spent" and "no such buff" differ). A line is
    /// sent when it changes, party members again every <see cref="Abil.ResendSeconds"/> s, all lines when a player arrives
    /// or loads (lesson 8). A joined copy compares the keys both copies have (a buff only one copy has is MatchBuffs' job)
    /// and, when the same difference is seen two looks running, sets its value to the host's; after
    /// <see cref="MaxTries"/> tries that change nothing it stops until the host's line changes.
    /// </summary>
    public sealed class Factdata
    {
        public const string Topic = "factdata";
        public const double TickSeconds = 1;
        public const int MaxTries = 3;
        /// <summary>Largest value carried (hit points, pools and burn are far below it); a bigger one is a bad line.</summary>
        public const int MaxValue = 100000;
        /// <summary>Most keys on one unit (a bad line cannot grow without end).</summary>
        public const int MaxKeys = 400;
        public const string BurnKey = "burn";
        /// <summary>
        /// Conditions a grapple or swallow-whole part puts on a unit by itself, not through a buff (second audit,
        /// 2026-12-11): UnitPartGrappleTarget.Init adds CantMove, UnitPartGrappleInitiator.Init CantAct and CantMove,
        /// UnitPartSwallowed.Init CantMove, CantAct and State.IsUntargetable. The parts' buffs reach joined copies through
        /// MatchBuffs, the conditions never did. These keys are present (=1) only while held; a missing one is 0.
        /// </summary>
        public const string HoldCantMove = "hold.cm", HoldCantAct = "hold.ca", HoldUntargetable = "hold.ut";
        public static bool IsHoldKey(string key) { return key == HoldCantMove || key == HoldCantAct || key == HoldUntargetable; }

        /// <summary>The key of the n-th temporary-hit-points component of a buff.</summary>
        public static string TempKey(string buffGuid, int n) { return buffGuid + ".t" + n.ToString(CultureInfo.InvariantCulture); }
        /// <summary>The key of the n-th damage-resistance pool component of a buff.</summary>
        public static string PoolKey(string buffGuid, int n) { return buffGuid + ".p" + n.ToString(CultureInfo.InvariantCulture); }

        /// <summary>The key of a buff's flags (<see cref="FlagFromSpell"/> | <see cref="FlagNotDispelable"/>).</summary>
        public static string FlagsKey(string buffGuid) { return buffGuid + ".f0"; }
        /// <summary>The key of the m-th counter of a buff (its components' counter fields in order, see GameBridge.Factdata).</summary>
        public static string CounterKey(string buffGuid, int m) { return buffGuid + ".k" + m.ToString(CultureInfo.InvariantCulture); }
        /// <summary>A unit that has spotted this (stealthy) unit: present (=1) while it has.</summary>
        public static string SpotKey(string unitId) { return SpotPrefix + unitId; }
        /// <summary>
        /// Party members' ability resources too (PC rerun after PR 992, reports, 2026-12-14): Harrim (the host's) had
        /// DestructionDomainBaseResource 2 on the host and 3 on the joined copy after the fights. His Destructive Smite toggle
        /// spends a use on the copy that runs it, the host's; a joined copy only copies the toggle's buff, and castfix sets only
        /// the joined player's own characters. So the host sends every party member's resources, and a joined copy takes them
        /// for the characters it does not own (its own player's uses are spent here first and castfix keeps them).
        /// </summary>
        public const bool HostSendsPartyResources = true;

        /// <summary>Whether a unit's resources are in its line: a unit outside the party always, a party member when asked.</summary>
        public static bool HasResources(bool party, bool partyResources) { return !party || partyResources; }

        /// <summary>A joined copy takes a party member's resources from the host unless this copy's player owns the character.</summary>
        public static bool ClientTakesPartyResources(bool ownedHere) { return !ownedHere; }

        /// <summary>What is left of an ability resource (uses per day) of a unit (outside the party, or see <see cref="HostSendsPartyResources"/>).</summary>
        public static string ResourceKey(string resourceGuid) { return ResourcePrefix + resourceGuid; }
        public const int FlagFromSpell = 1, FlagNotDispelable = 2;
        /// <summary>UnitState.MarkedForDeath (set by stat damage to 0 or below, RuleDealStatDamage): present (=1) while set.</summary>
        public const string MarkKey = "mfd";
        /// <summary>A party member's alignment point (not the main character's: switch alignsync), each axis as round((v + 1) * 10000).</summary>
        public const string AlignX = "al.x", AlignY = "al.y";
        /// <summary>Player.RespecsUsed, on the line of <see cref="PlayerId"/>.</summary>
        public const string RespecsKey = "respecs";
        /// <summary>The line that carries the player's own values instead of a unit's.</summary>
        public const string PlayerId = "#player";
        public const string SpotPrefix = "spot.", ResourcePrefix = "r.";

        public static int AlignValue(float v) { return (int)Math.Round((Math.Max(-1f, Math.Min(1f, v)) + 1f) * 10000f); }
        public static float AlignFloat(int n) { return n / 10000f - 1f; }

        /// <summary>Keys where a missing one counts as 0 (present only while held or set): compared even when only one copy has them.</summary>
        public static bool IsPresenceKey(string key) { return IsHoldKey(key) || key == MarkKey || (key != null && key.StartsWith(SpotPrefix, StringComparison.Ordinal)); }

        /// <summary>What a key names: burn, hold, mark, respecs, align, spot, res, or temp, pool, flags, counter of a buff (null: none).</summary>
        public static string KindOf(string key, out string buffGuid, out int n)
        {
            buffGuid = null; n = 0;
            if (string.IsNullOrEmpty(key)) return null;
            if (key == BurnKey) return "burn";
            if (IsHoldKey(key)) return "hold";
            if (key == MarkKey) return "mark";
            if (key == RespecsKey) return "respecs";
            if (key == AlignX || key == AlignY) return "align";
            if (key.StartsWith(SpotPrefix, StringComparison.Ordinal)) { buffGuid = key.Substring(SpotPrefix.Length); return buffGuid.Length > 0 ? "spot" : null; }
            if (key.StartsWith(ResourcePrefix, StringComparison.Ordinal)) { buffGuid = key.Substring(ResourcePrefix.Length); return buffGuid.Length > 0 ? "res" : null; }
            int dot = key.LastIndexOf('.');
            if (dot <= 0 || dot + 2 >= key.Length) return null;
            char k = key[dot + 1];
            if (k != 't' && k != 'p' && k != 'f' && k != 'k') return null;
            if (!int.TryParse(key.Substring(dot + 2), NumberStyles.None, CultureInfo.InvariantCulture, out n) || n > 99) return null;
            buffGuid = key.Substring(0, dot);
            return k == 't' ? "temp" : k == 'p' ? "pool" : k == 'f' ? "flags" : "counter";
        }

        static bool KeyOk(string key)
        {
            string g; int n;
            if (KindOf(key, out g, out n) == null) return false;
            foreach (char c in key) if (c == ';' || c == '=' || c == ' ') return false;
            return true;
        }

        /// <summary>The line sent and compared: keys sorted, "k=v;k=v"; "" for none.</summary>
        public static string Line(IDictionary<string, int> values)
        {
            if (values == null || values.Count == 0) return "";
            var keys = new List<string>(values.Keys);
            keys.Sort(StringComparer.Ordinal);
            var sb = new StringBuilder();
            foreach (string k in keys)
            {
                if (sb.Length > 0) sb.Append(';');
                sb.Append(k).Append('=').Append(Math.Max(0, values[k]).ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        /// <summary>A sent line back; "" is none. False for anything unreadable (then nothing changes).</summary>
        public static bool TryParse(string line, out Dictionary<string, int> values)
        {
            values = new Dictionary<string, int>(StringComparer.Ordinal);
            if (line == null) return false;
            if (line == "") return true;
            string[] parts = line.Split(';');
            if (parts.Length > MaxKeys) return false;
            foreach (string p in parts)
            {
                int eq = p.IndexOf('=');
                if (eq <= 0) return false;
                string k = p.Substring(0, eq), v = p.Substring(eq + 1);
                int n;
                if (!KeyOk(k) || v.Length == 0 || v.Length > 6 || !int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out n) || n > MaxValue) return false;
                if (values.ContainsKey(k)) return false;
                values[k] = n;
            }
            return true;
        }

        // ---- host
        public struct HostUnit
        {
            public string Id; public bool Party; public IDictionary<string, int> Values;
            public HostUnit(string id, bool party, IDictionary<string, int> values) { Id = id; Party = party; Values = values; }
        }

        readonly AbilTable _sent = new AbilTable();
        int _sentPoint = -1;
        public int Sent { get; private set; }

        /// <summary>Host, once a second with two or more players: the lines to send (unit id = line), or null.</summary>
        public Dictionary<string, string> HostLook(double now, int resendPoint, IEnumerable<HostUnit> units)
        {
            if (resendPoint != _sentPoint) { _sentPoint = resendPoint; _sent.Forget(); }
            var here = new HashSet<string>(StringComparer.Ordinal);
            Dictionary<string, string> send = null;
            foreach (HostUnit u in units)
            {
                if (string.IsNullOrEmpty(u.Id) || !here.Add(u.Id)) continue;
                string line = Line(u.Values);
                if (!_sent.Due(u.Id, line, u.Party, now)) continue;
                if (send == null) send = new Dictionary<string, string>(StringComparer.Ordinal);
                send[u.Id] = line;
            }
            _sent.Trim(here);
            if (send != null) Sent++;
            return send;
        }

        // ---- joined copy
        readonly Dictionary<string, Dictionary<string, int>> _host = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
        readonly Dictionary<string, string> _seen = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly Dictionary<string, int> _tries = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<string, string> _triedSig = new Dictionary<string, string>(StringComparer.Ordinal);
        public int Received { get; private set; }
        public int Bad { get; private set; }
        public int Fixes { get; private set; }
        public int GaveUp { get; private set; }

        public ICollection<string> Units { get { return _host.Keys; } }

        public bool HostHas(string id, out Dictionary<string, int> values) { return _host.TryGetValue(id ?? "", out values); }

        /// <summary>Joined copy: the host's message. Returns how many lines were read.</summary>
        public int OnMessage(Dictionary<string, string> v)
        {
            if (v == null) return 0;
            int read = 0;
            foreach (var kv in v)
            {
                Dictionary<string, int> values;
                if (string.IsNullOrEmpty(kv.Key) || !TryParse(kv.Value, out values)) { Bad++; continue; }
                Dictionary<string, int> old;
                if (!_host.TryGetValue(kv.Key, out old) || Line(old) != Line(values)) { _tries.Remove(kv.Key); _triedSig.Remove(kv.Key); }
                _host[kv.Key] = values;
                read++;
            }
            if (read > 0) Received++;
            return read;
        }

        /// <summary>The values that differ, as the host has them: keys both copies have only.</summary>
        public static Dictionary<string, int> Differences(IDictionary<string, int> here, IDictionary<string, int> host)
        {
            var d = new Dictionary<string, int>(StringComparer.Ordinal);
            if (here == null || host == null) return d;
            var presence = new HashSet<string>(StringComparer.Ordinal);
            foreach (string k in here.Keys) if (IsPresenceKey(k)) presence.Add(k);
            foreach (string k in host.Keys) if (IsPresenceKey(k)) presence.Add(k);
            foreach (string k in presence)
            {
                int a, b;
                here.TryGetValue(k, out a); host.TryGetValue(k, out b);   // presence keys: missing is 0
                if (a != b) d[k] = b;
            }
            foreach (var kv in host)
            {
                if (IsPresenceKey(kv.Key)) continue;
                int mine;
                if (!here.TryGetValue(kv.Key, out mine)) continue;   // a buff only the host has: MatchBuffs adds it first
#if COOP_MUT
                if (Mut.On("factdata_ignore_burn") && kv.Key == BurnKey) continue;
#endif
                if (mine != kv.Value) d[kv.Key] = kv.Value;
            }
            return d;
        }

        /// <summary>
        /// Joined copy, once a second per unit the host has a line for: the values to set now (key = host's value), or
        /// null. Acted on when the same difference was seen at the last look too.
        /// </summary>
        public Dictionary<string, int> ClientLook(string id, IDictionary<string, int> here)
        {
            Dictionary<string, int> host;
            if (string.IsNullOrEmpty(id) || !_host.TryGetValue(id, out host)) return null;
            Dictionary<string, int> diff = Differences(here, host);
            if (diff.Count == 0) { _seen.Remove(id); _tries.Remove(id); _triedSig.Remove(id); return null; }
            var mine = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string k in diff.Keys) { int m; here.TryGetValue(k, out m); mine[k] = m; }
            string sig = Line(mine) + "|" + Line(diff);
            string last;
            bool twice = _seen.TryGetValue(id, out last) && last == sig;
#if COOP_MUT
            if (Mut.On("factdata_no_wait")) twice = true;
#endif
            _seen[id] = sig;
            if (!twice) return null;
            string tried; int tries;
            if (!_triedSig.TryGetValue(id, out tried) || tried != sig) { _triedSig[id] = sig; _tries.Remove(id); }
            _tries.TryGetValue(id, out tries);
            if (tries > MaxTries) return null;
            if (tries == MaxTries) { _tries[id] = MaxTries + 1; GaveUp++; return null; }
            _tries[id] = tries + 1;
            _seen.Remove(id);
            Fixes++;
            return diff;
        }

        public void Missing(string id) { if (id != null) _seen.Remove(id); }

        public void Reset()
        {
            _sent.Forget(); _sentPoint = -1; Sent = 0;
            _host.Clear(); _seen.Clear(); _tries.Clear(); _triedSig.Clear(); Received = 0; Bad = 0; Fixes = 0; GaveUp = 0;
        }
    }

    public static partial class Topicdrift
    {
        static readonly TopicPart FactdataTopics = new TopicPart("src/Factdata.cs").Add(
            T(Factdata.Topic, TopicKind.State).Resent(Abil.ResendSeconds));
    }
}
