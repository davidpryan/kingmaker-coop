using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
#if !COOP_STUBS
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.UnitLogic.Class.LevelUp;
#endif
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;
using Kingmaker.View.MapObjects;
using KingmakerCoop.Net;
using UnityEngine;
using UnityModManagerNet;
#if !COOP_STUBS
using Kingmaker.AreaLogic.Cutscenes;
using Kingmaker.Controllers.Rest;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using CultureInfo = System.Globalization.CultureInfo;
using NumberStyles = System.Globalization.NumberStyles;
#endif


namespace KingmakerCoop
{
    // Part of GameBridge: the "abil" part (issue #219, switch "statdamage"). Ability score damage and drain (poison, a
    // shadow's touch, restoration) were rolled on every copy and never compared. Now they are the host's:
    // - Host: once a second, and on the next frame after RuleDealStatDamage / RuleHealStatDamage ran (postfix), the six
    //   abilities' Damage and Drain of every party member and every unit in combat are read; "stats.abil" carries
    //   the lines that changed since the last send (Abil.Line; party members again every Abil.ResendSeconds).
    //   The host sends whatever its own switch says (the switch is the joined player's); it costs a few bytes.
    // - Joined copy, switch on, once the host's first "stats.abil" came: the two rules' OnTrigger is skipped
    //   (AbilOutcomePrefix; the autonomy log is told through OutcomeLeftToHost, #33), and the host's lines are kept
    //   and put on the units once a second (ModifiableValueAttributeStat.Damage / .Drain, public setters, which
    //   update the modifier and the status buff themselves). Until the host has sent once, nothing is skipped: a
    //   copy never ends up with no ability damage at all.
    // - State check: party.<who>.abil (report-only while the switch is off, FeatureSwitches.KeyOff).
    // Not here: energy drain (RuleDrainEnergy, negative levels).
    public partial class GameBridge
    {
        /// <summary>Set by Main: AbilOutcomePrefix is on RuleDealStatDamage.OnTrigger / RuleHealStatDamage.OnTrigger.</summary>
        public static bool AbilDealHooked, AbilHealHooked;
        /// <summary>Hook, postfix on the two rules: look at the units on the next frame (host).</summary>
        public static bool AbilDirty;
        /// <summary>Joined copy: the host of this session has sent "stats.abil" (it decides ability damage).</summary>
        static bool _abilHostSends;
        public static int AbilSkipped;

        readonly AbilTable _abilSent = new AbilTable();
        readonly Dictionary<string, string> _abilWanted = new Dictionary<string, string>();
        /// <summary>#325: when each wanted line's unit was first missed here (Abil.GoneTooLong); kept in step with _abilWanted.</summary>
        readonly Dictionary<string, double> _abilMissingSince = new Dictionary<string, double>();
        float _abilAt = -100f;
        int _abilMessages, _abilSet;

        static bool AbilOn { get { return FeatureSwitches.On(FeatureSwitches.StatDamage); } }

#if !COOP_STUBS
        /// <summary>
        /// True when AbilOutcomePrefix skips this rule's OnTrigger here: a joined copy with the switch on whose host
        /// sends ability damage. The same test for the prefix and for the autonomy log (#33), no side effects.
        /// </summary>
        public static bool AbilLeftToHost(Kingmaker.RuleSystem.RulebookEvent rule)
        {
            if (rule == null || !_abilHostSends || !Main.HostDecidesOutcomes || !AbilOn) return false;
            if (rule is Kingmaker.RuleSystem.Rules.RuleDealStatDamage) return AbilDealHooked;
            if (rule is Kingmaker.RuleSystem.Rules.RuleHealStatDamage) return AbilHealHooked;
            return false;
        }

