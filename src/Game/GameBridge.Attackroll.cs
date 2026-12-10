using System;
using System.Collections.Generic;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "attackroll" part (issue #369) and the "visiblehold" part. Game-facing code lives in
    // src/Game/ and src/Main.cs; the rules are in src/Attackroll.cs and src/Visiblehold.cs.
    //
    // Attack rolls (switch "attackhost", opt-in, both copies). Read in 2.1.7b, not seen running:
    // - RuleAttackRoll.OnTrigger(RulebookEventContext) draws every die of an attack through the private static
    //   RulebookEvent.Dice.D(int rolls, DiceType dice): the miss-chance d100 (TryOvercomeTargetConcealmentAndMissChance),
    //   the concealment d100 and its reroll (RuleConcealmentCheck.OnTrigger), the attack d20 (Dice.get_D20, which also
    //   triggers a RuleRollD20 that may reroll), the confirmation d20 and the fortification d100. Its own d20 is not a
    //   RuleRollD20 pre-roll, so m_PreRolledResult cannot fix it; replaying the draws can.
    // - The combat log line and the floating texts are made by IAttackHandler subscribers that OnTrigger raises at its
    //   end (BattleLogManager/CombatTextManager.HandleAttackHitRoll), and on-hit effects (WeaponDebuffOnAttack and the
    //   like) read AttackRoll.IsHit after it: with the host's draws they all show the host's outcome.
    // Host: a prefix on OnTrigger opens a tape; a prefix/postfix pair on Dice.D notes each draw into the innermost open
    // tape; the postfix on OnTrigger sends the tape and outcome on the decision channel (domain "attack", subject
    // "attacker>target" in the host's ids). Joined copy: the prefix asks the store for the same pair's next occurrence.
    // CHOSEN: the swing is never held (canWait false). A rule runs in one go when the animation lands; holding it would
    // mean holding the attack command, which would delay every swing of player 2's own characters by a round trip.
    // So: the host's result is used when it is there (the enemies' attacks, which the host runs first and the joined
    // copy replays); otherwise this copy rolls its own (player 2's own swings, usually), and the host's result, when it
    // comes, is compared and dropped by the store, while its effects come as before: its combat-log line (clog), its
    // hit points and buffs (corrections), and with "visiblehold" on, a death or on-hit buff rolled here is held until
    // the host's correction confirms it. When the replayed outcome still differs from the host's (another AC or bonus
    // here), the postfix sets the host's Result before on-hit effects read it (counted "forced").
    //
    // Visible hold (switch "visiblehold", opt-in, joined copy): a death that this copy's own logic marks (MarkedForDeath
    // by ContextActionKillTarget, ForceKill by GameHelper.KillUnit) while the host's last correction says the unit lives
    // is held in a prefix on UnitLifeController.TickOnUnit (protected override, the one place that turns the marks into
    // a death); a buff added to a unit in the same frame as a save or attack rolled here against it is held in a prefix
    // on BuffCollection.TriggerRuleApplyBuff (private; both AddBuff overloads go through it). The correction loop
    // (GameBridge.cs) then answers each hold: confirmed (let through at once), reverted (marks cleared / buff never
    // added), or after 1.5 s timed out (let through; the normal corrections decide).
    public partial class GameBridge
    {
        static readonly List<AttackTape> _atkTapes = new List<AttackTape>();
        static readonly AttackCounters _atk = new AttackCounters();
        static readonly AttackCompare _atkCompare = new AttackCompare();
        static readonly VisibleHold _vhold = new VisibleHold();
        /// <summary>Local unit id -> Time.frameCount of the last save or attack rolled on this copy for it.</summary>
        static readonly Dictionary<string, int> _vholdLocalFrame = new Dictionary<string, int>();
        /// <summary>Local unit id -> the host's last correction says it lives.</summary>
        static readonly Dictionary<string, bool> _vholdHostAlive = new Dictionary<string, bool>();
        /// <summary>Local unit ids whose last correction carried the host's buffs (only those can answer a held buff).</summary>
        static readonly HashSet<string> _vholdBuffsCarried = new HashSet<string>();
        /// <summary>Set while the correction loop adds a buff itself.</summary>
        public static bool VholdBuffBypass;
        static int _atkSaidFirst;
        static System.Reflection.MethodInfo _atkSetResult;

        static double AtkNow { get { return Time.realtimeSinceStartup; } }

        static string AtkRole
        {
            get
            {
                GameBridge b = Main.Bridge;
                Session s = b == null ? null : b.Session;
                if (s == null) return null;
                if (s.Mode == SessionMode.Host && s.PlayerCount > 1) return "host";
                if (s.Mode == SessionMode.Client && Main.HostDecidesOutcomes) return "client";
                return null;
            }
        }

#if !COOP_STUBS
        static string AtkOutcome(Kingmaker.RuleSystem.Rules.AttackResult r)
        {
            switch (r)
            {
                case Kingmaker.RuleSystem.Rules.AttackResult.Hit: return Attackroll.Hit;
                case Kingmaker.RuleSystem.Rules.AttackResult.CriticalHit: return Attackroll.Crit;
                case Kingmaker.RuleSystem.Rules.AttackResult.Concealment: return Attackroll.Concealment;
                case Kingmaker.RuleSystem.Rules.AttackResult.MirrorImage: return Attackroll.Mirror;
                case Kingmaker.RuleSystem.Rules.AttackResult.Parried: return Attackroll.Parried;
                default: return Attackroll.Miss;
            }
        }

        /// <summary>Hook: prefix on RuleAttackRoll.OnTrigger. Returns the tape for the postfix (null: nothing to do).</summary>
        public static object AttackRollEnter(Kingmaker.RuleSystem.Rules.RuleAttackRoll rule)
        {
            if (rule == null || rule.Initiator == null || rule.Target == null) return null;
            string role = AtkRole;
            if (role == null) return null;
            GameBridge b = Main.Bridge;
            // [IL 2.1.7b] RuleAttackRoll.RuleAttackWithWeapon (public get) is set before the roll is triggered;
            // RuleAttackWithWeapon.IsAttackOfOpportunity (public get) is set by UnitAttackOfOpportunity.OnAction.
            bool opportunity = rule.RuleAttackWithWeapon != null && rule.RuleAttackWithWeapon.IsAttackOfOpportunity;
            string subject = Attackroll.Subject(b.HostId(rule.Initiator), b.HostId(rule.Target), opportunity);
            AttackTape tape;
            if (!FeatureSwitches.On(FeatureSwitches.AttackHost))
            {
                if (role != "client") return null;
                tape = new AttackTape { Subject = subject };   // own roll, kept only for the comparison and the hold
            }
            else if (role == "host") tape = new AttackTape { Subject = subject };
            else
            {
                _atk.Attacks++;
                DecisionAnswer a = b.Session.DecideStore.Ask(Attackroll.Domain, subject, false, 0, AtkNow);
                List<Attackroll.Draw> draws; string outcome;
                if (a.Verdict == DecisionVerdict.Use && Attackroll.Decode(a.Value, out draws, out outcome))
                {
                    tape = new AttackTape(draws, outcome) { Subject = subject, Occ = a.Occ };
                    _atk.Replayed++;
                }
                else
                {
                    if (a.Verdict == DecisionVerdict.Use) b.Session.DecideStore.Unforced(Attackroll.Domain, subject, a.Occ, "unreadable");
                    tape = new AttackTape { Subject = subject, Occ = a.Verdict == DecisionVerdict.RollOwn ? a.Occ : -1 };
                    _atk.Own++;
                }
            }
            _atkTapes.Add(tape);
            return tape;
        }

        /// <summary>Hook: postfix on RuleAttackRoll.OnTrigger.</summary>
        public static void AttackRollLeave(Kingmaker.RuleSystem.Rules.RuleAttackRoll rule, object state)
        {
            var tape = state as AttackTape;
            if (tape == null) return;
            int at = _atkTapes.LastIndexOf(tape);
            if (at >= 0) _atkTapes.RemoveRange(at, _atkTapes.Count - at);
            GameBridge b = Main.Bridge;
            if (b == null || b.Session == null || rule == null) return;
            string here = AtkOutcome(rule.Result);
            string role = AtkRole;
            if (role == "host")
            {
                // Occurrences follow the order the attacks STARTED in, as the joined copy asks at the start: an attack
                // rolled inside another (same pair) is decided after the one around it.
                string v = Attackroll.Encode(tape.Draws, here);
                var mine = new List<string[]> { new[] { tape.Subject, v } };
                if (tape.After != null) mine.AddRange(tape.After);
                if (at > 0) { var outer = _atkTapes[at - 1]; if (outer.After == null) outer.After = new List<string[]>(); outer.After.AddRange(mine); return; }
                foreach (string[] d in mine)
                {
                    if (d[1] == null) b.Session.DecideHost.DecideSkip(Attackroll.Domain, d[0], AtkNow);
                    else b.Session.DecideHost.Decide(Attackroll.Domain, d[0], d[1], AtkNow);
                }
                if (_atkSaidFirst++ == 0) b.Log("Co-op: attacks: the host's attack dice are sent to the other players (first: " + tape.Subject + " " + (v ?? "skip") + ")");
                return;
            }
            if (role != "client") return;
            string from = b.HostId(rule.Initiator), to = b.HostId(rule.Target);
            if (tape.Replaying)
            {
                if (tape.Off) { _atk.OffTape++; b.Session.DecideStore.Unforced(Attackroll.Domain, tape.Subject, tape.Occ, "this copy drew other dice than the host"); }
                if (tape.Unused) _atk.Unused++;
                if (!Attackroll.Agree(tape.HostOutcome, here))
                {
                    _atk.OutcomeDiffers++;
                    if (AtkForce(rule, tape.HostOutcome)) { _atk.Forced++; here = tape.HostOutcome; }
                    b.Once("atk-differs", "Co-op: attacks: the host's dice gave another result here (" + tape.Subject + ": host " + tape.HostOutcome + ", here " + here + "); the host's result is set before on-hit effects (first time; counted)");
                }
            }
            else
            {
                if (tape.Occ >= 0) b.Session.DecideStore.Own(Attackroll.Domain, tape.Subject, tape.Occ, Attackroll.Encode(tape.Draws, here));
                VholdNoteLocal(rule.Target);
            }
            _atkCompare.Own(from, to, here, tape.Replaying, rule.RuleAttackWithWeapon != null && rule.RuleAttackWithWeapon.IsAttackOfOpportunity);
        }

        /// <summary>The host's outcome set on this copy's rule (a hit, critical, miss or concealment; an image or parry is left alone).</summary>
        static bool AtkForce(Kingmaker.RuleSystem.Rules.RuleAttackRoll rule, string host)
        {
            Kingmaker.RuleSystem.Rules.AttackResult r;
            if (host == Attackroll.Hit) r = Kingmaker.RuleSystem.Rules.AttackResult.Hit;
            else if (host == Attackroll.Crit) r = Kingmaker.RuleSystem.Rules.AttackResult.CriticalHit;
            else if (host == Attackroll.Miss) r = Kingmaker.RuleSystem.Rules.AttackResult.Miss;
            else if (host == Attackroll.Concealment) r = Kingmaker.RuleSystem.Rules.AttackResult.Concealment;
            else return false;
            try
            {
                // Result has a private setter (checked in 2.1.7b: set_Result non-public).
                if (_atkSetResult == null) _atkSetResult = typeof(Kingmaker.RuleSystem.Rules.RuleAttackRoll).GetProperty("Result").GetSetMethod(true);
                if (_atkSetResult == null) return false;
                _atkSetResult.Invoke(rule, new object[] { r });
                return true;
            }
            catch (Exception) { return false; }
        }

#endif

        /// <summary>Hook: prefix on Dice.D. True with <paramref name="value"/>: use the host's draw instead of rolling.</summary>
        public static bool AttackDiceReplay(int dice, int rolls, out int value)
        {
            value = 0;
            int n = _atkTapes.Count;
            return n > 0 && _atkTapes[n - 1].Next(dice, rolls, out value);
        }

        /// <summary>Hook: postfix on Dice.D: the value the game used, into the innermost open tape.</summary>
        public static void AttackDiceNote(int dice, int rolls, int value)
        {
            int n = _atkTapes.Count;
            if (n > 0) _atkTapes[n - 1].Note(dice, rolls, value);
        }

        // ---------------------------------------------------------------- visible hold

        static bool VholdOn { get { return FeatureSwitches.On(FeatureSwitches.VisibleHold) && AtkRole == "client"; } }

        /// <summary>This copy rolled a save or an attack for <paramref name="unit"/> now.</summary>
        static void VholdNoteLocal(UnitEntityData unit)
        {
            if (unit == null || !FeatureSwitches.On(FeatureSwitches.VisibleHold)) return;
            if (_vholdLocalFrame.Count > 512) _vholdLocalFrame.Clear();
            _vholdLocalFrame[unit.UniqueId] = Time.frameCount;
        }

        static void VholdExpire()
        {
            if (_vhold.Count == 0) return;
            foreach (string k in _vhold.Expire(AtkNow))
                if (Main.Bridge != null) Main.Bridge.Once("vhold-timeout", "Co-op: visible hold: no answer from the host's corrections within " + VisibleHold.MaxSeconds + " s for " + k + "; let through (first time; counted)");
        }

        /// <summary>Hook: prefix on UnitLifeController.TickOnUnit. True: skip this tick (a death rolled here is held).</summary>
        public static bool VholdHoldsDeath(UnitEntityData unit)
        {
            if (unit == null || !VholdOn) return false;
            var state = unit.Descriptor.State;
            if (state.IsDead || !(state.MarkedForDeath || state.ForceKill)) return false;
            VholdExpire();
            string key = VisibleHold.KillKey(unit.UniqueId);
            if (_vhold.IsHeld(key)) return true;
            bool alive;
            if (!_vholdHostAlive.TryGetValue(unit.UniqueId, out alive) || !alive) return false;   // the host's death, or nothing known: as before
            if (!_vhold.Hold(key, unit.UniqueId, AtkNow)) return false;
            if (_vhold.Held == 1 && Main.Bridge != null) Main.Bridge.Log("Co-op: visible hold: " + unit.CharacterName + "'s death was rolled on this copy; it waits for the host's correction (first time)");
            return true;
        }

        /// <summary>Correction loop, a unit alive here: the host's word on it; a held death is let through or taken back.</summary>
        void VholdKillAnswer(UnitEntityData unit, bool hostDead, bool buffsCarried)
        {
            if (!FeatureSwitches.On(FeatureSwitches.VisibleHold)) return;
            _vholdHostAlive[unit.UniqueId] = !hostDead;
            if (buffsCarried) _vholdBuffsCarried.Add(unit.UniqueId); else _vholdBuffsCarried.Remove(unit.UniqueId);
            if (_vhold.Count == 0) return;
            VisibleHold.Verdict v = _vhold.Host(VisibleHold.KillKey(unit.UniqueId), hostDead, AtkNow);
            if (v != VisibleHold.Verdict.Reverted) return;
            var state = unit.Descriptor.State;
            state.MarkedForDeath = false; state.ForceKill = false;
            Once("vhold-revert", "Co-op: visible hold: " + unit.CharacterName + " lives on the host; the death rolled here is not shown (first time; counted)");
        }

        /// <summary>Hook: prefix on BuffCollection.TriggerRuleApplyBuff. True: the buff is held (not added now).</summary>
        public bool VholdHoldsBuff(UnitEntityData unit, Kingmaker.UnitLogic.Buffs.Blueprints.BlueprintBuff blueprint)
        {
            if (unit == null || blueprint == null || VholdBuffBypass || !VholdOn || !SyncBuffs) return false;
            int frame;
            if (!_vholdLocalFrame.TryGetValue(unit.UniqueId, out frame) || frame != Time.frameCount) return false;
            if (SkipBuff(blueprint) || !_vholdBuffsCarried.Contains(unit.UniqueId)) return false;   // a buff the corrections never bring, or a unit whose buffs the host does not send
            VholdExpire();
            if (!_vhold.Hold(VisibleHold.BuffKey(unit.UniqueId, blueprint.AssetGuid), unit.UniqueId, AtkNow)) return false;
            if (_vhold.Held == 1) Log("Co-op: visible hold: buff " + blueprint.name + " on " + unit.CharacterName + " came from a roll on this copy; it waits for the host's correction (first time)");
            return true;
        }

        /// <summary>Correction loop: true when the host has a buff this copy held (add it now, no second correction needed).</summary>
        bool VholdBuffAnswer(UnitEntityData unit, string guid, bool hostHas)
        {
            if (_vhold.Count == 0) return false;
            return _vhold.Host(VisibleHold.BuffKey(unit.UniqueId, guid), hostHas, AtkNow) == VisibleHold.Verdict.Confirmed;
        }

        /// <summary>Correction loop: the held buffs of a unit that the host does not have (reverted: never shown).</summary>
        void VholdBuffsMissing(UnitEntityData unit, ICollection<string> hostGuids)
        {
            if (_vhold.Count == 0) return;
            string prefix = unit.UniqueId + "|+";
            foreach (string k in _vhold.KeysOf(unit.UniqueId))
                if (k.StartsWith(prefix, StringComparison.Ordinal) && !hostGuids.Contains(k.Substring(prefix.Length)))
                    _vhold.Host(k, false, AtkNow);
        }

#if !COOP_STUBS
        /// <summary>Saves rolled on this copy, for the hold (no Harmony hook: the game's event bus).</summary>
        sealed class VholdSaveWatcher : Kingmaker.PubSubSystem.IGlobalRulebookHandler<Kingmaker.RuleSystem.Rules.RuleSavingThrow>
        {
            public void OnEventAboutToTrigger(Kingmaker.RuleSystem.Rules.RuleSavingThrow evt) { }
            public void OnEventDidTrigger(Kingmaker.RuleSystem.Rules.RuleSavingThrow evt)
            {
                try { if (evt != null) VholdNoteLocal(evt.Initiator); } catch (Exception) { }
            }
        }
        VholdSaveWatcher _vholdWatcher;
        bool _vholdSubscribed;
#endif

        /// <summary>Per frame: the save watcher follows the switch; held effects time out.</summary>
        void AttackrollTick(Session session)
        {
#if !COOP_STUBS
            bool want = session != null && session.Mode == SessionMode.Client && FeatureSwitches.On(FeatureSwitches.VisibleHold);
            if (want != _vholdSubscribed)
            {
                _vholdSubscribed = want;
                if (_vholdWatcher == null) _vholdWatcher = new VholdSaveWatcher();
                if (want) Kingmaker.PubSubSystem.EventBus.Subscribe(_vholdWatcher);
                else { Kingmaker.PubSubSystem.EventBus.Unsubscribe(_vholdWatcher); _vhold.Clear(); _vholdHostAlive.Clear(); _vholdBuffsCarried.Clear(); _vholdLocalFrame.Clear(); }
            }
#endif
            VholdExpire();
            if (_atkWait.Waiting > 0 && AtkRole != "client") _atkWait.Clear();
            if (_spellAtkWait.Waiting > 0 && AtkRole != "client") _spellAtkWait.Clear();
        }

        // Bot actions:
        //   attack-log [reset|expect-agree [min]]   the attack results of this copy against the host's combat-log lines
        //                                           (joined copy), paired per attacker/target; expect-agree fails unless
        //                                           at least min (default 5) are paired and none differs
        //   attack-state                            the switches and the counters of all parts
        //   attack-wait expect [maxLate]            joined copy: at least one swing was held and at most maxLate (0) host results came after an own roll
        string AttackrollBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "attack-log" && w[0] != "attack-state" && w[0] != "attack-wait")) return null;
            bool client = session != null && session.Mode == SessionMode.Client;
            if (w[0] == "attack-state")
                return "ok: attackhost " + (FeatureSwitches.On(FeatureSwitches.AttackHost) ? "on" : "off") + ", visiblehold " + (FeatureSwitches.On(FeatureSwitches.VisibleHold) ? "on" : "off")
                    + "; " + (client ? _atk.Report() + "; " + session.DecisionsReport(Attackroll.Domain) : session != null ? session.DecisionsReport(Attackroll.Domain) : "no session")
                    + "; hold " + _vhold.Report() + "; wait " + (FeatureSwitches.On(FeatureSwitches.AttackWait) ? "on " : "off ") + _atkWait.Report() + "; spells " + _spellAtkWait.Report()
                    + (session != null && session.DecideStore != null ? "; " + session.DecideStore.Lag.Report() : "");
            if (w[0] == "attack-wait")
            {
                // attack-wait expect [maxLate]: on a joined copy, host results that came after this copy rolled its own are at most maxLate (default 0)
                if (!client) return "fail: attack-wait is for a joined copy";
                int maxLate = 0;
                if (w.Length > 2) int.TryParse(w[2], out maxLate);
                // Counted since "attack-log reset" (PC run q886: earlier scenarios' late results failed this one).
                DecisionCounters dc = session.DecideStore.Counters(Attackroll.Domain);
                int late, held;
                bool ok = _atkWait.ExpectSinceMark(AttackLateCount(session), maxLate, out held, out late);
                return (ok ? "ok: " : "fail: ") + (held == 0 ? "no swing was held since attack-log reset (is the lag on? needs attackwait on)" : late + " host results came after this copy rolled its own since attack-log reset (allowed " + maxLate + "), " + held + " swing(s) held")
                    + "; in the session: wait " + _atkWait.Report() + "; used " + dc.Used + " own " + dc.Own + " lateDiffers " + dc.LateDiffers + " lateSame " + dc.LateSame + " lateUnseen " + dc.LateUnseen + "; " + session.DecideStore.Lag.Report();
            }
            if (w.Length > 1 && w[1] == "reset") { _atkCompare.Reset(); _atkWait.Mark(AttackLateCount(session)); return "ok: attack comparison reset"; }
            if (w.Length > 1 && w[1] == "expect-agree")
            {
                if (!client) return "fail: expect-agree is for a joined copy";
                int min = 5;
                if (w.Length > 2) int.TryParse(w[2], out min);
                string why;
                return (_atkCompare.Pass(min, out why) ? "ok: " : "fail: ") + why + "; " + _atkCompare.Report();
            }
            return "ok: " + (client ? _atkCompare.Report() : "the host's results go out with its combat-log lines (clog)");
        }

        /// <summary>The attack domain's host results that came after this copy rolled its own (0 with no store).</summary>
        static int AttackLateCount(Session session)
        {
            if (session == null || session.DecideStore == null) return 0;
            DecisionCounters dc = session.DecideStore.Counters(Attackroll.Domain);
            return dc.LateDiffers + dc.LateSame + dc.LateUnseen;
        }

        /// <summary>Clog (client): one of the host's attack lines, for the comparison.</summary>
        void AttackrollHostLine(ClogEntry e)
        {
            if (e != null && e.Kind == Clog.Attack) _atkCompare.Host(e.From, e.To, e.Result, e.Stat == Attackroll.OpportunityStat);
        }
    }
}
