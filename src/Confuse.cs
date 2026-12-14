using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "confuse" (issue #218 step 1), free of game types. A confused character (UnitCondition.Confusion or
    /// AttackNearest) is steered by the game's UnitConfusionController once a round: it rolls a d100 and, unless the
    /// result is "act normally", starts a forced order (do nothing, hurt itself, attack the nearest creature) after
    /// storing it in UnitPartConfusion.Cmd. That forced order is the host's call, like an attack of opportunity:
    /// the host runs and sends it, a joined copy cancels its own. Every other order for the same character (the
    /// player's own in an "act normally" round) keeps the ownership rule.
    /// </summary>
    public static class Confuse
    {
        /// <summary>Seconds between two log lines for the same character.</summary>
        public const double NoteSeconds = 60;

        /// <summary>
        /// The order is the confusion controller's own forced order for a party member: pass it to the session as a
        /// non-party order, so the host decides it. <paramref name="isControllerOrder"/>: the order is the very object
        /// in the unit's UnitPartConfusion.Cmd (the controller sets Cmd before it runs the order).
        /// </summary>
        public static bool HostDecides(bool isParty, bool confused, bool isControllerOrder)
        {
            return HostDecides(isParty, confused, isControllerOrder, false, false);
        }

        /// <summary>
        /// #428: as above, and with switch "confusionhost" on (<paramref name="hostRounds"/>) also every other order the
        /// game gives a confused party member while its control is held (<paramref name="controlHeld"/>: the unit's
        /// PreventDirectControl is retained, which UnitPartConfusion.RetainControl does in each forced round). Read in
        /// 2.1.7b: in real time AiBrainController.ForceTick ticks the brain of every unit of a group in combat, party
        /// members included, and TickBrain gives an idle unit the AI's order (UnitAttack) through UnitCommands.Run. So
        /// a confused character also gets AI attacks besides the controller's order; the host's were cancelled as
        /// another player's ("belongs to"), and the joined copy sent its own as the player's. No player can order the
        /// character in such a round (a unit with PreventDirectControl is not directly controllable), so these are game
        /// orders and the host's. Kept to confusion on purpose: the general "player order or game order" rule (design 1)
        /// would take "control held" (PreventDirectControl, IsDirectlyControllable false) for any unit as a game order;
        /// this check is the confused case of it and is the place to call that rule instead.
        /// </summary>
        public static bool HostDecides(bool isParty, bool confused, bool isControllerOrder, bool controlHeld, bool hostRounds)
        {
#if COOP_MUT
            if (Mut.On("confuse_any_order")) return isParty && confused;
            if (Mut.On("confuse_held_without_switch")) return isParty && confused && (isControllerOrder || controlHeld);
#endif
            return isParty && confused && (isControllerOrder || (hostRounds && controlHeld));
        }

        public static string Line(string name)
        {
            return "Co-op: " + (string.IsNullOrEmpty(name) ? "a character" : name) + " is confused: the host's game decides what they do";
        }
    }

    /// <summary>At most one log line per character every <see cref="Confuse.NoteSeconds"/>.</summary>
    public sealed class ConfuseNotes
    {
        readonly Dictionary<string, double> _last = new Dictionary<string, double>();
        public int Said, Folded;

        /// <summary>The line to log now, or null when this character's line was logged less than a minute ago.</summary>
        public string Offer(string unitId, string name, double now)
        {
            if (string.IsNullOrEmpty(unitId)) return null;
            double at;
#if COOP_MUT
            if (!Mut.On("confusenotes_no_fold"))
#endif
            if (_last.TryGetValue(unitId, out at) && now - at < Confuse.NoteSeconds && now >= at) { Folded++; return null; }
            if (_last.Count > 256) _last.Clear();   // a long session: never grows without bound
            _last[unitId] = now;
            Said++;
            return Confuse.Line(name);
        }
    }

    /// <summary>
    /// #218 step 3, game-free part of the test bot's confusion actions: the newest orders of each party member with
    /// their verdicts ("last-order"), choosing a buff blueprint by name ("buff"), and the "confusion-state" line.
    /// </summary>
    public sealed class OrderLog
    {
        public const int Keep = 16;
        readonly Dictionary<string, List<KeyValuePair<double, string>>> _byUnit = new Dictionary<string, List<KeyValuePair<double, string>>>();

        /// <summary>One traced order of a party member: "UnitAttack: host decides: run and sent".</summary>
        public void Add(string unitId, string line, double now)
        {
            if (string.IsNullOrEmpty(unitId) || line == null) return;
            List<KeyValuePair<double, string>> l;
            if (!_byUnit.TryGetValue(unitId, out l))
            {
                if (_byUnit.Count > 64) _byUnit.Clear();   // party members only; never grows without bound
                _byUnit[unitId] = l = new List<KeyValuePair<double, string>>();
            }
            l.Add(new KeyValuePair<double, string>(now, line));
            if (l.Count > Keep) l.RemoveAt(0);
        }

        public void Clear() { _byUnit.Clear(); }

        /// <summary>
        /// The bot's answer for "last-order &lt;member&gt; [expect &lt;text&gt;]": the newest order and its verdict, then the
        /// older ones; with expect, ok only when one of the kept orders (at most <see cref="Keep"/>) contains the text.
        /// </summary>
        public string Answer(string unitId, string name, string expect, double now)
        {
            List<KeyValuePair<double, string>> l;
            if (!_byUnit.TryGetValue(unitId ?? "", out l) || l.Count == 0)
                return (expect == null ? "ok: " : "fail: ") + name + ": no order traced on this copy yet" + (expect == null ? "" : " (wanted '" + expect + "')");
            var parts = new List<string>();
            bool found = false;
            for (int i = l.Count - 1; i >= 0; i--)
            {
                double age = now - l[i].Key;
                parts.Add(l[i].Value + " (" + Math.Max(0, (int)Math.Round(age)) + " s ago)");
                if (expect != null && l[i].Value.IndexOf(expect, StringComparison.OrdinalIgnoreCase) >= 0) found = true;
            }
            string text = name + ": newest " + string.Join(" | ", parts.ToArray());
            if (expect == null) return "ok: " + text;
            return (found ? "ok: " : "fail: none of the last " + l.Count + " orders says '" + expect + "': ") + text;
        }
    }

    public static class Confusebot
    {
        /// <summary>Seconds of one round (the game's 6 s).</summary>
        public const double RoundSeconds = 6;

        static readonly string[] Words = { "ActNormally", "DoNothing", "SelfHarm", "AttackNearest" };

        /// <summary>The game's ConfusionState name (one word, for expect-same).</summary>
        public static string Word(int state) { return state >= 0 && state < Words.Length ? Words[state] : "?"; }

        /// <summary>"buff ... [rounds]": 1 to 100 rounds, 10 when left out; -1 when the word is not such a number.</summary>
        public static int Rounds(string word)
        {
            if (word == null) return 10;
            int n;
            return int.TryParse(word, out n) && n >= 1 && n <= 100 ? n : -1;
        }

        /// <summary>
        /// The buff a name part means among <paramref name="names"/>: an exact name (case ignored) first, otherwise the
        /// only name that contains it. Returns its index, or -1 with why (none, or several: the first few named).
        /// </summary>
        public static int Pick(IList<string> names, string part, out string why)
        {
            why = null;
            if (string.IsNullOrEmpty(part)) { why = "fail: buff <member> <name part|guid> [rounds]"; return -1; }
            var hits = new List<int>();
            for (int i = 0; i < names.Count; i++)
            {
                if (names[i] == null) continue;
                if (string.Equals(names[i], part, StringComparison.OrdinalIgnoreCase)) return i;
                if (names[i].IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0) hits.Add(i);
            }
            if (hits.Count == 1) return hits[0];
            if (hits.Count == 0) { why = "skip: no buff named like '" + part + "' in the game's data"; return -1; }
            var shown = new List<string>();
            foreach (int i in hits) { if (shown.Count == 8) break; shown.Add(names[i]); }
            shown.Sort(StringComparer.Ordinal);
            why = "fail: " + hits.Count + " buffs are named like '" + part + "' (" + string.Join(", ", shown.ToArray()) + (hits.Count > shown.Count ? ", ..." : "") + "); name one exactly";
            return -1;
        }

        /// <summary>"buff list &lt;part&gt;": at most <paramref name="max"/> names containing it, shortest first.</summary>
        public static string List(IEnumerable<string> names, string part, int max)
        {
            var hits = new List<string>();
            foreach (string n in names) if (n != null && (string.IsNullOrEmpty(part) || n.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0)) hits.Add(n);
            if (hits.Count == 0) return "skip: no buff named like '" + part + "' in the game's data";
            hits.Sort((a, b) => a.Length != b.Length ? a.Length.CompareTo(b.Length) : string.CompareOrdinal(a, b));
            int total = hits.Count;
            if (hits.Count > max) hits.RemoveRange(max, hits.Count - max);
            return "ok: " + total + " buff(s) named like '" + part + "': " + string.Join(", ", hits.ToArray()) + (total > max ? ", ..." : "");
        }

        /// <summary>
        /// The "confusion-state" line. <paramref name="state"/> -1: no confusion part. <paramref name="hostState"/>: on a
        /// joined copy the state of the host's newest round for this unit (-1 none yet); null on the host.
        /// "confused", "state" and "orders" are single words for expect-same.
        /// </summary>
        public static string StateLine(string name, bool confused, int state, int preventCount, string cmdType, int? hostState)
        {
            return name + ": confused " + (confused ? "yes" : "no") + ", state " + (state < 0 ? "none" : Confusebot.Word(state))
                + ", orders " + (preventCount > 0 ? "held" : "free") + " (PreventDirectControl " + preventCount + "), order " + (string.IsNullOrEmpty(cmdType) ? "none" : cmdType)
                + (hostState.HasValue ? ", host round " + (hostState.Value < 0 ? "none yet" : Confusebot.Word(hostState.Value)) : "");
        }

        /// <summary>
        /// "confusion-state &lt;member&gt; follows" on a joined copy: null when this copy follows the host's newest round
        /// (confused, the same state, player orders held exactly when the state is not "act normally"), else why not.
        /// </summary>
        /// <summary>
        /// "confusion-state &lt;member&gt; follows if-host" (nightly 2026-12-13 ch6-house-bosses: the Lesser Jabberwock's Burble
        /// confused nobody in 8 s, so "follows" failed with "not confused on this copy ... host round none yet"): a "skip:" answer
        /// while neither the host has sent a round nor this copy is confused (a retry keeps asking until its window ends, so
        /// a round that comes late still gets compared); otherwise null and <see cref="Follows"/> decides.
        /// </summary>
        public static string FollowsIfHost(bool confused, int hostState)
        {
            return !confused && hostState < 0 ? "skip: the host has sent no confusion round and this copy is not confused: nobody was confused here (nothing to follow)" : null;
        }

        public static string Follows(bool confused, int state, int preventCount, int hostState)
        {
            if (!confused) return "not confused on this copy";
            if (hostState < 0) return "no round from the host yet (is confusionhost on on both copies?)";
            if (state != hostState) return "state " + (state < 0 ? "none" : Confusebot.Word(state)) + ", the host's round " + Confusebot.Word(hostState);
            if ((preventCount > 0) != (hostState != 0)) return "orders " + (preventCount > 0 ? "held" : "free") + " in a " + Confusebot.Word(hostState) + " round";
            return null;
        }
    }
}
