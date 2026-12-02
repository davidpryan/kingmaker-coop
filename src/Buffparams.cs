using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// Issue #366 (switch "buffparams"), free of game types. A buff a joined copy copies from the host's buff list
    /// (MatchBuffs) was added with BuffCollection.AddBuff(blueprint, caster, duration, abilityParams), whose IL (2.1.7b)
    /// never reads abilityParams: the new context has no parent, so its Params are AbilityParams.Empty (caster level 1,
    /// spell level 1, DC 11). The host now sends, per unit and buff blueprint, the caster level, DC and spell level of
    /// its own buff when they are not those defaults ("buff.params"), once and again only when they change; the joined
    /// copy adds the copied buff under a parent context that carries them.
    /// </summary>
    public static class Buffparams
    {
        public const string Topic = "buff.params";
        /// <summary>AbilityParams' constructor (2.1.7b): CasterLevel 1, SpellLevel 1, DC 11.</summary>
        public const int DefaultCasterLevel = 1, DefaultSpellLevel = 1, DefaultDC = 11;
        public const int MaxPerMessage = 64;
        /// <summary>Entries kept on each side before the table is emptied (the host then sends again what it sees).</summary>
        public const int MaxKept = 4096;

        public struct Entry
        {
            public string UnitId, BuffGuid;
            public int CasterLevel, DC, SpellLevel;
        }

        public static bool IsDefault(int casterLevel, int dc, int spellLevel)
        {
            return casterLevel == DefaultCasterLevel && dc == DefaultDC && spellLevel == DefaultSpellLevel;
        }

        /// <summary>Values a real buff can have; anything else is not sent and not taken.</summary>
        public static bool Plausible(int casterLevel, int dc, int spellLevel)
        {
            return casterLevel >= 0 && casterLevel <= 100 && dc >= 0 && dc <= 200 && spellLevel >= 0 && spellLevel <= 20;
        }

        public static string Pack(int casterLevel, int dc, int spellLevel)
        {
            return casterLevel.ToString(CultureInfo.InvariantCulture) + "," + dc.ToString(CultureInfo.InvariantCulture) + "," + spellLevel.ToString(CultureInfo.InvariantCulture);
        }

        public static bool Unpack(string s, out int casterLevel, out int dc, out int spellLevel)
        {
            casterLevel = DefaultCasterLevel; dc = DefaultDC; spellLevel = DefaultSpellLevel;
            if (string.IsNullOrEmpty(s)) return false;
            string[] p = s.Split(',');
            if (p.Length != 3) return false;
            int cl, d, sl;
            if (!int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out cl)) return false;
            if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out d)) return false;
            if (!int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out sl)) return false;
            if (!Plausible(cl, d, sl)) return false;
            casterLevel = cl; dc = d; spellLevel = sl;
            return true;
        }

        public static Dictionary<string, string> Encode(IList<Entry> entries, int start, int count)
        {
            var v = new Dictionary<string, string>();
            int n = 0;
            for (int i = start; i < entries.Count && n < count; i++, n++)
            {
                Entry e = entries[i];
                string k = n.ToString(CultureInfo.InvariantCulture);
                v["u" + k] = e.UnitId ?? "";
                v["b" + k] = e.BuffGuid ?? "";
                v["p" + k] = Pack(e.CasterLevel, e.DC, e.SpellLevel);
            }
            v["n"] = n.ToString(CultureInfo.InvariantCulture);
            return v;
        }

        /// <summary>The entries of one message; an entry that cannot be read is left out (bad counts it).</summary>
        public static List<Entry> Decode(Dictionary<string, string> v, out int bad)
        {
            var list = new List<Entry>();
            bad = 0;
            string ns; int n;
            if (v == null || !v.TryGetValue("n", out ns) || !int.TryParse(ns, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) || n < 0 || n > MaxPerMessage) { bad = 1; return list; }
            for (int i = 0; i < n; i++)
            {
                string k = i.ToString(CultureInfo.InvariantCulture), u, b, p;
                int cl, dc, sl;
                if (!v.TryGetValue("u" + k, out u) || string.IsNullOrEmpty(u) || !v.TryGetValue("b" + k, out b) || string.IsNullOrEmpty(b)
                    || !v.TryGetValue("p" + k, out p) || !Unpack(p, out cl, out dc, out sl)) { bad++; continue; }
                list.Add(new Entry { UnitId = u, BuffGuid = b, CasterLevel = cl, DC = dc, SpellLevel = sl });
            }
            return list;
        }

        public static string Key(string unitId, string buffGuid) { return unitId + "|" + buffGuid; }
    }

    /// <summary>
    /// Host: what was last sent per unit and buff. Note() gathers an entry when the buff's numbers differ from what the
    /// joined copies were last told (nothing told counts as the defaults), so each buff is sent once, and again only
    /// when its numbers change (also back to the defaults, so the joined copy forgets the old ones).
    /// </summary>
    public sealed class BuffparamsHost
    {
        // unit id -> buff guid -> Code(numbers): looked up without making strings, as Note runs for every listed buff 4 times a second
        readonly Dictionary<string, Dictionary<string, int>> _sent = new Dictionary<string, Dictionary<string, int>>();
        readonly List<Buffparams.Entry> _pending = new List<Buffparams.Entry>();
        int _kept;
        public int Noted, Sent;

        static int Code(int casterLevel, int dc, int spellLevel) { return (casterLevel * 1000 + dc) * 100 + spellLevel; }

        public void Note(string unitId, string buffGuid, int casterLevel, int dc, int spellLevel)
        {
            if (string.IsNullOrEmpty(unitId) || string.IsNullOrEmpty(buffGuid) || !Buffparams.Plausible(casterLevel, dc, spellLevel)) return;
            int now = Code(casterLevel, dc, spellLevel), before;
            Dictionary<string, int> buffs;
            if (!_sent.TryGetValue(unitId, out buffs)) buffs = null;
            if (buffs == null || !buffs.TryGetValue(buffGuid, out before)) before = Code(Buffparams.DefaultCasterLevel, Buffparams.DefaultDC, Buffparams.DefaultSpellLevel);
            if (before == now) return;
            if (_kept >= Buffparams.MaxKept) { _sent.Clear(); _kept = 0; buffs = null; }   // sent again when seen again: harmless
            if (buffs == null) _sent[unitId] = buffs = new Dictionary<string, int>();
            if (!buffs.ContainsKey(buffGuid)) _kept++;
            buffs[buffGuid] = now;
            for (int i = 0; i < _pending.Count; i++)
                if (_pending[i].UnitId == unitId && _pending[i].BuffGuid == buffGuid) { _pending.RemoveAt(i); break; }
            _pending.Add(new Buffparams.Entry { UnitId = unitId, BuffGuid = buffGuid, CasterLevel = casterLevel, DC = dc, SpellLevel = spellLevel });
            Noted++;
        }

        /// <summary>The messages to send now (at most MaxPerMessage entries each); empties the list.</summary>
        public List<Dictionary<string, string>> Take()
        {
            var messages = new List<Dictionary<string, string>>();
            for (int i = 0; i < _pending.Count; i += Buffparams.MaxPerMessage)
                messages.Add(Buffparams.Encode(_pending, i, Buffparams.MaxPerMessage));
            Sent += _pending.Count;
            _pending.Clear();
            return messages;
        }

        public int Pending { get { return _pending.Count; } }

        /// <summary>A new joiner or a load: everything is sent again.</summary>
        public void Clear() { _sent.Clear(); _pending.Clear(); _kept = 0; }
    }

    /// <summary>Joined copy: the host's numbers per unit and buff.</summary>
    public sealed class BuffparamsTable
    {
        readonly Dictionary<string, Buffparams.Entry> _byKey = new Dictionary<string, Buffparams.Entry>();
        public int Received, Bad;

        public void Put(IList<Buffparams.Entry> entries, int bad)
        {
            Bad += bad;
            foreach (Buffparams.Entry e in entries)
            {
                Received++;
                string key = Buffparams.Key(e.UnitId, e.BuffGuid);
                if (Buffparams.IsDefault(e.CasterLevel, e.DC, e.SpellLevel)) { _byKey.Remove(key); continue; }
                if (!_byKey.ContainsKey(key) && _byKey.Count >= Buffparams.MaxKept) _byKey.Clear();
                _byKey[key] = e;
            }
        }

        /// <summary>The host's numbers for this unit's buff; false when the host sent none (they are the defaults).</summary>
        public bool TryGet(string unitId, string buffGuid, out Buffparams.Entry entry)
        {
            entry = default(Buffparams.Entry);
            if (string.IsNullOrEmpty(unitId) || string.IsNullOrEmpty(buffGuid)) return false;
            return _byKey.TryGetValue(Buffparams.Key(unitId, buffGuid), out entry);
        }

        public int Count { get { return _byKey.Count; } }
        public void Clear() { _byKey.Clear(); }
    }
}
