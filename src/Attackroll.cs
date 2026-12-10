using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace KingmakerCoop
{
    /// <summary>
    /// Issue #369, game-free part: attack rolls decided by the host on the decision channel (src/Decisions.cs, domain
    /// "attack"). Every die the game draws inside one RuleAttackRoll (the miss-chance d100, the concealment d100 and its
    /// reroll, the attack d20, the confirmation d20, the fortification d100, a d20 rerolled by an ability) goes through
    /// one private method, so the host records them in order as a "tape" and a joined copy replays the same tape for
    /// the same attack: the game itself then shows the host's outcome (log line, floating text, animation, on-hit
    /// effects). The key is the attacker and target (the host's ids) and the occurrence of that pair (Decisions).
    /// A tape that does not fit the joined copy's own draws (another die kind, more draws than recorded) is left for
    /// the joined copy's own dice from that draw on, and the outcome is compared afterwards.
    /// Also here: the comparison of each copy's attack results (the issue's report, step 1) and the scenario's check.
    /// </summary>
    public static class Attackroll
    {
        public const string Domain = "attack";
        /// <summary>Outcome words, as the combat-log thread (src/Clog.cs) names them.</summary>
        public const string Hit = "hit", Crit = "crit", Miss = "miss", Concealment = "concealment", Mirror = "mirror", Parried = "parried";

        /// <summary>The decision subject of one attacker/target pair (the host's ids). Over-long ids are cut from the left.</summary>
        public static string Subject(string attacker, string target)
        {
            string s = (attacker ?? "") + ">" + (target ?? "");
            return s.Length <= Decisions.MaxSubject ? s : s.Substring(s.Length - Decisions.MaxSubject);
        }

        /// <summary>Marks an attack of opportunity's subject (kept when a long subject is cut from the left).</summary>
        public const string OpportunityMark = "#aoo";
        /// <summary>The Stat of the host's combat-log attack line (Clog) for an attack of opportunity; older hosts leave it empty.</summary>
        public const string OpportunityStat = "aoo";

        /// <summary>
        /// The subject of one attack: attacks of opportunity are counted apart from swings (full suite 2026-12-09,
        /// attack-wait). Each copy decides an attack of opportunity from its own positions, so one copy can make one the
        /// other does not; counted with the swings, that one extra occurrence put every later swing of the pair one step
        /// apart (it waited for a result the host sent a swing later, timed out and rolled its own).
        /// </summary>
        public static string Subject(string attacker, string target, bool opportunity)
        {
            return opportunity ? Subject(attacker, (target ?? "") + OpportunityMark) : Subject(attacker, target);
        }

        /// <summary>One die drawn: the game's die kind (the DiceType number), how many dice, and the total.</summary>
        public struct Draw
        {
            public int Dice, Rolls, Value;
            public Draw(int dice, int rolls, int value) { Dice = dice; Rolls = rolls; Value = value; }
        }

        static string I(int n) { return n.ToString(CultureInfo.InvariantCulture); }

        /// <summary>"dice=value" per draw ("dice*rolls=value" when more than one die), ',' between, then '|' and the outcome. Null when too long for one item.</summary>
        public static string Encode(IList<Draw> tape, string outcome)
        {
            var b = new StringBuilder();
            if (tape != null)
                for (int i = 0; i < tape.Count; i++)
                {
                    if (i > 0) b.Append(',');
                    b.Append(I(tape[i].Dice));
                    if (tape[i].Rolls != 1) b.Append('*').Append(I(tape[i].Rolls));
                    b.Append('=').Append(I(tape[i].Value));
                }
            b.Append('|').Append(outcome ?? "");
#if COOP_MUT
            if (Mut.On("attackroll_encode_no_limit")) return b.ToString();
#endif
            return b.Length <= Decisions.MaxValue ? b.ToString() : null;
        }

        public static bool Decode(string value, out List<Draw> tape, out string outcome)
        {
            tape = null; outcome = null;
            if (value == null) return false;
            int bar = value.LastIndexOf('|');
            if (bar < 0) return false;
            outcome = value.Substring(bar + 1);
            var list = new List<Draw>();
            string body = value.Substring(0, bar);
            if (body.Length > 0)
                foreach (string part in body.Split(','))
                {
                    int eq = part.IndexOf('=');
                    if (eq <= 0) return false;
                    string left = part.Substring(0, eq);
                    int rolls = 1, dice, v;
                    int star = left.IndexOf('*');
                    if (star >= 0)
                    {
                        if (!int.TryParse(left.Substring(star + 1), NumberStyles.None, CultureInfo.InvariantCulture, out rolls)) return false;
                        left = left.Substring(0, star);
                    }
                    if (!int.TryParse(left, NumberStyles.None, CultureInfo.InvariantCulture, out dice)) return false;
                    if (!int.TryParse(part.Substring(eq + 1), NumberStyles.None, CultureInfo.InvariantCulture, out v)) return false;
                    list.Add(new Draw(dice, rolls, v));
                }
            tape = list;
            return true;
        }

        /// <summary>
        /// Whether two outcomes agree. A mirror image on one copy and a hit on the other agree: which image an attack
        /// takes is the host's anyway (switch "mirrorhost"), and a joined copy that leaves it to the host shows a hit.
        /// </summary>
        public static bool Agree(string host, string here)
        {
            if (host == here) return true;
#if COOP_MUT
            if (Mut.On("attackroll_mirror_agrees_miss") && (host == Mirror || here == Mirror)) return true;
#endif
            if (host == Mirror) return here == Hit || here == Crit;
            if (here == Mirror) return host == Hit || host == Crit;
            return false;
        }

        /// <summary>True for the outcomes in which the attack lands (on-hit effects run).</summary>
        public static bool Lands(string outcome) { return outcome == Hit || outcome == Crit; }
    }

    /// <summary>
    /// The tape of one attack while it runs: on the host it records each draw; on a joined copy with the host's tape it
    /// answers each draw from the tape as long as the kind matches, and from the first mismatch on it answers nothing
    /// (the game's own dice then roll the rest; counted as off tape).
    /// </summary>
    public sealed class AttackTape
    {
        readonly List<Attackroll.Draw> _draws = new List<Attackroll.Draw>();
        readonly List<Attackroll.Draw> _replay;
        int _at;
        public bool Off { get; private set; }
        public string Subject;
        public long Occ = -1;
        /// <summary>The host's outcome (joined copy, from the tape).</summary>
        public string HostOutcome;
        public bool Replaying { get { return _replay != null; } }
        /// <summary>Host: results of attacks rolled inside this one (subject, value or null for a skip), decided after it.</summary>
        public List<string[]> After;

        public AttackTape() { }
        public AttackTape(List<Attackroll.Draw> replay, string hostOutcome) { _replay = replay; HostOutcome = hostOutcome; }

        public IList<Attackroll.Draw> Draws { get { return _draws; } }

        /// <summary>Joined copy, before the draw: the host's value for this draw, or false (draw your own).</summary>
        public bool Next(int dice, int rolls, out int value)
        {
            value = 0;
            if (_replay == null || Off) return false;
#if COOP_MUT
            if (Mut.On("attackroll_dice_not_checked") && _at < _replay.Count) { value = _replay[_at++].Value; return true; }
#endif
            if (_at >= _replay.Count || _replay[_at].Dice != dice || _replay[_at].Rolls != rolls) { Off = true; return false; }
            value = _replay[_at++].Value;
            return true;
        }

        /// <summary>Every copy, after the draw: the value the game used.</summary>
        public void Note(int dice, int rolls, int value) { _draws.Add(new Attackroll.Draw(dice, rolls, value)); }

        /// <summary>Joined copy at the end: the host's tape had draws this copy never made.</summary>
        public bool Unused { get { return _replay != null && !Off && _at < _replay.Count; } }
    }

    /// <summary>
    /// The scenario's check and the issue's report: the attack results each copy wrote, paired per attacker/target in
    /// order since the last reset. The joined copy's own results come from its rules; the host's come with its combat-log
    /// lines (clog). Results this copy took from the host's dice ("replayed") and results it rolled itself are counted
    /// apart: the first must always agree, the second agree by chance (the issue's report: "own attack results agreed
    /// with the host's N of M").
    /// </summary>
    public sealed class AttackCompare
    {
        readonly Dictionary<string, Queue<string>> _host = new Dictionary<string, Queue<string>>(), _own = new Dictionary<string, Queue<string>>();
        /// <summary>Replayed from the host's dice: compared, agreed, differ. Rolled here: compared, agreed.</summary>
        public int Compared, Agreed, Differs, OwnCompared, OwnAgreed, HostLines, OwnLines;
        public const int MaxWaiting = 2000;
        int _waiting;
        public string LastDiffer = "";

        public void Reset()
        {
            _host.Clear(); _own.Clear(); _waiting = 0;
            Compared = Agreed = Differs = OwnCompared = OwnAgreed = HostLines = OwnLines = 0; LastDiffer = "";
        }

        /// <summary>
        /// One of the host's attack lines; <paramref name="opportunity"/>: an attack of opportunity (the host's line says so,
        /// Clog: Stat <see cref="Attackroll.OpportunityStat"/>). Attacks of opportunity are paired apart from swings, as the
        /// decision channel keys them (PC run q930005, 2026-12-10: "4 of 40 differ" with no result here that differed from
        /// the host's dice for its occurrence, outcomeDiffers 0: the host's attacks of opportunity were paired with this
        /// copy's swings of the same attacker and target, in another order, and one the copy never made shifted the rest).
        /// </summary>
        public void Host(string from, string to, string outcome, bool opportunity = false) { HostLines++; Add(true, Attackroll.Subject(from, to, opportunity), outcome); }
        /// <summary>This copy's result; <paramref name="replayed"/>: it came from the host's dice; <paramref name="opportunity"/>: an attack of opportunity.</summary>
        public void Own(string from, string to, string outcome, bool replayed, bool opportunity = false) { OwnLines++; Add(false, Attackroll.Subject(from, to, opportunity), (replayed ? "r:" : "o:") + outcome); }

        void Add(bool host, string key, string item)
        {
            var mine = host ? _host : _own;
            var theirs = host ? _own : _host;
            Queue<string> q;
            if (theirs.TryGetValue(key, out q) && q.Count > 0)
            {
                string other = q.Dequeue(); _waiting--;
                string h = host ? item : other, o = host ? other : item;
                bool replayed = o.StartsWith("r:", System.StringComparison.Ordinal);
                o = o.Substring(2);
                bool agree = Attackroll.Agree(h, o);
#if COOP_MUT
                if (Mut.On("attackroll_own_counted_as_replayed")) replayed = true;
#endif
                if (!replayed) { OwnCompared++; if (agree) OwnAgreed++; return; }
                Compared++;
                if (agree) Agreed++;
                else { Differs++; LastDiffer = key + ": host " + h + ", here " + o; }
                return;
            }
            if (_waiting >= MaxWaiting) return;
            if (!mine.TryGetValue(key, out q)) mine[key] = q = new Queue<string>();
            q.Enqueue(item); _waiting++;
        }

        public int Unpaired(bool host)
        {
            int n = 0;
            foreach (var q in (host ? _host : _own).Values) n += q.Count;
            return n;
        }

        public string Report()
        {
            return "attacks from the host's dice agreed " + Agreed + " of " + Compared + " (differs " + Differs + "); own attack results agreed with the host's "
                + OwnAgreed + " of " + OwnCompared + "; host lines " + HostLines + ", here " + OwnLines + ", unpaired host " + Unpaired(true) + ", unpaired here " + Unpaired(false)
                + (LastDiffer != "" ? "; last differing " + LastDiffer : "");
        }

        /// <summary>The scenario's check: at least <paramref name="min"/> attacks from the host's dice paired and none differs.</summary>
        public bool Pass(int min, out string why)
        {
            if (Compared < min) { why = "only " + Compared + " attacks from the host's dice paired (want " + min + ")"; return false; }
#if COOP_MUT
            if (!Mut.On("attackroll_pass_ignores_differs"))
#endif
            if (Differs > 0) { why = Differs + " of " + Compared + " differ"; return false; }
            why = "all " + Compared + " agree";
            return true;
        }
    }

    /// <summary>The joined copy's counters of the attack part (the store keeps the channel's own).</summary>
    public sealed class AttackCounters
    {
        public int Attacks, Replayed, Own, OffTape, Unused, OutcomeDiffers, Forced, Skips, HostDecided, HostSkips;
        public string Report()
        {
            return "attacks " + Attacks + " replayed " + Replayed + " own " + Own + " offTape " + OffTape + " unused " + Unused
                + " outcomeDiffers " + OutcomeDiffers + " forced " + Forced + " hostDecided " + HostDecided + " hostSkips " + HostSkips;
        }
    }
}
