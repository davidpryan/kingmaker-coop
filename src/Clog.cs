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
        /// <summary>#324 item 3 (switch "fizzlehost"): a concentration check; Stat is the spell's blueprint name. Older copies leave it out.</summary>
        public const char Concentration = 'C';
        public const string Topic = "clog.batch";
        /// <summary>Entries in one batch at most; older ones waiting are dropped and counted.</summary>
        public const int Cap = 40;
        /// <summary>Seconds between two batches.</summary>
        public const double FlushSeconds = 0.25;
        public const string Suffix = " - on the host";

        public static bool KnownKind(char kind) { return kind == Attack || kind == Damage || kind == Heal || kind == Save || kind == Skill || kind == Concentration; }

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
                case Concentration:
                    return Cap1(from) + ": concentration " + Sum(e.Roll, e.Bonus) + " vs DC " + e.Against + ", " + (e.Result == "pass" ? "passed" : "failed: " + SpellName(e.Stat) + " is lost") + Suffix;
                case Skill:
                    return Cap1(from) + ": " + StatName(e.Stat) + " " + Sum(e.Roll, e.Bonus) + " vs DC " + e.Against + ", " + (e.Result == "pass" ? "passed" : "failed") + Suffix;
            }
            return null;
        }

        /// <summary>"MagicMissile" -> "Magic Missile"; "a spell" when empty.</summary>
        public static string SpellName(string name) { return string.IsNullOrEmpty(name) ? "a spell" : StatName(name); }

        static string Cap1(string s) { return s.Length > 0 && char.IsLower(s[0]) ? char.ToUpperInvariant(s[0]) + s.Substring(1) : s; }
    }

    /// <summary>
    /// Steps 2 and 3 of #41 (game-free part). Step 2: the floating text a joined copy puts over the target for one of
    /// the host's entries (its own damage and healing rules are skipped there, so the game shows none). Step 3: whether
    /// the joined copy's own attack and save texts, rolled with dice the host ignores, are held back (ClogGate).
    /// </summary>
    public static class ClogFloat
    {
        /// <summary>No floating text, a damage number, a healing number ("+7"), the game's "miss" text for the attack's result.</summary>
        public const char None = '-', Number = 'N', Healed = '+', Avoid = 'V';

        /// <summary>Which floating text an entry gets: damage and healing above 0, and attacks that did not hit
        /// (miss, concealment, mirror, parried; the game shows those over the target too).</summary>
        public static char KindOf(ClogEntry e)
        {
            if (e == null) return None;
            if (e.Kind == Clog.Damage) return e.Amount > 0 ? Number : None;
            if (e.Kind == Clog.Heal) return e.Amount > 0 ? Healed : None;
            if (e.Kind == Clog.Attack) return e.Result == "" || e.Result == "hit" || e.Result == "crit" ? None : Avoid;
            return None;
        }

        /// <summary>The text of a number: "9" for damage, "+7" for healing (the game's own form, UIConsts.GetValueWithSign);
        /// null for the other kinds (the game's own "miss" text is taken from the game).</summary>
        public static string Text(ClogEntry e)
        {
            char k = KindOf(e);
            if (k == Number) return e.Amount.ToString(CultureInfo.InvariantCulture);
            if (k == Healed) return "+" + e.Amount.ToString(CultureInfo.InvariantCulture);
            return null;
        }

        /// <summary>
        /// The game's own test for a floating-text option (CombatTextManager.SettingForbids, 2.1.7b, read from its IL):
        /// the option's DropdownState None (0) forbids, Enemies (1) forbids unless the unit is an enemy, Party (2)
        /// forbids for an enemy, every other value allows.
        /// </summary>
        public static bool Forbidden(int dropdownState, bool enemy)
        {
            switch (dropdownState)
            {
                case 0: return true;
                case 1: return !enemy;
                case 2: return enemy;
                default: return false;
            }
        }
    }

    /// <summary>
    /// Step 3 of #41: a joined copy holds back its own attack line and its own floating attack and save texts (rolled
    /// with this copy's dice, which the host ignores) only while the host is known to send its results: a batch or the
    /// host's heartbeat (an empty batch every HeartbeatSeconds while it listens) came from the same area at most
    /// WindowSeconds ago. A host without the clog thread, or with its switch off, sends nothing, and the local lines stay.
    /// </summary>
    public sealed class ClogGate
    {
        public const double HeartbeatSeconds = 10, WindowSeconds = 25;
        double _heardAt = double.NegativeInfinity;

        /// <summary>Local texts held back, and local texts let through because the host had not been heard from lately.</summary>
        public int Hidden { get; private set; }
        public int LetThrough { get; private set; }
        /// <summary>Of those, attack lines in the combat log only (the bot's "clog-local-attack-lines").</summary>
        public int HiddenLogLines { get; private set; }
        public int LetThroughLogLines { get; private set; }

        /// <summary>A batch (or heartbeat) from the host for this copy's area.</summary>
        public void Heard(double now) { _heardAt = now; }

        /// <summary>The host was heard from within the window.</summary>
        public bool HostSends(double now) { return now - _heardAt <= WindowSeconds && now >= _heardAt; }

        /// <summary>
        /// A local attack or save text is about to be shown. <paramref name="applies"/>: this is a joined copy whose
        /// host decides outcomes and both switches are on (else nothing is counted and the text is shown). True = hold
        /// it back. <paramref name="logLine"/>: the text is the combat-log attack line (else a floating text).
        /// </summary>
        public bool Hides(double now, bool applies, bool logLine)
        {
            if (!applies) return false;
#if COOP_MUT
            if (Mut.On("clog_gate_stale_host") && now >= _heardAt) { Hidden++; if (logLine) HiddenLogLines++; return true; }
#endif
            if (HostSends(now))
            {
                Hidden++; if (logLine) HiddenLogLines++;
                return true;
            }
            LetThrough++; if (logLine) LetThroughLogLines++;
            return false;
        }

        /// <summary>The session ended or the area changed: the host has to be heard from again.</summary>
        public void Forget() { _heardAt = double.NegativeInfinity; }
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
