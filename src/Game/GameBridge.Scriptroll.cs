using System.Collections.Generic;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
#if !COOP_STUBS
using Kingmaker.Designers.EventConditionActionSystem.Actions;
using Kingmaker.Designers.EventConditionActionSystem.Evaluators;
using Kingmaker.ElementsSystem;
using Kingmaker.GameModes;
using Kingmaker.RuleSystem.Rules;
#endif
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "scriptroll" part (issues #376, #387, #370 script side; switch "scriptrolls", opt-in, both
    // copies). Scripted dice outside conversations were rolled on each copy, so a level script or cutscene could take
    // another branch on player 2's copy. Checked in 2.1.7b (IL):
    // - RollSkillCheck.RunAction(): new RuleSkillCheck(Unit.GetValue(), Stat, DC), Rulebook.Trigger, then OnSuccess or
    //   OnFailure by IsPassed. RollPartySkillCheck.RunAction(): new RulePartySkillCheck(Stat, DC), the same branching;
    //   RulePartySkillCheck.Calculate copies its EnsureSuccess into the RuleSkillCheck it triggers for the best member.
    // - RandomAction.RunAction(): Actions.EmptyIfNull().Where(a => a.Conditions.Check(null)), the weights summed, one
    //   Random.Range(0, sum), then the branch with start <= roll < start + weight runs (Scriptroll.PickWeighted).
    // - RandomPartyUnit.GetValue(): PartyCharacters' units, not null, blueprint not in ForbiddenBlueprints, one at random.
    // The host sends each result ("script.roll", keyed by the element's name, with the host's run number of the element,
    // #429). A joined copy counts its own runs of each element and takes the result for the same run of the same element: a skill check through RuleSkillCheck.EnsureSuccess / RulePartySkillCheck.EnsureSuccess
    // (the game's own way, as "dialog.check" does), a pick by running that branch, a party unit by returning it. When no
    // result is waiting it rolls its own, logs it, and compares when the host's comes. It does NOT hold the action until
    // the result comes: RunAction is synchronous inside its parent list and the element context (ElementsContext, the
    // triggering unit, a cutscene's parameters), so running it later would run it out of order and without its context.
    // Skill checks in Dialog mode are left to "dialog.check" (BeforeSkillCheck / AfterSkillCheck).
    public partial class GameBridge
    {
        readonly ScriptRolls _scriptRolls = new ScriptRolls();
        readonly ScriptRollGate _scriptGate = new ScriptRollGate();
        readonly ScriptRollSeq _scriptSeq = new ScriptRollSeq();
        int _scriptSent, _scriptOwnSaid, _scriptPassed, _scriptChecked;
        readonly List<string> _scriptLastPicks = new List<string>();

        /// <summary>One RollSkillCheck / RollPartySkillCheck being run on this copy (its rule is the first one triggered in it).</summary>
        sealed class ScriptScope { public string Key, Kind, Name, Forced; public bool Done; public int Frame; public long Seq = -1; }
        readonly List<ScriptScope> _scriptScopes = new List<ScriptScope>();

        static bool ScriptRollOn { get { return FeatureSwitches.On(FeatureSwitches.ScriptRolls); } }

        /// <summary>"host", "client" (a joined copy whose host decides) or null (switch off, no session).</summary>
        string ScriptRole
        {
            get
            {
                if (!ScriptRollOn || Session == null) return null;
                if (Session.Mode == SessionMode.Host) return "host";
                if (Session.Mode == SessionMode.Client && Main.HostDecidesOutcomes) return "client";
                return null;
            }
        }

        static double ScriptNow { get { return Time.realtimeSinceStartup; } }

        /// <summary>Host: the run number of this run of the element (every run counts, sent or not; #429).</summary>
        long ScriptNextSeq(string name, string kind) { return _scriptSeq.Next(Scriptroll.Key(name, kind)); }

        void ScriptSend(string name, string kind, string value, long seq)
        {
            if (!_scriptGate.Allow(ScriptNow)) { Once("script-gate", "Co-op: scripted rolls: more than " + Scriptroll.MaxPerSecond + " in a second; the rest of that second is not sent (the joined copies roll their own)"); return; }
            Session.SendGame("script.roll", Scriptroll.Encode(Scriptroll.Key(name, kind), kind, value, seq));
            if (_scriptSent++ == 0) Log("Co-op: scripted rolls: the host's results are sent to the other players (first: " + kind + " " + name + " = " + value + ")");
        }

        /// <summary>Joined copy: take the host's result for the element, or note that this copy rolls its own.</summary>
        string ScriptTake(string name, string kind)
        {
            return _scriptRolls.Take(Scriptroll.Key(name, kind), ScriptNow);
        }

        void ScriptOwn(string name, string kind, string value)
        {
            _scriptRolls.Own(Scriptroll.Key(name, kind), value, ScriptNow);
            if (_scriptOwnSaid++ < 20) Log("Co-op: scripted rolls: no result from the host yet for " + kind + " " + name + "; this copy rolled its own (" + value + ")");
        }

        bool ScriptMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "script.roll") return false;   // Scriptroll.Topic
            if (Session == null || Session.Mode != SessionMode.Client) return true;
            string key, kind, value; long seq;
            if (!Scriptroll.Decode(v, out key, out kind, out value, out seq)) { Once("script-bad", "Co-op: scripted rolls: a result from the host could not be read; ignored"); return true; }
            if (!ScriptRollOn) { _scriptRolls.Forget(); Once("script-off", "Co-op: scripted rolls: the host sends its scripted rolls, but 'scriptrolls' is off on this copy; each copy rolls its own"); return true; }
            string own;
            ScriptRollArrival got = _scriptRolls.Put(key, seq, value, ScriptNow, out own);
            if (got == ScriptRollArrival.Full && _scriptRolls.Full <= 5) Log("Co-op: scripted rolls: " + ScriptRolls.MaxPerKey + " host results already wait for " + key + "; run " + seq + "'s is not kept (that run rolls its own here; the others keep their own results)");
            if (got == ScriptRollArrival.Stale && _scriptRolls.Stale <= 5) Log("Co-op: scripted rolls: the host's result for run " + seq + " of " + key + " came after this copy had run it; dropped (not used for a later run)");
            if (got == ScriptRollArrival.LateDiffers) Log("Co-op: scripted rolls: the host's result for run " + seq + " of " + key + " came after this copy rolled its own, and differs (host " + value + ", here " + own + "); the branch taken here stays until the state check or the host's next save puts it right");
            else if (got == ScriptRollArrival.LateSame && _scriptRolls.LateSame <= 5) Log("Co-op: scripted rolls: the host's result for run " + seq + " of " + key + " came after this copy rolled its own; same result (" + value + ")");
            return true;
        }

        /// <summary>Session stopped or a save loaded: results from before no longer belong to anything here.</summary>
        void ScriptForget() { _scriptRolls.Forget(); _scriptScopes.Clear(); }

        /// <summary>A joined copy loaded a save (#429): its run counts start again, so each element is paired with the host's runs anew.</summary>
        void ScriptRealign() { _scriptRolls.Realign(); _scriptScopes.Clear(); }

