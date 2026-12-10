using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "clog" part (issue #91, step 1 of #41). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // A joined player's copy skips RuleDealDamage/RuleHealDamage.OnTrigger (the host decides outcomes), which also
    // removes the game's damage lines; its attack lines come from its own dice, which the host ignores. Now the host
    // sends its own results: one subscriber on the game's event bus (IGlobalRulebookHandler<T>.OnEventDidTrigger for
    // RuleAttackRoll, RuleDealDamage, RuleHealDamage, RuleSavingThrow and RuleSkillCheck; no Harmony hook) queues a
    // compact entry per finished rule while somebody is joined, and four times a second the waiting entries go out as
    // one "clog.batch" message. A joined copy in the same area writes one line per entry into its combat log, through
    // the same BattleLogView.AddLogEntry call as the trap line (GameBridge.Traps.cs). Display only: the host only
    // reads finished rules, the client only adds log lines. The client's own attack lines stay for now (step 3 of #41
    // removes them), which is why the host's lines end with "on the host". Switch "clog" (both sides, default on).
    // The entry, the batch text, the cap and the wording are in src/Clog.cs. Nothing here has run in the game.
    //
    // Steps 2 and 3 of #41. Step 2 (switch "clog"): a joined copy also puts the host's damage and healing numbers over
    // the target, through the target's own CombatTextManager.AddCombatText(text, color, shake, sprite) (public in
    // 2.1.7b), with the colours and the "Show damage" option the game itself uses (UIRoot.DamageColorEnemy/Ally,
    // UIRoot.HealColor, SettingsRoot.Instance.ShowDamageOnCombatText read as CombatTextManager.SettingForbids does);
    // only while this copy's own damage and healing rules are skipped (else the game shows its own: no double numbers).
    // A unit's manager is found with FindObjectsOfType<CombatTextManager>() and GetSubscribingUnit(), kept in a map
    // that is rebuilt on a miss at most once a second. Step 3 (switch "clogquiet", client): prefixes in Main.cs on
    // BattleLogManager.HandleAttackHitRoll, CombatTextManager.HandleAttackHitRoll (the floating "miss") and
    // CombatTextManager.OnEventDidTrigger(RuleSavingThrow) hold back this copy's own texts while the host is heard
    // from (ClogGate: a batch, or the host's heartbeat, an empty batch every 10 s, within 25 s); the host's misses
    // are then shown over the target instead. A host without this sends no heartbeat, so its players keep their lines.
    public partial class GameBridge
    {
        readonly ClogQueue _clogQueue = new ClogQueue();
        bool _clogSubscribed;
        /// <summary>Host: batches sent. Client: batches and entries received, lines written, entries the host dropped
        /// (its own count, from the batches), entries left out here (another area, an unknown kind).</summary>
        int _clogSent, _clogBatches, _clogEntries, _clogLines, _clogHostDrops, _clogLeftOut;
        readonly Dictionary<string, int> _clogSkillCounts = new Dictionary<string, int>();
        float _clogSkillSaidAt, _clogSentAt = -100f;
        /// <summary>Client, step 2: floating texts shown, and left out (no unit here, no text manager found, the unit
        /// off screen, the game's option says no).</summary>
        int _clogTexts, _clogTextsNoUnit, _clogTextsNoManager, _clogTextsOffScreen, _clogTextsOption;
        /// <summary>Client, step 3: whether the host is sending (see ClogGate). Static: the prefixes in Main.cs ask it.</summary>
        static readonly ClogGate _clogGate = new ClogGate();
        /// <summary>Set by Main: the three step-3 prefixes are installed.</summary>
        public static bool ClogLogAttackHooked, ClogTextAttackHooked, ClogTextSaveHooked;

        static bool ClogQuietOn { get { return FeatureSwitches.On(FeatureSwitches.Clog) && FeatureSwitches.On(FeatureSwitches.ClogQuiet); } }

        /// <summary>
        /// Step 3, asked by the prefixes in Main.cs: true when this copy's own attack line (<paramref name="logLine"/>)
        /// or floating attack/save text is held back: a joined copy whose host decides outcomes, both switches on, and
        /// the host heard from lately. Counts what it holds back and what it lets through.
        /// </summary>
        public static bool ClogHidesLocal(bool logLine)
        {
            return _clogGate.Hides(Time.realtimeSinceStartup, Main.HostDecidesOutcomes && ClogQuietOn, logLine);
        }

        bool ClogHostActive
        {
            get
            {
                Session session = Session;
                return session != null && session.Mode == SessionMode.Host && session.PlayerCount > 1 && FeatureSwitches.On(FeatureSwitches.Clog);
            }
        }

#if !COOP_STUBS
        sealed class ClogWatcher :
            Kingmaker.PubSubSystem.IGlobalRulebookHandler<Kingmaker.RuleSystem.Rules.RuleAttackRoll>,
            Kingmaker.PubSubSystem.IGlobalRulebookHandler<Kingmaker.RuleSystem.Rules.Damage.RuleDealDamage>,
            Kingmaker.PubSubSystem.IGlobalRulebookHandler<Kingmaker.RuleSystem.Rules.Damage.RuleHealDamage>,
            Kingmaker.PubSubSystem.IGlobalRulebookHandler<Kingmaker.RuleSystem.Rules.RuleSavingThrow>,
            Kingmaker.PubSubSystem.IGlobalRulebookHandler<Kingmaker.RuleSystem.Rules.RuleSkillCheck>
        {
            public GameBridge Bridge;
            public void OnEventAboutToTrigger(Kingmaker.RuleSystem.Rules.RuleAttackRoll evt) { }
            public void OnEventAboutToTrigger(Kingmaker.RuleSystem.Rules.Damage.RuleDealDamage evt) { }
            public void OnEventAboutToTrigger(Kingmaker.RuleSystem.Rules.Damage.RuleHealDamage evt) { }
            public void OnEventAboutToTrigger(Kingmaker.RuleSystem.Rules.RuleSavingThrow evt) { }
            public void OnEventAboutToTrigger(Kingmaker.RuleSystem.Rules.RuleSkillCheck evt) { }

            public void OnEventDidTrigger(Kingmaker.RuleSystem.Rules.RuleAttackRoll evt)
            {
                try
                {
                    if (evt == null || !Bridge.ClogHostActive) return;
                    string result;
                    switch (evt.Result)
                    {
                        case Kingmaker.RuleSystem.Rules.AttackResult.Hit: result = "hit"; break;
                        case Kingmaker.RuleSystem.Rules.AttackResult.CriticalHit: result = "crit"; break;
                        case Kingmaker.RuleSystem.Rules.AttackResult.Concealment: result = "concealment"; break;
                        case Kingmaker.RuleSystem.Rules.AttackResult.MirrorImage: result = "mirror"; break;
                        case Kingmaker.RuleSystem.Rules.AttackResult.Parried: result = "parried"; break;
                        default: result = "miss"; break;
                    }
                    Bridge.ClogAdd(new ClogEntry { Kind = Clog.Attack, From = Bridge.ClogId(evt.Initiator), To = Bridge.ClogId(evt.Target),
                        Roll = evt.Roll, Bonus = evt.AttackBonus, Against = evt.TargetAC, Result = result,
                        Stat = evt.RuleAttackWithWeapon != null && evt.RuleAttackWithWeapon.IsAttackOfOpportunity ? Attackroll.OpportunityStat : "" });   // q930005: the comparison pairs these apart
                }
                catch (Exception ex) { Bridge.ClogFailed(ex); }
            }

            public void OnEventDidTrigger(Kingmaker.RuleSystem.Rules.Damage.RuleDealDamage evt)
            {
                try
                {
                    if (evt == null || evt.IsFake || !Bridge.ClogHostActive) return;
                    Bridge.ClogAdd(new ClogEntry { Kind = Clog.Damage, From = Bridge.ClogId(evt.Initiator), To = Bridge.ClogId(evt.Target), Amount = evt.Damage });
                }
                catch (Exception ex) { Bridge.ClogFailed(ex); }
            }

            public void OnEventDidTrigger(Kingmaker.RuleSystem.Rules.Damage.RuleHealDamage evt)
            {
                try
                {
                    if (evt == null || evt.Value <= 0 || !Bridge.ClogHostActive) return;
                    Bridge.ClogAdd(new ClogEntry { Kind = Clog.Heal, From = Bridge.ClogId(evt.Initiator), To = Bridge.ClogId(evt.Target), Amount = evt.Value });
                }
                catch (Exception ex) { Bridge.ClogFailed(ex); }
            }

            public void OnEventDidTrigger(Kingmaker.RuleSystem.Rules.RuleSavingThrow evt)
            {
                try
                {
                    if (evt == null || !Bridge.ClogHostActive) return;
                    int d20 = evt.D20;
                    Bridge.ClogAdd(new ClogEntry { Kind = Clog.Save, From = Bridge.ClogId(evt.Initiator), Roll = d20, Bonus = evt.RollResult - d20,
                        Against = evt.DifficultyClass, Result = evt.IsPassed ? "pass" : "fail", Stat = evt.Type.ToString() });
                }
                catch (Exception ex) { Bridge.ClogFailed(ex); }
            }

            public void OnEventDidTrigger(Kingmaker.RuleSystem.Rules.RuleSkillCheck evt)
            {
                try
                {
                    if (evt == null || !Bridge.ClogHostActive) return;
                    Bridge.ClogSkill(evt);
                }
                catch (Exception ex) { Bridge.ClogFailed(ex); }
            }
        }
        ClogWatcher _clogWatcher;

        string ClogId(UnitEntityData unit) { return unit == null ? "" : HostId(unit); }

        void ClogAdd(ClogEntry e)
        {
            if (!InGame) return;
            _clogQueue.Add(e);
        }

        void ClogFailed(Exception ex) { Once("clog-entry", "Co-op: clog: a result of the host could not be noted for the others' combat log: " + ex.Message); }

        /// <summary>Host: a finished skill check. Only a party member's, only outside conversations (those go out as
        /// "dialog.check"), and not Perception (it is rolled for every hidden thing passed; its volume is not known
        /// yet, so each skill's count is logged once a minute to decide).</summary>
        void ClogSkill(Kingmaker.RuleSystem.Rules.RuleSkillCheck evt)
        {
            Game game = Game.Instance;
            if (game == null || !InGame) return;
            string stat = evt.StatType.ToString();
            bool party = evt.Initiator != null && game.Player.ControllableCharacters.Contains(evt.Initiator);
            bool talking = game.CurrentMode == GameModeType.Dialog;
            bool perception = evt.StatType == Kingmaker.EntitySystem.Stats.StatType.SkillPerception;
            string bucket = stat + (party ? "" : " (not party)") + (talking ? " (conversation)" : "");
            int n; _clogSkillCounts.TryGetValue(bucket, out n); _clogSkillCounts[bucket] = n + 1;
            if (!party || talking || perception) return;
            int d20 = evt.D20;
            ClogAdd(new ClogEntry { Kind = Clog.Skill, From = ClogId(evt.Initiator), Roll = d20, Bonus = evt.RollResult - d20,
                Against = evt.DC, Result = evt.IsPassed ? "pass" : "fail", Stat = stat });
        }

        void ClogSubscribe(bool want)
        {
            if (want == _clogSubscribed) return;
            _clogSubscribed = want;
            try
            {
                if (want)
                {
                    if (_clogWatcher == null) _clogWatcher = new ClogWatcher { Bridge = this };
                    Kingmaker.PubSubSystem.EventBus.Subscribe(_clogWatcher);
                    Log("Co-op: clog: the host's attack, damage, healing, save and skill-check results are sent to the joined players' combat log");
                }
                else if (_clogWatcher != null)
                {
                    Kingmaker.PubSubSystem.EventBus.Unsubscribe(_clogWatcher);
                    _clogQueue.Clear();
                    Log("Co-op: clog: nobody is joined (or the switch is off); the host's results are no longer noted");
                }
            }
            catch (Exception ex) { Once("clog-subscribe", "Co-op: clog: cannot listen to the game's rules (" + ex.Message + "); the joined players' combat log stays as before"); }
        }

        static readonly Color32 ClogPlain = new Color32(205, 198, 180, 255), ClogHurt = new Color32(214, 120, 104, 255), ClogHealed = new Color32(120, 190, 120, 255);

        /// <summary>Client: one line in the game's combat log (the same call as the trap line).</summary>
        bool ClogWrite(string text, char kind)
        {
            Color32 color = kind == Clog.Damage ? ClogHurt : kind == Clog.Heal ? ClogHealed : ClogPlain;
            var ui = Game.Instance.UI;
            var log = ui == null || ui.BattleLogManager == null ? null : ui.BattleLogManager.LogView;
            if (log == null) return false;
            log.AddLogEntry(text, color, Kingmaker.UI.Log.LogChannel.Combat, null, Kingmaker.UI.Log.PrefixIcon.None);
            return true;
        }

        string ClogName(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            UnitEntityData unit = FindUnit(id);
            return unit == null ? "" : unit.CharacterName;
        }
        /// <summary>
        /// Step 3: the target's text manager for the units of this area. A map from unit to manager, rebuilt from
        /// FindObjectsOfType when a unit is not in it (at most once a second). A nested class, so the game type stays
        /// out of GameBridge's own fields (tools/coretypes).
        /// </summary>
        sealed class ClogTextManagers
        {
            readonly Dictionary<UnitEntityData, Kingmaker.UI.CombatText.CombatTextManager> _byUnit = new Dictionary<UnitEntityData, Kingmaker.UI.CombatText.CombatTextManager>();
            float _builtAt = -100f;

            public Kingmaker.UI.CombatText.CombatTextManager For(UnitEntityData unit, float now)
            {
                Kingmaker.UI.CombatText.CombatTextManager m;
                if (_byUnit.TryGetValue(unit, out m) && m != null && m.GetSubscribingUnit() == unit) return m;
                if (now - _builtAt < 1f) return null;
                _builtAt = now;
                _byUnit.Clear();
                foreach (Kingmaker.UI.CombatText.CombatTextManager each in UnityEngine.Object.FindObjectsOfType<Kingmaker.UI.CombatText.CombatTextManager>())
                {
                    UnitEntityData u = each == null ? null : each.GetSubscribingUnit();
                    if (u != null) _byUnit[u] = each;
                }
                return _byUnit.TryGetValue(unit, out m) ? m : null;
            }
        }
        ClogTextManagers _clogManagers;

        /// <summary>
        /// Step 2: the host's number (or, with step 3 holding back this copy's own, its "miss") over the target. Only
        /// what this copy does not show itself: damage while its damage rules are skipped, healing while its healing
        /// rules are skipped, misses while its own floating attack texts are held back.
        /// </summary>
        void ClogFloatText(ClogEntry e)
        {
            char kind = ClogFloat.KindOf(e);
            if (kind == ClogFloat.None) return;
            bool mine = kind == ClogFloat.Number ? OutcomeDamageHooked && Main.HostDecidesOutcomes
                : kind == ClogFloat.Healed ? OutcomeHealHooked && Main.HostDecidesOutcomes
                : ClogTextAttackHooked && Main.HostDecidesOutcomes && ClogQuietOn;
            if (!mine) return;
            UnitEntityData target = FindUnit(e.To);
            if (target == null) { _clogTextsNoUnit++; return; }
            if (_clogManagers == null) _clogManagers = new ClogTextManagers();
            Kingmaker.UI.CombatText.CombatTextManager m = _clogManagers.For(target, Time.realtimeSinceStartup);
            if (m == null)
            {
                _clogTextsNoManager++;
                ClogNote("clog-nomanager", "Co-op: clog: no floating-text holder found for " + target.CharacterName + "; the host's numbers are in the combat log only");
                return;
            }
            if (!m.gameObject.activeInHierarchy) { _clogTextsOffScreen++; return; }   // AddCombatText itself does nothing then
            bool enemy = m.OvertipController != null && m.OvertipController.IsEnemy;
            var settings = Kingmaker.UI.SettingsUI.SettingsRoot.Instance;
            var option = settings == null ? null : kind == ClogFloat.Avoid ? settings.ShowAvoidOnCombatText : settings.ShowDamageOnCombatText;
            if (option != null && ClogFloat.Forbidden((int)option.CurrentState, enemy)) { _clogTextsOption++; return; }
            var root = Game.Instance.BlueprintRoot;
            string text;
            Color color;
            if (kind == ClogFloat.Avoid)
            {
                Kingmaker.RuleSystem.Rules.AttackResult result = e.Result == "concealment" ? Kingmaker.RuleSystem.Rules.AttackResult.Concealment
                    : e.Result == "mirror" ? Kingmaker.RuleSystem.Rules.AttackResult.MirrorImage
                    : e.Result == "parried" ? Kingmaker.RuleSystem.Rules.AttackResult.Parried : Kingmaker.RuleSystem.Rules.AttackResult.Miss;
                text = root.LocalizedTexts.UserInterfacesText.CombatTexts.GetAvoidText(result);
                color = m.DefaultColor;
            }
            else
            {
                text = ClogFloat.Text(e);
                color = kind == ClogFloat.Healed ? root.UIRoot.HealColor : enemy ? root.UIRoot.DamageColorEnemy : root.UIRoot.DamageColorAlly;
            }
            if (string.IsNullOrEmpty(text)) return;
            m.AddCombatText(text, color, false, null);
            if (_clogTexts++ == 0) Log("Co-op: clog: the host's numbers are shown over the units (first: '" + text + "' over " + target.CharacterName + ")");
        }
#else
        void ClogFloatText(ClogEntry e) { }
        void ClogSubscribe(bool want) { _clogSubscribed = want; }
        bool ClogWrite(string text, char kind) { return false; }
        string ClogName(string id) { return ""; }
#endif

        readonly Dictionary<string, float> _clogNotedAt = new Dictionary<string, float>();

        /// <summary>One log line per key at most every 30 s.</summary>
        void ClogNote(string key, string text)
        {
            float now = Time.realtimeSinceStartup, at;
            if (_clogNotedAt.TryGetValue(key, out at) && now - at < 30f) return;
            _clogNotedAt[key] = now;
            Log(text);
        }

        /// <summary>Every frame. Host: listen while somebody is joined, and send the waiting entries four times a second.</summary>
        void ClogTick(Session session)
        {
            bool host = ClogHostActive;
            ClogSubscribe(host);
            if (!host || !InGame) return;
            List<ClogEntry> batch = _clogQueue.Take(Time.realtimeSinceStartup);
            // Step 3 of #41: an empty batch every ClogGate.HeartbeatSeconds tells the joined copies that this host sends.
            if (batch == null && Time.realtimeSinceStartup - _clogSentAt >= ClogGate.HeartbeatSeconds) batch = new List<ClogEntry>();
            if (batch != null)
            {
                _clogSentAt = Time.realtimeSinceStartup;
                Session.SendGame("clog.batch", new Dictionary<string, string>
                {
                    { "e", Clog.Encode(batch) }, { "drops", _clogQueue.Drops.ToString() }, { "_area", AreaId }
                });
                _clogSent++;
            }
            if (_clogSkillCounts.Count > 0 && Time.realtimeSinceStartup - _clogSkillSaidAt > 60f)
            {
                _clogSkillSaidAt = Time.realtimeSinceStartup;
                Log("Co-op: clog: skill checks rolled here since the last line - " + string.Join(", ", _clogSkillCounts.OrderBy(kv => kv.Key).Select(kv => kv.Key + " " + kv.Value).ToArray())
                    + " (sent: party members', outside conversations, not Perception)");
                _clogSkillCounts.Clear();
            }
        }

        /// <summary>The game messages of this part. True when the topic was one of them.</summary>
        bool OnClogMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "clog.batch") return false;
            if (Session.Mode != SessionMode.Client) return true;
            _clogBatches++;
            int skipped;
            List<ClogEntry> entries = Clog.Decode(Value(v, "e"), out skipped);
            _clogEntries += entries.Count + skipped;
            _clogLeftOut += skipped;
            int drops;
            if (int.TryParse(Value(v, "drops"), out drops) && drops > _clogHostDrops) _clogHostDrops = drops;
            if (!FeatureSwitches.On(FeatureSwitches.Clog) || !InGame) { _clogLeftOut += entries.Count; return true; }
            if (Value(v, "_area") != AreaId)
            {
                _clogGate.Forget();
                _clogLeftOut += entries.Count;
                ClogNote("clog-area", "Co-op: clog: the host's results are from another area; not written into the combat log here");
                return true;
            }
            _clogGate.Heard(Time.realtimeSinceStartup);
            try
            {
                foreach (ClogEntry e in entries)
                {
                    AttackrollHostLine(e);   // #369: the attack comparison
                    try { ClogFloatText(e); }
                    catch (Exception ex) { ClogNote("clog-float", "Co-op: clog: could not show the host's number over a unit: " + ex.Message); }
                    string line = Clog.Line(e, ClogName(e.From), ClogName(e.To));
                    if (line == null) { _clogLeftOut++; continue; }
                    if (!ClogWrite(line, e.Kind)) { _clogLeftOut++; ClogNote("clog-nolog", "Co-op: clog: the combat log is not there yet; the host's results were not written"); continue; }
                    if (_clogLines++ == 0) Log("Co-op: clog: the host's results are written into the combat log (first: " + line + ")");
                }
            }
            catch (Exception ex) { ClogNote("clog-write", "Co-op: clog: could not write the host's results into the combat log: " + ex.Message); }
            return true;
        }

        /// <summary>Bot: "clog-count" -> "ok: entries n lines n drops n ..." (a joined copy: what came from the host and was
        /// written, floating numbers shown, own texts held back or shown; the host: what it noted and sent).
        /// "clog-count lines" fails when no line was written, "clog-count texts" when no floating number was shown,
        /// "clog-count quiet" when a local attack line was shown with this copy's dice or none was held back (#41).</summary>
        string ClogBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "clog-count") return null;
            if (session == null || session.Mode == SessionMode.Offline) return "fail: no session";
            if (session.Mode == SessionMode.Host)
                return "ok: entries " + _clogQueue.Added + " batches " + _clogSent + " drops " + _clogQueue.Drops + " waiting " + _clogQueue.Waiting + (_clogSubscribed ? "" : " (not listening)");
            string said = "entries " + _clogEntries + " lines " + _clogLines + " drops " + _clogHostDrops + " batches " + _clogBatches + " left-out " + _clogLeftOut
                + " texts " + _clogTexts + " (no unit " + _clogTextsNoUnit + ", no holder " + _clogTextsNoManager + ", off screen " + _clogTextsOffScreen + ", option off " + _clogTextsOption + ")"
                + " local hidden " + _clogGate.Hidden + " (attack lines " + _clogGate.HiddenLogLines + ") local shown " + _clogGate.LetThrough + " (attack lines " + _clogGate.LetThroughLogLines + ")"
                + (_clogGate.HostSends(Time.realtimeSinceStartup) ? " host sending" : " host not heard lately");
            if (w.Length > 1 && w[1] == "lines" && _clogLines == 0) return "fail: no line written, " + said;
            if (w.Length > 1 && w[1] == "texts" && _clogTexts == 0) return "fail: no floating number shown, " + said;
            if (w.Length > 1 && w[1] == "quiet")
            {
                if (!ClogQuietOn) return "skip: switch clogquiet or clog is off here";
                if (_clogGate.LetThroughLogLines > 0) return "fail: " + _clogGate.LetThroughLogLines + " local attack line(s) shown with this copy's dice, " + said;
                if (_clogGate.HiddenLogLines == 0) return "fail: no local attack line held back (no attack here, or the prefix is not installed: " + (ClogLogAttackHooked ? "installed" : "not installed") + "), " + said;
            }
            return "ok: " + said;
        }
    }
}
