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
        int _scriptOwnSaid, _scriptPassed, _scriptChecked;
        readonly List<string> _scriptLastPicks = new List<string>();
        readonly Dictionary<string, long> _scriptUnitOcc = new Dictionary<string, long>();

        /// <summary>One RollSkillCheck / RollPartySkillCheck being run on this copy (its rule is the first one triggered in it).</summary>
        sealed class ScriptScope { public string Key, Kind, Name, Forced; public bool Done, Apply; public int Frame; public long Occ = -1; }
        readonly List<ScriptScope> _scriptScopes = new List<ScriptScope>();

        static bool ScriptRollOn { get { return FeatureSwitches.On(FeatureSwitches.ScriptRolls); } }

        /// <summary>
        /// "host", "client" (a joined copy whose host decides) or null (no session). Since #433 step 3 the role does not
        /// depend on the switch: both copies count every run of a scripted element on the host decision channel
        /// (domain "script"), so the counts stay in step while the switch is off on one side; the switch decides only
        /// whether the host sends its results and whether a joined copy uses them (<see cref="ScriptRollOn"/>).
        /// </summary>
        string ScriptRole
        {
            get
            {
                if (Session == null) return null;
                if (Session.Mode == SessionMode.Host) return "host";
                if (Session.Mode == SessionMode.Client && Main.HostDecidesOutcomes) return "client";
                return null;
            }
        }

        static double ScriptNow { get { return Time.realtimeSinceStartup; } }

        /// <summary>Host: this run's result (null: the run gave none, e.g. no branch ran): sent as a decision, or as a skip; with the switch off only counted.</summary>
        void ScriptDecide(string name, string kind, string value)
        {
            string subject = Scriptroll.Key(name, kind);
            if (!ScriptRollOn) { Session.DecideHost.Count(Decisions.Script, subject); return; }
            if (value == null) { Session.DecideHost.DecideSkip(Decisions.Script, subject, ScriptNow); return; }
            Session.DecideHost.Decide(Decisions.Script, subject, value, ScriptNow);
            if (Session.DecideHost.Counters(Decisions.Script).Sent == 0 && Session.DecideHost.Pending == 1) Log("Co-op: scripted rolls: the host's results are sent to the other players (first: " + kind + " " + name + " = " + value + ")");
        }

        /// <summary>
        /// Joined copy: this copy runs the element once more. The host's result for this run (null: roll your own) and the
        /// run's occurrence. With the switch off the run is only counted. Scripted elements cannot wait (RunAction is
        /// synchronous inside its parent list and its element context).
        /// </summary>
        string ScriptTake(string name, string kind, out long occ)
        {
            string subject = Scriptroll.Key(name, kind);
            occ = -1;
            if (!ScriptRollOn) { Session.DecideStore.Pass(Decisions.Script, subject); return null; }
            DecisionAnswer a = Session.DecideStore.Ask(Decisions.Script, subject, false, 0, ScriptNow);
            occ = a.Occ;
            return a.Verdict == DecisionVerdict.Use ? a.Value : null;
        }

        /// <summary>Joined copy: the value it rolled itself for a run (kept to compare with the host's, should it come late).</summary>
        void ScriptOwn(string name, string kind, long occ, string value)
        {
            if (occ < 0) return;
            Session.DecideStore.Own(Decisions.Script, Scriptroll.Key(name, kind), occ, value);
            if (_scriptOwnSaid++ < 20) Log("Co-op: scripted rolls: no result from the host for run " + occ + " of " + kind + " " + name + "; this copy rolled its own (" + value + ")");
        }

        /// <summary>The host's result for a run could not be used here.</summary>
        void ScriptUnforced(string name, string kind, long occ, string why)
        {
            if (occ >= 0) Session.DecideStore.Unforced(Decisions.Script, Scriptroll.Key(name, kind), occ, why);
        }

        /// <summary>"script.roll" was the topic before #433 step 3: a host of another build sends it; ignored (results come on "host.decide").</summary>
        bool ScriptMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != Scriptroll.Topic) return false;
            Once("script-old", "Co-op: scripted rolls: the host sends them the old way (\"script.roll\", another build); ignored, each copy rolls its own");
            return true;
        }

        /// <summary>Session stopped: open scopes go (the store belongs to the session).</summary>
        void ScriptForget() { _scriptScopes.Clear(); _scriptUnitOcc.Clear(); TriggerholdForget(); }

        /// <summary>
        /// This copy loaded a save (#429): when it is the host's save sent for loading, the session takes the host's table
        /// right after (DecisionStore.Loaded); any other load drops the results and own rolls from before it.
        /// </summary>
        void ScriptRealign()
        {
            _scriptScopes.Clear(); _scriptUnitOcc.Clear(); TriggerholdForget();
            if (Session != null && Session.Mode == SessionMode.Client && Session.DecideStore.PendingEpoch < 0) Session.DecideStore.LoadedUnannounced();
        }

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
                s.Apply = ScriptRollOn;
                if (role == "client") s.Forced = ScriptTake(s.Name, kind, out s.Occ);   // counted at the run; the host counts it at the end (a skip when its rule never fired)
            }
            _scriptScopes.Add(s);
        }

        /// <summary>Postfix on RollSkillCheck / RollPartySkillCheck.RunAction (via Hooks).</summary>
        public void ScriptCheckEnd()
        {
            if (_scriptScopes.Count == 0) return;
            ScriptScope s = _scriptScopes[_scriptScopes.Count - 1];
            _scriptScopes.RemoveAt(_scriptScopes.Count - 1);
            if (!s.Done && s.Key != null && ScriptRole == "host") ScriptDecide(s.Name, s.Kind, null);   // the rule never fired: the run still counts, as a skip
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
            if (role == "host") { ScriptDecide(s.Name, kind, Scriptroll.Passed(passed)); return; }
            if (role != "client") return;
            if (s.Forced == null) { ScriptOwn(s.Name, kind, s.Occ, Scriptroll.Passed(passed)); return; }
            if ((s.Forced == "1") != passed)
            {
                ScriptUnforced(s.Name, kind, s.Occ, "a natural 1 or 20 decides here");
                Once("script-unforced-" + s.Name, "Co-op: scripted rolls: the host's " + kind + " result for " + s.Name + " could not be forced here (a natural 1 or 20 decides; the game clamps the die); this copy " + (passed ? "passed" : "failed"));
            }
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
            bool on = ScriptRollOn;
            if (!on && role == "host") { Session.DecideHost.Count(Decisions.Script, Scriptroll.Key(ElementName(action), Scriptroll.Pick)); return true; }   // counted only; the game picks
            ActionAndWeight[] all = action.Actions ?? new ActionAndWeight[0];
            string name = ElementName(action);
            int index = -1;
            long occ = -1;
            if (role == "client")
            {
                index = Scriptroll.ParseIndex(ScriptTake(name, Scriptroll.Pick, out occ));
                if (!on) return true;   // counted only (ScriptTake passed the run); the game picks
                if (index >= all.Length) { ScriptUnforced(name, Scriptroll.Pick, occ, "not one of this copy's " + all.Length + " branches"); Once("script-pick-range-" + name, "Co-op: scripted rolls: the host's pick for " + name + " is not one of this copy's " + all.Length + " branches; this copy rolls its own"); index = -1; }
                if (index >= 0)
                {
                    ScriptNotePick(index);
                    ran = true;
                    if (all[index].Action != null) all[index].Action.Run();
                    return false;
                }
            }
            var weights = new int[all.Length];
            var allowed = new bool[all.Length];
            for (int i = 0; i < all.Length; i++) { weights[i] = all[i].Weight; allowed[i] = all[i].Conditions == null || all[i].Conditions.Check(null); }
            int roll = UnityEngine.Random.Range(0, Scriptroll.WeightSum(weights, allowed));
            index = Scriptroll.PickWeighted(weights, allowed, roll);
            ScriptNotePick(index);
            if (role == "host") ScriptDecide(name, Scriptroll.Pick, index >= 0 ? Scriptroll.Index(index) : null);   // every run counts, also one that runs no branch (a skip)
            else if (index >= 0) ScriptOwn(name, Scriptroll.Pick, occ, Scriptroll.Index(index));
            if (index >= 0)
            {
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
            long occ;
            string id = ScriptTake(name, Scriptroll.Unit, out occ);
            _scriptUnitOcc[name] = occ;   // for the postfix, when this copy picks its own
            if (id == null) return null;
            UnitEntityData unit = FindUnit(id);
            if (unit == null || !ScriptPartyCandidate(evaluator, unit))
            {
                ScriptUnforced(name, Scriptroll.Unit, occ, "not a party member this copy could pick");
                _scriptUnitOcc[name] = -1;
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
            string role = ScriptRole, name = ElementName(evaluator);
            if (role == "host") { ScriptDecide(name, Scriptroll.Unit, picked != null ? picked.UniqueId : null); return; }   // every run counts, also one that found nobody (a skip)
            long occ;
            if (role != "client" || picked == null || !_scriptUnitOcc.TryGetValue(name, out occ)) return;
            _scriptUnitOcc.Remove(name);
            ScriptOwn(name, Scriptroll.Unit, occ, HostId(picked));
        }

        /// <summary>For the bot's answer on a joined copy: how many of the n runs rolled their own (#429).</summary>
        string ScriptOwnNote(int ownBefore, int n)
        {
            if (ScriptRole != "client") return "";
            int own = Session.DecideStore.Counters(Decisions.Script).Own - ownBefore;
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
                if (!ScriptRollOn) return "ok: 'scriptrolls' is off here; nothing to wait for";
                string key = w[1] == "pick" ? Scriptroll.Key("coopbot-pick", Scriptroll.Pick) : Scriptroll.Key("coopbot-check-" + w[2] + "-" + w[3], Scriptroll.Party);
                int ready = Session.DecideStore.ReadyFor(Decisions.Script, key);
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
                    int own0 = ScriptOwnCount;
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
                int passed0 = _scriptPassed, checked0 = _scriptChecked, ownBefore = ScriptOwnCount;
                for (int i = 0; i < n; i++) check.RunAction();
                if (_scriptChecked == checked0) return "ok: " + n + " run; results not noted (switch off or no session)";
                return "ok: " + (_scriptPassed - passed0) + " of " + (_scriptChecked - checked0) + " passed; switch " + (ScriptRollOn ? "on" : "off") + ScriptOwnNote(ownBefore, n);
            }
            if (w[0] == "script-names")
            {
                // #433 open question 3: are scripted roll elements' names unique? Only the elements this copy has loaded so far.
                var seen = new Dictionary<string, int>();
                int n = 0;
                foreach (UnityEngine.Object o in Resources.FindObjectsOfTypeAll(typeof(Element)))
                {
                    var e = o as Element;
                    if (e == null || !(e is RollSkillCheck || e is RollPartySkillCheck || e is RandomAction || e is RandomPartyUnit)) continue;
                    string nm = ElementName(e);
                    if (nm.StartsWith("coopbot-")) continue;
                    n++;
                    int c; seen.TryGetValue(e.GetType().Name + "|" + nm, out c); seen[e.GetType().Name + "|" + nm] = c + 1;
                }
                var dup = new List<string>();
                foreach (var kv in seen) if (kv.Value > 1) dup.Add(kv.Key + " x" + kv.Value);
                return "ok: " + n + " scripted roll elements loaded, " + dup.Count + " names used more than once" + (dup.Count > 0 ? ": " + string.Join(", ", dup.GetRange(0, System.Math.Min(5, dup.Count)).ToArray()) : "");
            }
            if (w[0] != "script-rolls") return null;
            return "ok: switch " + (ScriptRollOn ? "on" : "off") + "; " + (session != null ? session.DecisionsReport(Decisions.Script) : "no session");
        }

        int ScriptOwnCount { get { return Session != null ? Session.DecideStore.Counters(Decisions.Script).Own : 0; } }
#else
        void ScriptBeforeSkillCheck(Kingmaker.RuleSystem.Rules.RuleSkillCheck check) { }
        void ScriptAfterSkillCheck(Kingmaker.RuleSystem.Rules.RuleSkillCheck check) { }
        string ScriptBotAction(string[] w, Session session) { return null; }
#endif
    }
}
