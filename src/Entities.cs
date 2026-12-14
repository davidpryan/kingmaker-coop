using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace KingmakerCoop
{
    /// <summary>
    /// The entity table (step S1 of docs/research/players-architecture.md): one place that says, for every unit the
    /// session knows about, which player owns it, which unit made it (a summon's summoner), and who has authority over
    /// it right now. Game-free.
    ///
    /// Owner and authority are separate on purpose: the owner is whose character it is; authority is who decides its
    /// orders at the moment. Without a grant, authority is the owner's. A grant (the host taking over an away or dropped
    /// player's units) changes authority and leaves ownership alone, so handing back is removing the grant. In S1 the
    /// session asks AuthorityOf at its order and equipment checks but sets no grants yet; the leave, rejoin and away
    /// rules move onto grants in a later step.
    ///
    /// Every change of a unit's owner, parent or grant raises that unit's epoch and the table's version, so a later
    /// step can replicate the table as versioned deltas and drop requests made under an older epoch.
    /// </summary>
    public sealed class EntityTable
    {
        /// <summary>How far a chain of summons is followed (a summon of a summon of ...).</summary>
        public const int MaxDepth = 8;

        readonly Dictionary<string, int> _owner = new Dictionary<string, int>();
        readonly Dictionary<string, string> _parent = new Dictionary<string, string>();
        readonly LinkedList<string> _parentOrder = new LinkedList<string>();   // oldest first, for eviction
        readonly Dictionary<string, LinkedListNode<string>> _parentNode = new Dictionary<string, LinkedListNode<string>>();
        readonly Dictionary<string, Grant> _grant = new Dictionary<string, Grant>();
        readonly Dictionary<string, int> _epoch = new Dictionary<string, int>();
        // Units the table no longer tracks (no owner, parent or grant) whose epoch is still kept, oldest first. Their epochs
        // keep a request made before the removal stale, but only for the newest MaxForgotten of them: without a bound every
        // summon of a long session stayed in _epoch after its parent link was evicted (lessons: tables that only grow).
        readonly LinkedList<string> _forgotten = new LinkedList<string>();
        readonly HashSet<string> _forgottenSet = new HashSet<string>();
        /// <summary>Epochs kept for units the table no longer tracks.</summary>
        public const int MaxForgotten = 512;

        struct Grant { public int Player; public string Reason; }

        public EntityTable(int maxParents)
        {
            MaxParents = Math.Max(1, maxParents);
        }

        /// <summary>At most this many parent links are kept; when full, the oldest one is forgotten (not all of them).</summary>
        public int MaxParents { get; private set; }
        /// <summary>Raised by every change; a replica that has this version has the same table.</summary>
        public int Version { get; private set; }
        /// <summary>Parent links forgotten because the table was full.</summary>
        public int Evicted { get; private set; }

        public int OwnerCount { get { return _owner.Count; } }
        public int ParentCount { get { return _parent.Count; } }
        public int GrantCount { get { return _grant.Count; } }

        void Touch(string unit)
        {
            int e;
            _epoch.TryGetValue(unit, out e);
            _epoch[unit] = e + 1;
            Version++;
            if (Tracked(unit) || !_forgottenSet.Add(unit)) return;
            _forgotten.AddLast(unit);
            while (_forgotten.Count > MaxForgotten)
            {
                string oldest = _forgotten.First.Value;
                _forgotten.RemoveFirst(); _forgottenSet.Remove(oldest);
                if (!Tracked(oldest)) _epoch.Remove(oldest);
            }
        }

        bool Tracked(string unit) { return _owner.ContainsKey(unit) || _parent.ContainsKey(unit) || _grant.ContainsKey(unit); }

        /// <summary>Units with an epoch (tracked ones and at most MaxForgotten others).</summary>
        public int EpochCount { get { return _epoch.Count; } }

        /// <summary>The unit's epoch: 0 until something about it changed.</summary>
        public int EpochOf(string unit)
        {
            int e;
            return unit != null && _epoch.TryGetValue(unit, out e) ? e : 0;
        }

        /// <summary>True when epoch is still the unit's current one (a request made under it may be applied).</summary>
        public bool IsCurrent(string unit, int epoch) { return EpochOf(unit) == epoch; }

        // ------------------------------------------------------------ owners

        public bool TryOwner(string unit, out int player)
        {
            player = 0;
            return unit != null && _owner.TryGetValue(unit, out player);
        }

        public void SetOwner(string unit, int player)
        {
            if (unit == null) return;
            int now;
            if (_owner.TryGetValue(unit, out now) && now == player) return;
            _owner[unit] = player;
            Touch(unit);
        }

        public bool RemoveOwner(string unit)
        {
            if (unit == null || !_owner.Remove(unit)) return false;
            Touch(unit);
            return true;
        }

        public void ClearOwners()
        {
            if (_owner.Count == 0) return;
            List<string> units = _owner.Keys.ToList();
            _owner.Clear();   // first, so Touch sees which units are no longer tracked
            foreach (string u in units) Touch(u);
        }

        /// <summary>The units owned directly (not through a summoner) by the player.</summary>
        public List<string> UnitsOwnedBy(int player)
        {
            return _owner.Where(kv => kv.Value == player).Select(kv => kv.Key).ToList();
        }

        public bool AnyOwnedBy(int player) { return _owner.ContainsValue(player); }

        /// <summary>Every direct owner entry (a copy: the table may be changed while it is walked).</summary>
        public List<KeyValuePair<string, int>> Owners() { return _owner.ToList(); }

        // ------------------------------------------------------------ parents (summons)

        /// <summary>
        /// Notes that child was made by parent (a summon by its summoner). False when refused: an empty id, a unit as its
        /// own parent, or a link that would make a loop. When the table is full the oldest link is forgotten.
        /// </summary>
        public bool NoteParent(string child, string parent)
        {
            if (string.IsNullOrEmpty(child) || string.IsNullOrEmpty(parent) || child == parent) return false;
            if (Ancestors(parent).Contains(child)) return false;   // child is already above parent: a loop
            string now;
            if (_parent.TryGetValue(child, out now))
            {
                if (now == parent) return true;
                _parent[child] = parent;
                LinkedListNode<string> node = _parentNode[child];
                _parentOrder.Remove(node); _parentOrder.AddLast(node);
                Touch(child);
                return true;
            }
            while (_parent.Count >= MaxParents && _parentOrder.First != null)
            {
                string oldest = _parentOrder.First.Value;
                _parentOrder.RemoveFirst(); _parentNode.Remove(oldest); _parent.Remove(oldest);
                Evicted++;
                Touch(oldest);
            }
            _parent[child] = parent;
            _parentNode[child] = _parentOrder.AddLast(child);
            Touch(child);
            return true;
        }

        public string ParentOf(string child)
        {
            string p;
            return child != null && _parent.TryGetValue(child, out p) ? p : null;
        }

        public void ClearParents()
        {
            if (_parent.Count == 0) return;
            List<string> units = _parent.Keys.ToList();
            _parent.Clear(); _parentOrder.Clear(); _parentNode.Clear();
            foreach (string u in units) Touch(u);
        }

        /// <summary>The unit's parent, its parent's parent, ... (at most MaxDepth, never the unit itself).</summary>
        List<string> Ancestors(string unit)
        {
            var seen = new List<string>();
            string at = unit;
            for (int i = 0; i < MaxDepth && at != null; i++)
            {
                string p;
                if (!_parent.TryGetValue(at, out p) || p == unit || seen.Contains(p)) break;
                seen.Add(p);
                at = p;
            }
            return seen;
        }

        // ------------------------------------------------------------ resolving

        /// <summary>
        /// The unit's owner: its own entry, else (followParents) the owner of the nearest summoner up the chain that has
        /// one, else fallback (the host).
        /// </summary>
        public int Resolve(string unit, int fallback, bool followParents)
        {
            int owner;
            if (unit == null) return fallback;
            if (_owner.TryGetValue(unit, out owner)) return owner;
            if (!followParents) return fallback;
            foreach (string a in Ancestors(unit))
                if (_owner.TryGetValue(a, out owner)) return owner;
            return fallback;
        }

        /// <summary>
        /// Who decides the unit's orders now: walking from the unit up its summoners, the first grant or owner found
        /// (so a grant over a character covers its summons too), else fallback.
        /// </summary>
        public int AuthorityOf(string unit, int fallback, bool followParents)
        {
            if (unit == null) return fallback;
            var chain = new List<string> { unit };
            if (followParents) chain.AddRange(Ancestors(unit));
            foreach (string u in chain)
            {
                Grant g;
                if (_grant.TryGetValue(u, out g)) return g.Player;
                int owner;
                if (_owner.TryGetValue(u, out owner)) return owner;
            }
            return fallback;
        }

        // ------------------------------------------------------------ grants

        /// <summary>Gives authority over the unit to player (reason for the log), leaving its owner as it is.</summary>
        public void GrantTo(string unit, int player, string reason)
        {
            if (unit == null) return;
            Grant g;
            if (_grant.TryGetValue(unit, out g) && g.Player == player) return;
            _grant[unit] = new Grant { Player = player, Reason = reason ?? "" };
            Touch(unit);
        }

        /// <summary>Authority over the unit goes back to its owner.</summary>
        public bool Revoke(string unit)
        {
            if (unit == null || !_grant.Remove(unit)) return false;
            Touch(unit);
            return true;
        }

        /// <summary>Grants every unit the owner owns directly to player; returns those units.</summary>
        public List<string> GrantAllOf(int owner, int player, string reason)
        {
            List<string> units = UnitsOwnedBy(owner);
            foreach (string u in units) GrantTo(u, player, reason);
            return units;
        }

        /// <summary>Removes the grants over every unit the owner owns directly; returns the units handed back.</summary>
        public List<string> ReturnAllOf(int owner)
        {
            List<string> back = UnitsOwnedBy(owner).Where(u => _grant.ContainsKey(u)).ToList();
            foreach (string u in back) Revoke(u);
            return back;
        }

        public string GrantReason(string unit)
        {
            Grant g;
            return unit != null && _grant.TryGetValue(unit, out g) ? g.Reason : null;
        }

        public void ClearGrants()
        {
            if (_grant.Count == 0) return;
            List<string> units = _grant.Keys.ToList();
            _grant.Clear();
            foreach (string u in units) Touch(u);
        }

        // ------------------------------------------------------------ comparing copies

        /// <summary>
        /// A short fingerprint of the owner entries and grants (not the parent links, which each copy notes when it sees a
        /// summon act): two copies that agree on who owns and controls what have the same digest.
        /// </summary>
        public string Digest()
        {
            var lines = new List<string>();
            foreach (KeyValuePair<string, int> kv in _owner) lines.Add("o " + kv.Key + "=" + kv.Value.ToString(CultureInfo.InvariantCulture));
            foreach (KeyValuePair<string, Grant> kv in _grant) lines.Add("g " + kv.Key + "=" + kv.Value.Player.ToString(CultureInfo.InvariantCulture));
            return Hash(lines);
        }

        /// <summary>
        /// A fingerprint of who owns and who controls each of the given units as resolved (summons followed), in the
        /// given order's sorted form. Copies keep different raw rows (the host keeps only what it assigned, a joined copy
        /// every party slot the host sent), so copies are compared on the units they all know: the party.
        /// </summary>
        public string ResolvedDigest(IEnumerable<string> units, int fallback, bool followParents)
        {
            var lines = new List<string>();
            foreach (string u in units.Where(x => !string.IsNullOrEmpty(x)).Distinct())
                lines.Add(u + "=" + Resolve(u, fallback, followParents).ToString(CultureInfo.InvariantCulture) + "/" + AuthorityOf(u, fallback, followParents).ToString(CultureInfo.InvariantCulture));
            return Hash(lines);
        }

        /// <summary>A short fingerprint of lines, whatever their order.</summary>
        public static string HashLines(List<string> lines) { return Hash(lines); }

        static string Hash(List<string> lines)
        {
            lines.Sort(StringComparer.Ordinal);
            uint h = 2166136261;
            foreach (string line in lines)
            {
                foreach (char c in line) { h ^= c; h *= 16777619; }
                h ^= '\n'; h *= 16777619;
            }
            return h.ToString("x8", CultureInfo.InvariantCulture);
        }

        // ------------------------------------------------------------ sending the table (step S2)

        /// <summary>Field names of the "entity.table" message.</summary>
        public const string VersionField = "v", OwnersField = "o", ParentsField = "p", GrantsField = "g";

        static bool Plain(string id) { return !string.IsNullOrEmpty(id) && id.IndexOfAny(new[] { ';', '=', ':' }) < 0; }

        /// <summary>The whole table as message values (owners, summons, grants, version). Ids with ';', '=' or ':' are left out.</summary>
        public Dictionary<string, string> Encode()
        {
            var o = new StringBuilder(); var p = new StringBuilder(); var g = new StringBuilder();
            foreach (KeyValuePair<string, int> kv in _owner) if (Plain(kv.Key)) o.Append(kv.Key).Append('=').Append(kv.Value.ToString(CultureInfo.InvariantCulture)).Append(';');
            foreach (string child in _parentOrder) { string par = _parent[child]; if (Plain(child) && Plain(par)) p.Append(child).Append('=').Append(par).Append(';'); }
            foreach (KeyValuePair<string, Grant> kv in _grant)
                if (Plain(kv.Key)) g.Append(kv.Key).Append('=').Append(kv.Value.Player.ToString(CultureInfo.InvariantCulture)).Append(':').Append(new string(kv.Value.Reason.Where(ch => ch != ';' && ch != '=' && ch != ':').ToArray())).Append(';');
            return new Dictionary<string, string>
            {
                { VersionField, Version.ToString(CultureInfo.InvariantCulture) },
                { OwnersField, o.ToString() }, { ParentsField, p.ToString() }, { GrantsField, g.ToString() }
            };
        }

        /// <summary>Step S4: the table as record rows of the record stream (src/Recordstream.cs): type "o" owner, "p" summoner, "g" grant ("player:reason").</summary>
        public const string OwnerRows = "o", ParentRows = "p", GrantRows = "g";

        public IEnumerable<KeyValuePair<string, string>> Rows(string type)
        {
            if (type == OwnerRows) return _owner.Select(kv => new KeyValuePair<string, string>(kv.Key, kv.Value.ToString(CultureInfo.InvariantCulture))).ToList();
            if (type == ParentRows) return _parentOrder.Select(c => new KeyValuePair<string, string>(c, _parent[c])).ToList();
            if (type == GrantRows) return _grant.Select(kv => new KeyValuePair<string, string>(kv.Key, kv.Value.Player.ToString(CultureInfo.InvariantCulture) + ":" + kv.Value.Reason)).ToList();
            return new List<KeyValuePair<string, string>>();
        }

        /// <summary>Replaces this table by record rows (a joined copy's replica built from the record stream).</summary>
        public void ReplaceFromRows(Dictionary<string, string> owners, Dictionary<string, string> parents, Dictionary<string, string> grants)
        {
            ClearOwners(); ClearParents(); ClearGrants();
            int n;
            foreach (KeyValuePair<string, string> kv in owners) if (int.TryParse(kv.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) SetOwner(kv.Key, n);
            foreach (KeyValuePair<string, string> kv in parents.OrderBy(k => k.Key, StringComparer.Ordinal)) NoteParent(kv.Key, kv.Value);
            foreach (KeyValuePair<string, string> kv in grants)
            {
                string[] pr = kv.Value.Split(new[] { ':' }, 2);
                if (int.TryParse(pr[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) GrantTo(kv.Key, n, pr.Length > 1 ? pr[1] : "");
            }
        }

        /// <summary>The version a message carries, or -1.</summary>
        public static int VersionIn(Dictionary<string, string> v)
        {
            string text; int n;
            return v != null && v.TryGetValue(VersionField, out text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : -1;
        }

        /// <summary>Replaces this table's owners, summons and grants by what the message says (a joined copy's replica of the host's table).</summary>
        public void ReplaceFrom(Dictionary<string, string> v)
        {
            ClearOwners(); ClearParents(); ClearGrants();
            foreach (string[] pair in Pairs(v, OwnersField)) { int n; if (int.TryParse(pair[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) SetOwner(pair[0], n); }
            foreach (string[] pair in Pairs(v, ParentsField)) NoteParent(pair[0], pair[1]);
            foreach (string[] pair in Pairs(v, GrantsField))
            {
                string[] pr = pair[1].Split(new[] { ':' }, 2);
                int n;
                if (int.TryParse(pr[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) GrantTo(pair[0], n, pr.Length > 1 ? pr[1] : "");
            }
        }

        /// <summary>The summon links a message carries, oldest first.</summary>
        public static List<KeyValuePair<string, string>> ParentsIn(Dictionary<string, string> v)
        {
            return Pairs(v, ParentsField).Select(pair => new KeyValuePair<string, string>(pair[0], pair[1])).ToList();
        }

        static IEnumerable<string[]> Pairs(Dictionary<string, string> v, string field)
        {
            string text;
            if (v == null || !v.TryGetValue(field, out text) || string.IsNullOrEmpty(text)) yield break;
            foreach (string item in text.Split(';'))
            {
                int eq = item.IndexOf('=');
                if (eq <= 0 || eq == item.Length - 1) continue;
                yield return new[] { item.Substring(0, eq), item.Substring(eq + 1) };
            }
        }

        /// <summary>One line for logs and the test bot.</summary>
        public string Summary()
        {
            return "owners=" + _owner.Count.ToString(CultureInfo.InvariantCulture) + " summons=" + _parent.Count.ToString(CultureInfo.InvariantCulture)
                + " grants=" + _grant.Count.ToString(CultureInfo.InvariantCulture) + " version=" + Version.ToString(CultureInfo.InvariantCulture)
                + " evicted=" + Evicted.ToString(CultureInfo.InvariantCulture) + " digest=" + Digest();
        }

        /// <summary>The unit's row for the test bot: owner, authority, parent, epoch.</summary>
        public string Row(string unit, int fallback, bool followParents)
        {
            var b = new StringBuilder();
            b.Append("unit=").Append(unit ?? "(none)");
            b.Append(" owner=").Append(Resolve(unit, fallback, followParents).ToString(CultureInfo.InvariantCulture));
            b.Append(" authority=").Append(AuthorityOf(unit, fallback, followParents).ToString(CultureInfo.InvariantCulture));
            b.Append(" parent=").Append(ParentOf(unit) ?? "-");
            b.Append(" epoch=").Append(EpochOf(unit).ToString(CultureInfo.InvariantCulture));
            return b.ToString();
        }
    }
}