        /// <summary>This unit's line (Abil.Line): damage/drain of the six abilities, by StatType 1..6.</summary>
        static string AbilLine(UnitEntityData unit)
        {
            var damage = new int[Abil.Count]; var drain = new int[Abil.Count];
            if (unit == null || unit.Stats == null || unit.Stats.Attributes == null) return "";
            foreach (ModifiableValueAttributeStat stat in unit.Stats.Attributes)
            {
                int i = stat == null ? -1 : (int)stat.Type - 1;
                if (i < 0 || i >= Abil.Count) continue;
                damage[i] = stat.Damage; drain[i] = stat.Drain;
            }
            return Abil.Line(damage, drain);
        }

        /// <summary>State check: party.<who>.abil.</summary>
        static string AbilKey(UnitEntityData unit)
        {
            try { return Abil.KeyValue(AbilLine(unit)); } catch (Exception) { return "unreadable"; }
        }

        void AbilTick(Session session)
        {
            if (session == null) return;
            float now = Time.realtimeSinceStartup;
            if (session.Mode == SessionMode.Client)
            {
                if (!session.HostDecidesOutcomes) { _abilHostSends = false; _abilWanted.Clear(); _abilMissingSince.Clear(); return; }
                if (now - _abilAt < (float)Abil.TickSeconds || !InGame) return;
                _abilAt = now;
                if (AbilOn && _abilWanted.Count > 0) AbilApplyWanted();
                return;
            }
            _abilHostSends = false;
            if (session.Mode != SessionMode.Host) { if (_abilSent.Count > 0) _abilSent.Forget(); _abilWanted.Clear(); _abilMissingSince.Clear(); return; }
            if (!InGame || (!AbilDirty && now - _abilAt < (float)Abil.TickSeconds)) return;
            _abilAt = now; AbilDirty = false;
            var party = new HashSet<UnitEntityData>(Game.Instance.Player.ControllableCharacters);
            var here = new HashSet<string>();
            Dictionary<string, string> send = null;
            foreach (UnitEntityData unit in Game.Instance.State.Units)
            {
                if (unit == null || unit.Descriptor == null) continue;
                bool mine = party.Contains(unit);
                if (!mine && !unit.IsInCombat) continue;
                string id = unit.UniqueId, line = AbilLine(unit);
                here.Add(id);
                if (!_abilSent.Due(id, line, mine, now)) continue;
                if (send == null) send = new Dictionary<string, string>();
                send[id] = line;
            }
            _abilSent.Trim(here);
            if (send == null) return;
            Session.SendGame("stats.abil", send);
            if (_abilMessages++ == 0) Log("Co-op: ability damage and drain are sent to the other players (first: " + send.Count + " unit(s))");
        }

