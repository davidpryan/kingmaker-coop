using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Issue #425: a joined player's party-screen confirm is a request to the host. The joined copy still changes its
    /// party at once (the screen's confirm has run by the time the mod sees it), sends the choice, and remembers which
    /// ask is out. The host answers "taken" or "not taken: why" and, when it refuses, adds its own party list; the
    /// joined copy then puts the host's party back at once instead of waiting for the state check to find
    /// story.party/story.levels different and load the host's whole save.
    /// Game-free: the game part (src/Game/GameBridge.Players.cs) gives ids in and applies the plan it gets back.
    /// </summary>
    public sealed class Partyask
    {
        public const int MaxParty = 6;   // the messages are "players.party" and "players.party.answer" (literals in the game part: wiring check 4)

        /// <summary>#310: the line on a joined copy's party screen (a story action opens it on every copy): the host's pick counts.</summary>
        public const string ScreenLine = "the host picks the party for this scene; what you pick here is sent to the host as a suggestion";
        public const string ScreenKey = "party-screen";

        /// <summary>#310: whether a joined copy's screen that just opened gets <see cref="ScreenLine"/>: only a welcomed joined copy with "partyask" on.</summary>
        public static bool ShowScreenLine(bool opened, bool joinedAndWelcomed, bool askOn) { return opened && joinedAndWelcomed && askOn; }

        /// <summary>What the joined copy does with an answer.</summary>
        public enum Step { Nothing, Restore, LeaveToCheck }

        public sealed class Plan
        {
            public Step Step;
            public List<string> Ids = new List<string>();   // Restore: the host's party, in the host's order
            public string Why = "";
            public override string ToString() { return Step + (Ids.Count > 0 ? " [" + string.Join(",", Ids.ToArray()) + "]" : "") + (Why.Length > 0 ? ": " + Why : ""); }
        }

        int _counter;
        string _pending;   // the number of the ask whose answer is awaited; null: none

        /// <summary>The ids of the last ask (#430 step 2: applied here when the host takes it).</summary>
        public List<string> AskedIds { get; private set; }

        /// <summary>#430 step 2: the answer field naming the asker (the host's game messages go to every joined copy).</summary>
        public const string ForField = "for";

        /// <summary>#430 step 2: whether an answer is for this copy. An answer without "for" (an older host) is taken as ours.</summary>
        public static bool ForMe(Dictionary<string, string> answer, int localId)
        {
            string f;
#if COOP_MUT
            if (Mut.On("partyask_answer_for_anyone")) return true;
#endif
            return answer == null || !answer.TryGetValue(ForField, out f) || string.IsNullOrEmpty(f) || f == localId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>#430 step 2: the host's party after a change (its own screen, or a joined player's pick it took), for
        /// players.party.done: the whole list, a target state, never a delta.</summary>
        public static Dictionary<string, string> MakeDone(IEnumerable<string> hostParty)
        {
            return new Dictionary<string, string> { { "party", JoinIds(hostParty) } };
        }

        /// <summary>
        /// #430 step 2: what to do with a party list the host says is its own (a .done, or a refusal's list): Restore
        /// when it is usable, this copy has every character in it and its party differs; Nothing when it already has
        /// it; LeaveToCheck when it cannot be made here (the state check decides, as before).
        /// </summary>
        public static Plan TargetPlan(string party, IEnumerable<string> hereParty, Func<string, bool> known, string why)
        {
            var plan = new Plan();
            if (string.IsNullOrEmpty(party)) { plan.Step = Step.LeaveToCheck; plan.Why = "the host sent no party list (an older version?)"; return plan; }
            List<string> ids = SplitIds(party);
            if (ids.Count == 0 || ids.Count > MaxParty || ids.Distinct().Count() != ids.Count)
            {
                plan.Step = Step.LeaveToCheck; plan.Why = "the host's party list is not usable (" + ids.Count + " ids)"; return plan;
            }
            string missing = ids.FirstOrDefault(id => known == null || !known(id));
            if (missing != null)
            {
                plan.Step = Step.LeaveToCheck; plan.Why = "this copy does not have one of the host's party (" + missing + ")"; return plan;
            }
            var here = (hereParty ?? new string[0]).ToList();
#if COOP_MUT
            if (Mut.On("partyask_target_order_ignored") && here.Count == ids.Count && ids.All(here.Contains)) { plan.Why = "same set"; return plan; }
#endif
            if (here.SequenceEqual(ids)) { plan.Why = "this copy already has the host's party"; return plan; }
            plan.Step = Step.Restore; plan.Ids = ids; plan.Why = why ?? "the host's party";
            return plan;
        }

        /// <summary>The ask that is out, or null.</summary>
        public string Pending { get { return _pending; } }

        public static string JoinIds(IEnumerable<string> ids)
        {
            return ids == null ? "" : string.Join(",", ids.Where(id => !string.IsNullOrEmpty(id)).ToArray());
        }

        public static List<string> SplitIds(string ids)
        {
            return (ids ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
        }

        /// <summary>Joined copy: the message for a confirmed party; the ask is now the one awaited.</summary>
        public Dictionary<string, string> MakeAsk(IEnumerable<string> ids, string area, bool onMap)
        {
            _counter++;
            _pending = _counter.ToString();
            AskedIds = SplitIds(JoinIds(ids));
            return new Dictionary<string, string> { { "ids", JoinIds(ids) }, { "area", area ?? "" }, { "map", onMap ? "1" : "0" }, { "n", _pending } };
        }

        /// <summary>Joined copy: a save of the host's was loaded (or the session ended); no answer is awaited any more.</summary>
        public void Forget() { _pending = null; }

        /// <summary>Host: the answer to an ask. <paramref name="why"/> null: taken. A refusal carries the host's party.</summary>
        public static Dictionary<string, string> MakeAnswer(Dictionary<string, string> ask, string why, IEnumerable<string> hostParty)
        {
            var v = new Dictionary<string, string> { { "result", why == null ? "taken" : "not taken: " + why } };
            string n;
            if (ask != null && ask.TryGetValue("n", out n) && !string.IsNullOrEmpty(n)) v["n"] = n;
            if (why != null) v["party"] = JoinIds(hostParty);
            return v;
        }

        /// <summary>#430 step 2: the answer to one asker. With "partyask" the ask carries Hostask's key, number and epoch,
        /// and the answer carries them back with the asker's id, so another joined copy does not take it as its own.</summary>
        public static Dictionary<string, string> MakeAnswerFor(Dictionary<string, string> ask, string why, IEnumerable<string> hostParty, int forPlayer)
        {
            var v = MakeAnswer(ask, why, hostParty);
            if (ask != null && ask.ContainsKey(Hostask.KeyField))
                foreach (var kv in Hostask.MakeAnswer(ask, why)) v[kv.Key] = kv.Value;
            v[ForField] = forPlayer.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return v;
        }

        public static bool IsRefusal(Dictionary<string, string> answer)
        {
            string r;
            return answer != null && answer.TryGetValue("result", out r) && r != null && r.StartsWith("not taken", StringComparison.Ordinal);
        }

        /// <summary>
        /// Joined copy: what to do with the host's answer. <paramref name="hereParty"/> is this copy's party now;
        /// <paramref name="known"/> says whether this copy has a character with that id (party, reserve or roster).
        /// Restore only for a refusal of the ask that is out, with a usable host list this copy can make whole;
        /// otherwise nothing, or leave it to the state check as before (which may load the host's save).
        /// </summary>
        public Plan OnAnswer(Dictionary<string, string> answer, IEnumerable<string> hereParty, Func<string, bool> known)
        {
            var plan = new Plan();
            if (answer == null) { plan.Why = "no answer"; return plan; }
            string n;
            bool numbered = answer.TryGetValue("n", out n) && !string.IsNullOrEmpty(n);
            if (_pending == null) { plan.Why = "no party choice of this copy is awaiting an answer"; return plan; }
#if COOP_MUT
            if (!Mut.On("partyask_stale_answer_taken"))
#endif
            if (numbered && n != _pending) { plan.Why = "an answer to an earlier choice (" + n + "; awaited: " + _pending + ")"; return plan; }
            _pending = null;
            if (!IsRefusal(answer)) { plan.Why = "taken"; return plan; }
            string party;
            if (!answer.TryGetValue("party", out party) || string.IsNullOrEmpty(party))
            {
                plan.Step = Step.LeaveToCheck; plan.Why = "the host sent no party list (an older version?)"; return plan;
            }
            List<string> ids = SplitIds(party);
            if (ids.Count == 0 || ids.Count > MaxParty || ids.Distinct().Count() != ids.Count)
            {
                plan.Step = Step.LeaveToCheck; plan.Why = "the host's party list is not usable (" + ids.Count + " ids)"; return plan;
            }
            string missing = ids.FirstOrDefault(id => known == null || !known(id));
#if COOP_MUT
            if (Mut.On("partyask_restore_unknown") && missing != null) { plan.Step = Step.Restore; plan.Ids = ids; return plan; }
#endif
            if (missing != null)
            {
                plan.Step = Step.LeaveToCheck; plan.Why = "this copy does not have one of the host's party (" + missing + ")"; return plan;
            }
            var here = new HashSet<string>(hereParty ?? new string[0]);
            if (here.Count == ids.Count && ids.All(here.Contains)) { plan.Why = "this copy already has the host's party"; return plan; }
            plan.Step = Step.Restore; plan.Ids = ids; plan.Why = "the host did not take this copy's choice";
            return plan;
        }
    }
}
