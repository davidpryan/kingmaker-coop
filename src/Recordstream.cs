using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace KingmakerCoop
{
    /// <summary>
    /// Step S4 of docs/research/players-architecture.md: one keyed record stream from the host to every joined copy.
    /// A record is (type, key, payload), all short strings. The host puts the records it wants every copy to have; each
    /// player gets the changes since the last frame that player acknowledged (or the whole set, a keyframe, when there is
    /// none or it is too old). Players on the same base share one encoded message (the efficiency review's "one delta per
    /// distinct ack baseline", docs/design/efficiency.md). Game-free; Snapdelta (units, binary) stays as it is, and other
    /// state registers here as record types instead of getting its own message, dirty check and ack.
    ///
    /// Wire (Game topic "rec.d"): s = frame number, b = base frame (-1: keyframe), r = changed records
    /// "type US key US payload RS ...", x = removed "type US key RS ...". The joined copy answers "rec.ack" {s}, or
    /// "rec.key" when it lacks the base.
    /// </summary>
    public static class Records
    {
        public const string DeltaTopic = "rec.d", AckTopic = "rec.ack", KeyTopic = "rec.key";
        public const string SeqField = "s", BaseField = "b", RowsField = "r", RemovedField = "x";
        public const char Unit = '\u001f', Row = '\u001e';
        /// <summary>A whole set at least this often per player, and when the base is older than this.</summary>
        public const double KeyEverySeconds = 30;
        /// <summary>Frames the host keeps as bases, and a joined copy keeps to rebuild from.</summary>
        public const int KeepFrames = 32;

        /// <summary>A type, key or payload that can travel (no separators).</summary>
        public static bool Plain(string s) { return s != null && s.IndexOf(Unit) < 0 && s.IndexOf(Row) < 0; }

        internal static string Id(string type, string key) { return type + Unit + key; }

        internal static int Int(Dictionary<string, string> v, string f, int dflt)
        {
            string t; int n;
            return v != null && v.TryGetValue(f, out t) && int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : dflt;
        }
    }

    /// <summary>The host's side of the record stream.</summary>
    public sealed class RecordHost
    {
        readonly Dictionary<string, string> _now = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly SortedDictionary<int, Dictionary<string, string>> _frames = new SortedDictionary<int, Dictionary<string, string>>();
        readonly Dictionary<int, Link> _links = new Dictionary<int, Link>();
        readonly Dictionary<string, Dictionary<string, string>> _encoded = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);   // "base>seq" -> message
        int _seq, _version, _frameVersion = -1;

        sealed class Link { public int Base = -1; public int SentSeq = -1; public double KeyAt = -1000; public bool Asked; }

        /// <summary>Messages made and messages shared by several players on the same base (counters for the reports).</summary>
        public int Made { get; private set; }
        public int Shared { get; private set; }
        public int Keyframes { get; private set; }
        /// <summary>Keyframes sent because the player asked (rec.key: it lacked a delta's base, a record went missing).</summary>
        public int AskedKeyframes { get; private set; }
        /// <summary>Keyframes sent before the 30 s one was due because the player's base was older than the kept frames
        /// (a player behind: its acks stopped while the host made more than KeepFrames frames).</summary>
        public int BehindKeyframes { get; private set; }
        public int Count { get { return _now.Count; } }

        /// <summary>Sets a record; false when a part cannot travel.</summary>
        public bool Put(string type, string key, string payload)
        {
            if (!Records.Plain(type) || !Records.Plain(key) || !Records.Plain(payload ?? "") || string.IsNullOrEmpty(type) || string.IsNullOrEmpty(key)) return false;
            string id = Records.Id(type, key), was;
            payload = payload ?? "";
            if (_now.TryGetValue(id, out was) && was == payload) return true;
            _now[id] = payload; _version++;
            return true;
        }

        public bool Remove(string type, string key)
        {
            if (!_now.Remove(Records.Id(type, key))) return false;
            _version++;
            return true;
        }

        /// <summary>Makes the records of one type exactly these (key -> payload): the others of that type are removed.</summary>
        public void SetType(string type, IEnumerable<KeyValuePair<string, string>> rows)
        {
            var keep = new HashSet<string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> kv in rows) if (Put(type, kv.Key, kv.Value)) keep.Add(kv.Key);
            string prefix = type + Records.Unit;
            foreach (string id in _now.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList())
                if (!keep.Contains(id.Substring(prefix.Length))) { _now.Remove(id); _version++; }
        }

        public void Drop(int player) { _links.Remove(player); }
        public void ForceKey(int player) { Link l; if (_links.TryGetValue(player, out l)) { l.Base = -1; l.KeyAt = -1000; l.Asked = true; } }
        public void Clear() { _now.Clear(); _frames.Clear(); _links.Clear(); _encoded.Clear(); _version++; }

        /// <summary>The player has frame seq: it can be the base of what follows.</summary>
        public void Ack(int player, int seq)
        {
            Link l;
            if (!_links.TryGetValue(player, out l) || !_frames.ContainsKey(seq) || seq <= l.Base) return;
            l.Base = seq;
        }

        int Frame()
        {
            if (_frameVersion == _version && _frames.ContainsKey(_seq)) return _seq;
            _seq++;
            _frames[_seq] = new Dictionary<string, string>(_now, StringComparer.Ordinal);
            _frameVersion = _version;
            while (_frames.Count > Records.KeepFrames) _frames.Remove(_frames.Keys.First());
            if (_encoded.Count > 64) _encoded.Clear();
            return _seq;
        }

        /// <summary>
        /// What to send this player now, or null (nothing new, and its keyframe is not due). The same dictionary is
        /// handed to every player on the same base and frame: do not change it.
        /// </summary>
        public Dictionary<string, string> MakeFor(int player, double now)
        {
            Link l;
            if (!_links.TryGetValue(player, out l)) { l = new Link(); _links[player] = l; }
            bool keyDue = now - l.KeyAt >= Records.KeyEverySeconds;
            int seq = Frame();
            if (seq == l.SentSeq && !keyDue) return null;
            int b = keyDue || !_frames.ContainsKey(l.Base) ? -1 : l.Base;
            if (b == -1)
            {
                if (l.Asked) AskedKeyframes++;
                else if (!keyDue && l.Base >= 0) BehindKeyframes++;   // a base it had aged out (one that never acked is not behind)
                l.KeyAt = now; l.Asked = false; Keyframes++;
            }
            l.SentSeq = seq;
            string cacheKey = b.ToString(CultureInfo.InvariantCulture) + ">" + seq.ToString(CultureInfo.InvariantCulture);
            Dictionary<string, string> msg;
            if (_encoded.TryGetValue(cacheKey, out msg)) { Shared++; return msg; }
            msg = Encode(seq, b, b == -1 ? null : _frames[b], _frames[seq]);
            _encoded[cacheKey] = msg;
            Made++;
            return msg;
        }

        static Dictionary<string, string> Encode(int seq, int b, Dictionary<string, string> from, Dictionary<string, string> to)
        {
            var r = new StringBuilder(); var x = new StringBuilder();
            foreach (KeyValuePair<string, string> kv in to)
            {
                string was;
                if (from != null && from.TryGetValue(kv.Key, out was) && was == kv.Value) continue;
                r.Append(kv.Key).Append(Records.Unit).Append(kv.Value).Append(Records.Row);
            }
            if (from != null) foreach (string id in from.Keys) if (!to.ContainsKey(id)) x.Append(id).Append(Records.Row);
            return new Dictionary<string, string>
            {
                { Records.SeqField, seq.ToString(CultureInfo.InvariantCulture) }, { Records.BaseField, b.ToString(CultureInfo.InvariantCulture) },
                { Records.RowsField, r.ToString() }, { Records.RemovedField, x.ToString() }
            };
        }
    }

    /// <summary>A joined copy's side: rebuilds the host's records from keyframes and deltas.</summary>
    public sealed class RecordReplica
    {
        readonly SortedDictionary<int, Dictionary<string, string>> _frames = new SortedDictionary<int, Dictionary<string, string>>();
        Dictionary<string, string> _now = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>The frame the records are at (-1: none yet).</summary>
        public int Seq { get; private set; } = -1;
        public int Applied { get; private set; }
        public int Missing { get; private set; }

        public enum Result { Applied, Old, NeedKey }

        public Result Apply(Dictionary<string, string> v)
        {
            int seq = Records.Int(v, Records.SeqField, -1), b = Records.Int(v, Records.BaseField, -2);
            if (seq < 0 || b < -1) return Result.Old;
            if (_frames.ContainsKey(seq)) return Result.Old;
            Dictionary<string, string> next;
            if (b == -1) next = new Dictionary<string, string>(StringComparer.Ordinal);
            else
            {
                Dictionary<string, string> basis;
                if (!_frames.TryGetValue(b, out basis)) { Missing++; return Result.NeedKey; }
                next = new Dictionary<string, string>(basis, StringComparer.Ordinal);
            }
            string text;
            if (v.TryGetValue(Records.RemovedField, out text) && !string.IsNullOrEmpty(text))
                foreach (string id in text.Split(Records.Row)) if (id.Length > 0) next.Remove(id);
            if (v.TryGetValue(Records.RowsField, out text) && !string.IsNullOrEmpty(text))
                foreach (string row in text.Split(Records.Row))
                {
                    int a = row.IndexOf(Records.Unit);
                    int c = a < 0 ? -1 : row.IndexOf(Records.Unit, a + 1);
                    if (c < 0) continue;
                    next[row.Substring(0, c)] = row.Substring(c + 1);
                }
            _frames[seq] = next;
            while (_frames.Count > Records.KeepFrames) _frames.Remove(_frames.Keys.First());
            if (seq > Seq) { Seq = seq; _now = next; }
            Applied++;
            return Result.Applied;
        }

        /// <summary>The records of one type, key -> payload.</summary>
        public Dictionary<string, string> OfType(string type)
        {
            string prefix = type + Records.Unit;
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> kv in _now)
                if (kv.Key.StartsWith(prefix, StringComparison.Ordinal)) d[kv.Key.Substring(prefix.Length)] = kv.Value;
            return d;
        }

        public void Clear() { _frames.Clear(); _now = new Dictionary<string, string>(StringComparer.Ordinal); Seq = -1; }
    }
}