#if !COOP_STUBS
        static string ElementName(Element e)
        {
            string n = e != null ? e.name : null;
            return string.IsNullOrEmpty(n) ? (e != null ? e.GetType().Name : "") : n;
        }

        static bool InDialogMode { get { return Game.Instance != null && Game.Instance.CurrentMode == GameModeType.Dialog; } }

        /// <summary>Prefix on RollSkillCheck / RollPartySkillCheck.RunAction (via Hooks).</summary>
        public void ScriptCheckBegin(GameAction action, string kind)
        {
            int frame = Time.frameCount;
            // A postfix that did not run (the action threw; ActionList.Run catches it) leaves a scope behind: drop old ones.
            for (int i = _scriptScopes.Count - 1; i >= 0; i--) if (_scriptScopes[i].Frame != frame) _scriptScopes.RemoveAt(i);
            if (_scriptScopes.Count > 32) _scriptScopes.Clear();
            var s = new ScriptScope { Name = ElementName(action), Kind = kind, Frame = frame };
            string role = ScriptRole;
            if (role == null || InDialogMode) s.Done = true;   // nothing to do; conversations use "dialog.check"
            else
            {
                s.Key = Scriptroll.Key(s.Name, kind);
                if (role == "client") s.Forced = ScriptTake(s.Name, kind);
                else s.Seq = ScriptNextSeq(s.Name, kind);   // counted at the run, so a run whose rule never fires still counts on both copies
            }
            _scriptScopes.Add(s);
        }

        /// <summary>Postfix on RollSkillCheck / RollPartySkillCheck.RunAction (via Hooks).</summary>
        public void ScriptCheckEnd()
        {
            if (_scriptScopes.Count > 0) _scriptScopes.RemoveAt(_scriptScopes.Count - 1);
        }

        ScriptScope ScriptOpenScope(string kind)
        {
            if (_scriptScopes.Count == 0) return null;
            ScriptScope s = _scriptScopes[_scriptScopes.Count - 1];
            if (s.Done || s.Kind != kind || s.Frame != Time.frameCount) return null;
            return s;
        }

        /// <summary>Before a RuleSkillCheck or RulePartySkillCheck: a joined copy forces the host's result.</summary>
        bool? ScriptBeforeRule(string kind)
        {
            ScriptScope s = ScriptOpenScope(kind);
            if (s == null || s.Forced == null) return null;
            return s.Forced == "1";
        }

        /// <summary>After the rule: the host sends; a joined copy that rolled its own keeps it for the comparison.</summary>
        void ScriptAfterRule(string kind, bool passed)
        {
            ScriptScope s = ScriptOpenScope(kind);
            if (s == null) return;
            s.Done = true;
            _scriptChecked++; if (passed) _scriptPassed++;
            string role = ScriptRole;
            if (role == "host") { if (s.Seq >= 0) ScriptSend(s.Name, kind, Scriptroll.Passed(passed), s.Seq); return; }
            if (role != "client") return;
            if (s.Forced == null) { ScriptOwn(s.Name, kind, Scriptroll.Passed(passed)); return; }
            if ((s.Forced == "1") != passed) Once("script-unforced-" + s.Name, "Co-op: scripted rolls: the host's " + kind + " result for " + s.Name + " could not be forced here (a natural 1 or 20 decides; the game clamps the die); this copy " + (passed ? "passed" : "failed"));
        }

        /// <summary>From BeforeSkillCheck (core hook on RuleSkillCheck.OnTrigger), outside Dialog mode.</summary>
        void ScriptBeforeSkillCheck(RuleSkillCheck check)
        {
            bool? forced = ScriptBeforeRule(Scriptroll.Check);
            if (forced != null) check.EnsureSuccess = forced;
        }

        /// <summary>From AfterSkillCheck (core hook on RuleSkillCheck.OnTrigger).</summary>
        void ScriptAfterSkillCheck(RuleSkillCheck check)
        {
            ScriptAfterRule(Scriptroll.Check, check.IsPassed);
        }

        /// <summary>Prefix on RulePartySkillCheck.OnTrigger (via Hooks).</summary>
        public void ScriptBeforePartyCheck(RulePartySkillCheck check)
        {
            bool? forced = ScriptBeforeRule(Scriptroll.Party);
            if (forced != null && check != null) check.EnsureSuccess = forced;
        }

        /// <summary>Postfix on RulePartySkillCheck.OnTrigger (via Hooks).</summary>
        public void ScriptAfterPartyCheck(RulePartySkillCheck check)
        {
            if (check != null) ScriptAfterRule(Scriptroll.Party, check.IsPassed);
        }

        /// <summary>
        /// Prefix on RandomAction.RunAction (via Hooks): true lets the game's own method run (switch off, no session).
        /// Otherwise this copy runs the branch itself, the way the game does (the host with its own die, a joined copy
        /// the host's pick when it is waiting), and the game's method is skipped. <paramref name="ran"/> says whether a
        /// branch was started, so a failure afterwards never lets the game's method run a second branch.
        /// </summary>
        public bool ScriptRandomAction(RandomAction action, out bool ran)
        {
            ran = false;
            string role = ScriptRole;
            if (role == null || action == null) return true;
            ActionAndWeight[] all = action.Actions ?? new ActionAndWeight[0];
            string name = ElementName(action);
            int index = -1;
            if (role == "client")
            {
                index = Scriptroll.ParseIndex(ScriptTake(name, Scriptroll.Pick));
                if (index >= all.Length) { Once("script-pick-range-" + name, "Co-op: scripted rolls: the host's pick for " + name + " is not one of this copy's " + all.Length + " branches; this copy rolls its own"); index = -1; }
                if (index >= 0)
                {
                    ScriptNotePick(index);
                    ran = true;
                    if (all[index].Action != null) all[index].Action.Run();
                    return false;
                }
            }
            long seq = role == "host" ? ScriptNextSeq(name, Scriptroll.Pick) : -1;   // every run counts, also one that runs no branch
            var weights = new int[all.Length];
            var allowed = new bool[all.Length];
            for (int i = 0; i < all.Length; i++) { weights[i] = all[i].Weight; allowed[i] = all[i].Conditions == null || all[i].Conditions.Check(null); }
            int roll = UnityEngine.Random.Range(0, Scriptroll.WeightSum(weights, allowed));
            index = Scriptroll.PickWeighted(weights, allowed, roll);
            ScriptNotePick(index);
            if (index >= 0)
            {
                if (role == "host") ScriptSend(name, Scriptroll.Pick, Scriptroll.Index(index), seq);
                else ScriptOwn(name, Scriptroll.Pick, Scriptroll.Index(index));
                ran = true;
                if (all[index].Action != null) all[index].Action.Run();
            }
            return false;
        }

        /// <summary>Prefix on RandomPartyUnit.GetValue (via Hooks): a joined copy returns the host's pick when it is one of its candidates.</summary>
        public UnitEntityData ScriptPartyUnitBefore(RandomPartyUnit evaluator)
        {
            if (ScriptRole != "client" || evaluator == null) return null;
            string name = ElementName(evaluator);
            string id = ScriptTake(name, Scriptroll.Unit);
            if (id == null) return null;
            UnitEntityData unit = FindUnit(id);
            if (unit == null || !ScriptPartyCandidate(evaluator, unit))
            {
                Once("script-unit-" + name, "Co-op: scripted rolls: the host's party member for " + name + " is not one this copy could pick; this copy picks its own");
                return null;
            }
            return unit;
        }

        static bool ScriptPartyCandidate(RandomPartyUnit evaluator, UnitEntityData unit)
        {
            bool inParty = false;
            foreach (UnitReference r in Game.Instance.Player.PartyCharacters) if (r.Value == unit) { inParty = true; break; }
            if (!inParty) return false;
            if (evaluator.ForbiddenBlueprints != null)
                foreach (var bp in evaluator.ForbiddenBlueprints) if (bp == unit.Blueprint) return false;
            return true;
        }

        /// <summary>Postfix on RandomPartyUnit.GetValue (via Hooks), when the game's own method ran: the host sends its pick; a joined copy keeps its own.</summary>
        public void ScriptPartyUnitAfter(RandomPartyUnit evaluator, UnitEntityData picked)
        {
            if (evaluator == null) return;
            string role = ScriptRole;
            long seq = role == "host" ? ScriptNextSeq(ElementName(evaluator), Scriptroll.Unit) : -1;   // every run counts, also one that found nobody
            if (picked == null) return;
            if (role == "host") ScriptSend(ElementName(evaluator), Scriptroll.Unit, picked.UniqueId, seq);
            else if (role == "client") ScriptOwn(ElementName(evaluator), Scriptroll.Unit, HostId(picked));
        }

        /// <summary>For the bot's answer on a joined copy: how many of the n runs rolled their own (#429).</summary>
        string ScriptOwnNote(int ownBefore, int n)
        {
            if (ScriptRole != "client") return "";
            int own = _scriptRolls.OwnRolls - ownBefore;
            return own == 0 ? "; all " + n + " from the host" : "; this copy rolled its own for " + own + " of " + n + " (the host's results were not here; see script-rolls)";
        }

        void ScriptNotePick(int index)
        {
            _scriptLastPicks.Add(index.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (_scriptLastPicks.Count > 20) _scriptLastPicks.RemoveAt(0);
        }

        /// <summary>
        /// Test bot: "script-rolls" (the part's counters), "script-check &lt;stat&gt; &lt;dc&gt; [n]" (runs a RollPartySkillCheck
        /// made here, named "coopbot-check-&lt;stat&gt;-&lt;dc&gt;", n times outside a conversation, empty branches; answers the
        /// passes) and "script-pick [n]" (runs a RandomAction "coopbot-pick" with two equal empty branches n times;
        /// answers the picks). Run on both copies, host first: with "scriptrolls" on, both answer the same.
        /// "script-ready pick [n]" / "script-ready check &lt;stat&gt; &lt;dc&gt; [n]" (#429, a joined copy): ok when the host's
        /// results for this copy's next n runs of that element are all here, so a "retry" step waits for them before the
        /// bot runs the element n times in one frame (one frame cannot wait for the network).
        /// </summary>
        string ScriptBotAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            if (w[0] == "script-ready")
            {
                if (w.Length < 2 || (w[1] != "pick" && w[1] != "check")) return "fail: script-ready pick [n] | script-ready check <stat> <dc> [n]";
                int at = w[1] == "check" ? 4 : 2, want = 1;
                if (w.Length > at && (!int.TryParse(w[at], out want) || want < 1 || want > 100)) return "fail: n must be 1 to 100";
                if (w[1] == "check" && w.Length < 4) return "fail: script-ready check <stat> <dc> [n]";
                if (ScriptRole != "client") return "ok: not a joined copy with 'scriptrolls' on; nothing to wait for";
                string key = w[1] == "pick" ? Scriptroll.Key("coopbot-pick", Scriptroll.Pick) : Scriptroll.Key("coopbot-check-" + w[2] + "-" + w[3], Scriptroll.Party);
                int ready = _scriptRolls.ReadyFor(key, ScriptNow);
                return (ready >= want ? "ok: " : "fail: ") + ready + " of " + want + " host results here for the next runs of " + key;
            }
            if (w[0] == "script-check" || w[0] == "script-pick")
            {
                if (!InGame) return "fail: not in a game";
                if (InDialogMode) return "skip: in a conversation (those use the host's results through dialog.check)";
                int n = 1;
                int at = w[0] == "script-check" ? 3 : 1;
                if (w.Length > at && (!int.TryParse(w[at], out n) || n < 1 || n > 100)) return "fail: n must be 1 to 100";
                if (w[0] == "script-pick")
                {
                    var pick = ScriptableObject.CreateInstance<RandomAction>();
                    pick.name = "coopbot-pick";
                    pick.Actions = new[] { new ActionAndWeight { Weight = 1, Action = new ActionList { Actions = new GameAction[0] } }, new ActionAndWeight { Weight = 1, Action = new ActionList { Actions = new GameAction[0] } } };
                    _scriptLastPicks.Clear();
                    int own0 = _scriptRolls.OwnRolls;
                    for (int i = 0; i < n; i++) pick.RunAction();
                    return "ok: picks " + (_scriptLastPicks.Count > 0 ? string.Join(",", _scriptLastPicks.ToArray()) : "(none noted: switch off)") + "; switch " + (ScriptRollOn ? "on" : "off") + ScriptOwnNote(own0, n);
                }
                Kingmaker.EntitySystem.Stats.StatType stat; int dc;
                if (w.Length < 3 || !System.Enum.IsDefined(typeof(Kingmaker.EntitySystem.Stats.StatType), w[1]) || !int.TryParse(w[2], out dc)) return "fail: script-check <stat, e.g. SkillPerception> <dc> [n]";
                stat = (Kingmaker.EntitySystem.Stats.StatType)System.Enum.Parse(typeof(Kingmaker.EntitySystem.Stats.StatType), w[1]);
                var check = ScriptableObject.CreateInstance<RollPartySkillCheck>();
                check.name = "coopbot-check-" + w[1] + "-" + dc;
                check.Stat = stat; check.DC = dc;
                check.OnSuccess = new ActionList { Actions = new GameAction[0] };
                check.OnFailure = new ActionList { Actions = new GameAction[0] };
                int passed0 = _scriptPassed, checked0 = _scriptChecked, ownBefore = _scriptRolls.OwnRolls;
                for (int i = 0; i < n; i++) check.RunAction();
                if (_scriptChecked == checked0) return "ok: " + n + " run; results not noted (switch off or no session)";
                return "ok: " + (_scriptPassed - passed0) + " of " + (_scriptChecked - checked0) + " passed; switch " + (ScriptRollOn ? "on" : "off") + ScriptOwnNote(ownBefore, n);
            }
            if (w[0] != "script-rolls") return null;
            return "ok: switch " + (ScriptRollOn ? "on" : "off") + ", sent " + _scriptSent + ", not sent (over " + Scriptroll.MaxPerSecond + "/s) " + _scriptGate.Dropped
                + ", received " + _scriptRolls.Received + ", used " + _scriptRolls.Used + ", waiting " + _scriptRolls.Waiting + ", expired " + _scriptRolls.Expired
                + ", own rolls " + _scriptRolls.OwnRolls + ", host's came later: same " + _scriptRolls.LateSame + ", differs " + _scriptRolls.LateDiffers
                + ", came after the run (dropped) " + _scriptRolls.Stale + ", not kept (full) " + _scriptRolls.Full;
        }
#else
        void ScriptBeforeSkillCheck(Kingmaker.RuleSystem.Rules.RuleSkillCheck check) { }
        void ScriptAfterSkillCheck(Kingmaker.RuleSystem.Rules.RuleSkillCheck check) { }
        string ScriptBotAction(string[] w, Session session) { return null; }
#endif
    }
}
