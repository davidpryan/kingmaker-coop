using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "clog" (issue #91, step 1 of #41): the host's attack, damage, healing, saving-throw and skill-check
    /// results, sent in batches ("clog.batch") and written into a joined player's combat log. This file is the
    /// game-free part: one entry, the batch text, the queue with its cap, and the English line per kind.
    /// Display only: nothing here changes a rule or the state of either copy.
    /// </summary>
    public sealed class ClogEntry
    {
        /// <summary>Clog.Attack, Damage, Heal, Save or Skill.</summary>
        public char Kind;
        /// <summary>The host's ids: who rolled or acted, and (attack, damage, healing) on whom. "" = nobody.</summary>
        public string From = "", To = "";
        /// <summary>The d20, what was added to it, and the AC or DC it was against (attack, save, skill).</summary>
        public int Roll, Bonus, Against;
        /// <summary>Attack: hit, crit, miss, concealment, mirror or parried. Save and skill: pass or fail.</summary>
        public string Result = "";
        /// <summary>Hit points dealt or healed.</summary>
        public int Amount;
        /// <summary>Save: Fortitude, Reflex or Will. Skill: the game's name of the skill (SkillThievery).</summary>
        public string Stat = "";
    }

    public static class Clog
    {
        public const char Attack = 'A', Damage = 'D', Heal = 'H', Save = 'S', Skill = 'K';
        public const string Topic = "clog.batch";
        /// <summary>Entries in one batch at most; older ones waiting are dropped and counted.</summary>
        public const int Cap = 40;
        /// <summary>Seconds between two batches.</summary>
        public const double FlushSeconds = 0.25;
        public const string Suffix = " - on the host";

        public static bool KnownKind(char kind) { return kind == Attack || kind == Damage || kind == Heal || kind == Save || kind == Skill; }

        static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.IndexOfAny(new[] { ',', ';', '|' }) < 0) return s;
            return s.Replace(",", "").Replace(";", "").Replace("|", "");
        }

        /// <summary>
        /// One batch as text: the unit ids once ("id,id,..."), then '|', then the entries, ';' between them, each
        /// "kind,from,to,roll,bonus,against,result,amount,stat" with from/to as numbers into the id list (-1 = nobody).
        /// </summary>
        public static string Encode(IList<ClogEntry> entries)
        {
            var ids = new List<string>();
            var index = new Dictionary<string, int>();
            var body = new StringBuilder();
            foreach (ClogEntry e in entries)
            {
                if (e == null) continue;
                if (body.Length > 0) body.Append(';');
                body.Append(e.Kind).Append(',').Append(Ref(e.From, ids, index)).Append(',').Append(Ref(e.To, ids, index)).Append(',')
                    .Append(e.Roll.ToString(CultureInfo.InvariantCulture)).Append(',').Append(e.Bonus.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(e.Against.ToString(CultureInfo.InvariantCulture)).Append(',').Append(Clean(e.Result)).Append(',')
                    .Append(e.Amount.ToString(CultureInfo.InvariantCulture)).Append(',').Append(Clean(e.Stat));
            }
            return string.Join(",", ids.ToArray()) + "|" + body;
        }

        static int Ref(string id, List<string> ids, Dictionary<string, int> index)
        {
            id = Clean(id);
            if (id == "") return -1;
            int at;
            if (index.TryGetValue(id, out at)) return at;
            index[id] = ids.Count; ids.Add(id);
            return ids.Count - 1;
        }

        /// <summary>
        /// The entries of a batch. An entry of a kind this build does not know (a newer host) or one that cannot be
        /// read is left out and counted in <paramref name="skipped"/>; the rest is kept.
        /// </summary>
        public static List<ClogEntry> Decode(string text, out int skipped)
        {
            var list = new List<ClogEntry>();
            skipped = 0;
            if (string.IsNullOrEmpty(text)) return list;
            int bar = text.IndexOf('|');
            if (bar < 0) { skipped = 1; return list; }
            string[] ids = bar == 0 ? new string[0] : text.Substring(0, bar).Split(',');
            string body = text.Substring(bar + 1);
            if (body == "") return list;
            foreach (string part in body.Split(';'))
            {
                string[] f = part.Split(',');
                int from, to, roll, bonus, against, amount;
                if (f.Length < 9 || f[0].Length != 1 || !KnownKind(f[0][0])
                    || !Int(f[1], out from) || !Int(f[2], out to) || !Int(f[3], out roll) || !Int(f[4], out bonus) || !Int(f[5], out against) || !Int(f[7], out amount)
                    || from >= ids.Length || to >= ids.Length)
                { skipped++; continue; }
                list.Add(new ClogEntry
                {
                    Kind = f[0][0], From = from < 0 ? "" : ids[from], To = to < 0 ? "" : ids[to],
                    Roll = roll, Bonus = bonus, Against = against, Result = f[6], Amount = amount, Stat = f[8]
                });
            }
            return list;
        }

        static bool Int(string s, out int value) { return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out value); }

        /// <summary>"17+6=23", "5-2=3".</summary>
        public static string Sum(int roll, int bonus)
        {
            return roll + (bonus < 0 ? "-" + (-(long)bonus) : "+" + bonus) + "=" + ((long)roll + bonus);
        }

        /// <summary>"SkillThievery" -> "Thievery", "SkillLoreNature" -> "Lore Nature", "SaveReflex" -> "Reflex".</summary>
        public static string StatName(string stat)
        {
            if (string.IsNullOrEmpty(stat)) return "Check";
            if (stat.StartsWith("Skill", StringComparison.Ordinal) && stat.Length > 5) stat = stat.Substring(5);
            else if (stat.StartsWith("Save", StringComparison.Ordinal) && stat.Length > 4) stat = stat.Substring(4);
            var sb = new StringBuilder();
            for (int i = 0; i < stat.Length; i++)
            {
                if (i > 0 && char.IsUpper(stat[i]) && !char.IsUpper(stat[i - 1])) sb.Append(' ');
                sb.Append(stat[i]);
            }
            return sb.ToString();
        }

        /// <summary>
        /// The line for the combat log, or null for a kind this build does not know. Names: the units' names on this
        /// copy ("someone" when the unit is not known here).
        /// </summary>
        public static string Line(ClogEntry e, string fromName, string toName)
        {
            if (e == null) return null;
            string from = string.IsNullOrEmpty(fromName) ? "someone" : fromName, to = string.IsNullOrEmpty(toName) ? "someone" : toName;
            switch (e.Kind)
            {
                case Attack:
                {
                    string verb = e.Result == "hit" ? "hits" : e.Result == "crit" ? "critically hits" : "misses";
                    string why = e.Result == "concealment" ? ", concealment" : e.Result == "mirror" ? ", a mirror image" : e.Result == "parried" ? ", parried" : "";
                    return Cap1(from) + " " + verb + " " + to + " (" + Sum(e.Roll, e.Bonus) + " vs AC " + e.Against + why + ")" + Suffix;
                }
                case Damage:
                    return Cap1(to) + " takes " + e.Amount + " damage" + (e.From != "" && e.From != e.To ? " from " + from : "") + Suffix;
                case Heal:
                    return Cap1(to) + " is healed for " + e.Amount + (e.From != "" && e.From != e.To ? " by " + from : "") + Suffix;
                case Save:
                    return Cap1(from) + ": " + StatName(e.Stat) + " save " + Sum(e.Roll, e.Bonus) + " vs DC " + e.Against + ", " + (e.Result == "pass" ? "passed" : "failed") + Suffix;
                case Skill:
                    return Cap1(from) + ": " + StatName(e.Stat) + " " + Sum(e.Roll, e.Bonus) + " vs DC " + e.Against + ", " + (e.Result == "pass" ? "passed" : "failed") + Suffix;
            }
            return null;
        }

        static string Cap1(string s) { return s.Length > 0 && char.IsLower(s[0]) ? char.ToUpperInvariant(s[0]) + s.Substring(1) : s; }
    }

    /// <summary>The host's waiting entries: at most Clog.Cap, the oldest dropped first and counted.</summary>
    public sealed class ClogQueue
    {
        readonly List<ClogEntry> _waiting = new List<ClogEntry>();
        double _flushedAt = double.NegativeInfinity;

        /// <summary>Entries ever added, entries dropped because more than the cap were waiting, batches taken.</summary>
        public int Added { get; private set; }
        public int Drops { get; private set; }
        public int Batches { get; private set; }
        public int Waiting { get { return _waiting.Count; } }

        public void Add(ClogEntry e)
        {
            if (e == null || !Clog.KnownKind(e.Kind)) return;
            Added++;
            _waiting.Add(e);
            if (_waiting.Count > Clog.Cap) { Drops += _waiting.Count - Clog.Cap; _waiting.RemoveRange(0, _waiting.Count - Clog.Cap); }
        }

        /// <summary>The waiting entries when a batch is due (something waits and the last one was at least
        /// Clog.FlushSeconds ago), else null.</summary>
        public List<ClogEntry> Take(double now)
        {
            if (_waiting.Count == 0 || now - _flushedAt < Clog.FlushSeconds) return null;
            _flushedAt = now;
            var batch = new List<ClogEntry>(_waiting);
            _waiting.Clear();
            Batches++;
            return batch;
        }

        /// <summary>Nobody is joined any more: nothing waits (not counted as drops).</summary>
        public void Clear() { _waiting.Clear(); }
    }
}