        bool AbilMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "stats.abil") return false;
            if (Session.Mode != SessionMode.Client || v == null) return true;
            if (!_abilHostSends) Log("Co-op: the host decides ability damage and drain" + (AbilOn ? "; this copy rolls none of its own from now on" : " (switched off here: this copy keeps rolling its own)"));
            _abilHostSends = true; _abilMessages++;
            foreach (var kv in v) _abilWanted[kv.Key] = kv.Value ?? "";
            _abilAt = -100f;   // put them on at the next tick
            return true;
        }

        /// <summary>Joined copy: set every unit the host named to the host's numbers; a line that is met and empty is dropped,
        /// and so is one whose unit has not been here for Abil.GoneSeconds (#325: it was looked up again every second).</summary>
        void AbilApplyWanted()
        {
            List<string> done = null;
            double now = Time.realtimeSinceStartup;
            var damage = new int[Abil.Count]; var drain = new int[Abil.Count];
            foreach (var kv in _abilWanted)
            {
                UnitEntityData unit = FindUnit(kv.Key);
                bool drop = unit == null && kv.Value == "";
                if (Abil.GoneTooLong(_abilMissingSince, kv.Key, unit != null, now)) drop = true;
                if (unit != null && unit.Stats != null && unit.Stats.Attributes != null)
                {
                    string before = AbilLine(unit);
                    if (before == kv.Value) drop = kv.Value == "";
                    else if (!Abil.Parse(kv.Value, damage, drain)) { drop = true; Once("abil-line", "Co-op: an ability damage line from the host could not be read and was left out ('" + kv.Value + "'; said once)"); }
                    else
                    {
                        ApplyingRemote = true;
                        try
                        {
                            foreach (ModifiableValueAttributeStat stat in unit.Stats.Attributes)
                            {
                                int i = stat == null ? -1 : (int)stat.Type - 1;
                                if (i < 0 || i >= Abil.Count || !stat.Enabled) continue;   // the setters refuse a disabled stat with an error line
                                if (stat.Damage != damage[i]) stat.Damage = damage[i];
                                if (stat.Drain != drain[i]) stat.Drain = drain[i];
                            }
                        }
                        finally { ApplyingRemote = false; }
                        _abilSet++;
                        FeedbackSay("abil-" + kv.Key, "Co-op: " + unit.CharacterName + "'s ability damage set to the host's (" + Abil.Words(kv.Value) + "; was " + Abil.Words(before) + ")");
                    }
                }
                if (drop) { if (done == null) done = new List<string>(); done.Add(kv.Key); }
            }
            if (done != null) foreach (string id in done) { _abilWanted.Remove(id); _abilMissingSince.Remove(id); }
        }

        /// <summary>
        /// Test bot: "abil <unit>" (the six abilities' damage/drain on this copy and the part's counters),
        /// "abil-damage <unit> <ability> <n> [drain]" (host: the game's own RuleDealStatDamage on the party member,
        /// a fixed amount, as ContextActionDealDamage's ability damage does).
        /// </summary>
        string AbilBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "abil" && w[0] != "abil-damage")) return null;
            if (w.Length < 2) return "fail: " + w[0] + " <unit> ...";
            if (!InGame) return "fail: not in a game";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            if (w[0] == "abil")
            {
                string line = AbilLine(unit);
                return "ok: " + unit.CharacterName + " ability damage/drain " + Abil.KeyValue(line) + " (" + Abil.Words(line) + "); messages " + _abilMessages + ", set here " + _abilSet
                    + ", own rolls skipped " + AbilSkipped + ", waiting " + _abilWanted.Count + (session != null && session.Mode == SessionMode.Client ? (_abilHostSends ? ", the host decides" : ", the host has not sent yet") : "");
            }
            if (session == null || session.Mode == SessionMode.Client) return "fail: abil-damage is for the host (a joined copy leaves ability damage to it)";
            int which = w.Length > 2 ? Abil.Index(w[2]) : -1, amount;
            if (which < 0 || w.Length < 4 || !int.TryParse(w[3], out amount) || amount < 1 || amount > 20) return "fail: abil-damage <unit> <Str|Dex|Con|Int|Wis|Cha> <1..20> [drain]";
            bool asDrain = w.Length > 4 && w[4] == "drain";
            ModifiableValueAttributeStat stat = unit.Stats.Attributes.FirstOrDefault(s => s != null && (int)s.Type == which + 1);
            if (stat == null) return "fail: " + unit.CharacterName + " has no " + Abil.Names[which];
            if (stat.ModifiedValueRaw - amount < 3) return "skip: " + unit.CharacterName + "'s " + Abil.Names[which] + " is " + stat.ModifiedValueRaw + "; " + amount + " more would bring it near 0 (which kills)";
            var rule = new Kingmaker.RuleSystem.Rules.RuleDealStatDamage(unit, unit, stat.Type, Kingmaker.RuleSystem.DiceFormula.Zero, amount) { IsDrain = asDrain };
            Kingmaker.RuleSystem.Rulebook.Trigger(rule);
            return (rule.Damage > 0 ? "ok: " : "skip: nothing dealt (immune?): ") + unit.CharacterName + " " + Abil.Names[which] + (asDrain ? " drained by " : " damaged by ") + rule.Damage + "; now " + Abil.KeyValue(AbilLine(unit));
        }
#else
        void AbilTick(Session session) { }
        bool AbilMessage(string topic, Dictionary<string, string> v, int fromPlayer) { return topic == "stats.abil"; }
        string AbilBotAction(string[] w, Session session) { return null; }
#endif
    }
}
