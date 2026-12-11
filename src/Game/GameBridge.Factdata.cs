using System;
using System.Collections.Generic;
using System.Reflection;
using KingmakerCoop.Net;
using UnityEngine;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.UnitLogic.Class.Kineticist;
using Kingmaker.UnitLogic.FactLogic;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "factdata" part (switch "factdata", both copies; rule in src/Factdata.cs). Never-synced audit
    // of 2026-12-11 (docs/research/never-synced.md): numbers a buff or a character keeps beside the buff itself, which the
    // corrections never carried and a joined copy's own game never changes because it skips RuleDealDamage.OnTrigger.
    //
    // Host: once a second, with two or more players, the party (RealAll) and every unit in combat: for each buff
    // (SkipBuff ones left out) the n-th component with a private `m_Modifier` (ModifiableValue.Modifier: the
    // TemporaryHitPoints* components) gives "<guid>.t<n>" = its ModValue (0 when spent); the n-th AddDamageResistanceBase
    // with UsePool gives "<guid>.p<n>" = m_RemainPool; a unit with UnitPartKineticist gives "burn" = AcceptedBurn.
    // Joined copy: sets the same members to the host's values: ModValue then AppliedTo.UpdateValue() (0: Modifier.Remove(),
    // as HandleDamage does), m_RemainPool, the private AcceptedBurn setter. A modifier already removed here cannot be
    // raised again: that key is refused and counts as a try.
    //
    // Read in the IL of 2.1.7b (ikdasm, 2026-12-11; compiled against, not run):
    // - ModifiableValueTemporaryHitPoints.HandleDamage(int) takes damage from each modifier's ModValue and removes those
    //   below 1; its only caller is RuleDealDamage.OnTrigger (acs.il line ~1194751), which a joined copy skips
    //   (OutcomePrefix). TemporaryHitPointsFromAbilityValue keeps the modifier in `m_Modifier` ([JsonProperty]) and with
    //   RemoveWhenHitPointsEnd removes its buff after the damage (that removal reaches joined copies through MatchBuffs).
    // - AddDamageResistanceBase: public UsePool, private int m_RemainPool ([JsonProperty]), set in OnFactActivate from
    //   Pool, spent by OnSpendPool(damage) during the damage rule; ShouldBeRemoved when the pool is below 1.
    // - UnitPartKineticist.AcceptedBurn {get; private set;}: AcceptBurn from AbilityKineticist / AbilityAcceptBurnOnCast /
    //   ContextActionAcceptBurn on each copy's own run of the cast, HealBurn, ClearAcceptedBurn on a rest
    //   (KineticistController.HandleUnitRest; RestController.ApplyRest raises it, so the copied rest clears it too).
    // - Fact.Components (public List<GameLogicComponent>) holds the fact's own component instances.
    // - Second audit (2026-12-11): UnitPartGrappleTarget.Init adds UnitCondition.CantMove (19) with no buff;
    //   UnitPartGrappleInitiator.Init CantAct (28) and CantMove; UnitPartSwallowed.Init State.IsUntargetable.Retain(),
    //   CantMove and CantAct. A joined copy gets the parts' buffs through MatchBuffs but not the parts, so it holds the same
    //   conditions itself ("hold.*" keys): UnitState.AddCondition(cond, null) / RemoveCondition(cond) (public; one count off, the private (cond, all) with all = false),
    //   CountableFlag Retain / Release, each remembered in _factdataHeld and let go when the host's ends, when the switch
    //   goes off or the session ends. GUESSED: that one AddCondition with a null source is taken off by one RemoveCondition(cond)
    //   (m_Conditions is a count per condition).
    // GUESSED (not run in the game): that a component's place in that list is the same on every copy (both build it from
    // the same blueprint), and that setting ModValue then UpdateValue() is all the UI needs to show the new number.
    //
    // Bot action:
    //   factdata [<member>]        this copy's line for the member (or the counters); on a joined copy also the host's line
    //                              ("ok: factdata [<line>] <name> ...": `expect-same factdata 1` compares the lines)
    //   factdata-hit <member> <n>  host: the game's own RuleDealDamage, n points of direct damage (temporary hit points
    //                              take it first), as Botmid's mid-hp
    public partial class GameBridge
    {
        readonly Factdata _factdata = new Factdata();
        /// <summary>Joined copy: "unit id|hold key" of the grapple/swallow conditions this copy holds for the host.</summary>
        readonly HashSet<string> _factdataHeld = new HashSet<string>(StringComparer.Ordinal);
        float _factdataAt = -100f;
        int _factdataLogged;

        static bool FactdataOn { get { return FeatureSwitches.On(FeatureSwitches.FactData); } }

#if !COOP_STUBS
        static readonly FieldInfo FactdataPoolField = HookcheckTry(() => typeof(AddDamageResistanceBase).GetField("m_RemainPool", BindingFlags.NonPublic | BindingFlags.Instance));   // null-safe (hookcheck)
        static readonly MethodInfo FactdataBurnSetter = HookcheckSetter(() => typeof(UnitPartKineticist).GetProperty("AcceptedBurn"));   // null-safe (hookcheck)
        static readonly Dictionary<Type, FieldInfo> _factdataModField = new Dictionary<Type, FieldInfo>();

        /// <summary>The private `m_Modifier` of a temporary-hit-points component, or null for any other component.</summary>
        static FieldInfo FactdataModField(Type t)
        {
            FieldInfo f;
            if (_factdataModField.TryGetValue(t, out f)) return f;
            f = null;
            if (t.Name.StartsWith("TemporaryHitPoints", StringComparison.Ordinal))
                for (Type c = t; c != null && f == null; c = c.BaseType)
                {
                    FieldInfo x = c.GetField("m_Modifier", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                    if (x != null && x.FieldType == typeof(ModifiableValue.Modifier)) f = x;
                }
            _factdataModField[t] = f;
            return f;
        }

        /// <summary>One thing this copy can read and set, found by its key.</summary>
        sealed class FactdataSlot { public string Kind; public object Component; public FieldInfo Field; public object Burn; }   // Burn: the UnitPartKineticist, as object (coretypes)

        /// <summary>Every key of the unit with where it lives here.</summary>
        static Dictionary<string, FactdataSlot> FactdataSlots(UnitEntityData unit)
        {
            var slots = new Dictionary<string, FactdataSlot>(StringComparer.Ordinal);
            if (unit == null || unit.Descriptor == null) return slots;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (Buff buff in unit.Descriptor.Buffs.Enumerable)
            {
                if (buff == null || buff.Blueprint == null || SkipBuff(buff.Blueprint)) continue;
                string guid = buff.Blueprint.AssetGuid;
                if (!seen.Add(guid)) continue;   // a stacking buff: its first instance only (the same on every copy)
                List<GameLogicComponent> comps = buff.Components;
                if (comps == null) continue;
                int t = 0, p = 0;
                foreach (GameLogicComponent c in comps)
                {
                    if (c == null) continue;
                    FieldInfo mf = FactdataModField(c.GetType());
                    if (mf != null) { slots[Factdata.TempKey(guid, t++)] = new FactdataSlot { Kind = "temp", Component = c, Field = mf }; continue; }
                    var dr = c as AddDamageResistanceBase;
                    if (dr != null && dr.UsePool && FactdataPoolField != null) slots[Factdata.PoolKey(guid, p++)] = new FactdataSlot { Kind = "pool", Component = c, Field = FactdataPoolField };
                }
            }
            UnitPartKineticist k = unit.Get<UnitPartKineticist>();
            if (k != null) slots[Factdata.BurnKey] = new FactdataSlot { Kind = "burn", Burn = k };
            return slots;
        }

        /// <summary>The grapple/swallow conditions this unit's own parts hold (UnitPartGrappleTarget/Initiator.Init,
        /// UnitPartSwallowed.Init), as hold keys = 1.</summary>
        static void FactdataPartHolds(UnitEntityData unit, Dictionary<string, int> into)
        {
            bool target = unit.Get<UnitPartGrappleTarget>() != null, initiator = unit.Get<UnitPartGrappleInitiator>() != null, swallowed = unit.Get<UnitPartSwallowed>() != null;
            if (target || initiator || swallowed) into[Factdata.HoldCantMove] = 1;
            if (initiator || swallowed) into[Factdata.HoldCantAct] = 1;
            if (swallowed) into[Factdata.HoldUntargetable] = 1;
        }

        /// <summary>This copy's whole line for a unit: the slots, the parts' holds, and on a joined copy the holds it keeps for the host.</summary>
        Dictionary<string, int> FactdataLine(UnitEntityData unit, Dictionary<string, FactdataSlot> slots)
        {
            Dictionary<string, int> d = FactdataRead(slots);
            FactdataPartHolds(unit, d);
            foreach (string k in new[] { Factdata.HoldCantMove, Factdata.HoldCantAct, Factdata.HoldUntargetable })
                if (_factdataHeld.Contains(unit.UniqueId + "|" + k)) d[k] = 1;
            return d;
        }

        /// <summary>Joined copy: hold or let go of one grapple/swallow condition for the host. False when this copy's own part holds it.</summary>
        bool FactdataHold(UnitEntityData unit, string key, bool on)
        {
            string mark = unit.UniqueId + "|" + key;
            UnitState st = unit.Descriptor.State;
            if (on)
            {
                if (_factdataHeld.Contains(mark)) return true;
                if (key == Factdata.HoldUntargetable) st.IsUntargetable.Retain();
                else st.AddCondition(key == Factdata.HoldCantAct ? UnitCondition.CantAct : UnitCondition.CantMove, null);
                _factdataHeld.Add(mark);
                return true;
            }
            if (!_factdataHeld.Remove(mark)) return false;   // held by this copy's own part: the game lets go with it
            FactdataRelease(st, key);
            return true;
        }

        static void FactdataRelease(UnitState st, string key)
        {
            if (key == Factdata.HoldUntargetable) st.IsUntargetable.Release();
            else st.RemoveCondition(key == Factdata.HoldCantAct ? UnitCondition.CantAct : UnitCondition.CantMove);
        }

        /// <summary>Lets go of every condition held for the host (a session ends, the switch goes off).</summary>
        void FactdataReleaseAll()
        {
            if (_factdataHeld.Count == 0) return;
            try
            {
                foreach (string mark in _factdataHeld)
                {
                    int bar = mark.LastIndexOf('|');
                    UnitEntityData unit = FindCharacter(mark.Substring(0, bar));
                    if (unit != null && unit.Descriptor != null) FactdataRelease(unit.Descriptor.State, mark.Substring(bar + 1));
                }
            }
            catch (Exception ex) { Once("factdata-release", "Co-op: grapple/swallow conditions held for the host could not all be let go: " + ex.Message); }
            _factdataHeld.Clear();
        }

        static int FactdataValue(FactdataSlot s)
        {
            if (s.Kind == "burn") return Math.Max(0, ((UnitPartKineticist)s.Burn).AcceptedBurn);
            object v = s.Field.GetValue(s.Component);
            if (s.Kind == "pool") return Math.Max(0, (int)v);
            var mod = v as ModifiableValue.Modifier;
            return mod == null ? 0 : Math.Max(0, mod.ModValue);
        }

        static Dictionary<string, int> FactdataRead(Dictionary<string, FactdataSlot> slots)
        {
            var d = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var kv in slots) d[kv.Key] = Math.Min(Factdata.MaxValue, FactdataValue(kv.Value));
            return d;
        }

        /// <summary>Sets one value to the host's; false when this copy cannot (a modifier already removed here).</summary>
        static bool FactdataSet(FactdataSlot s, int value)
        {
            if (s.Kind == "burn") { if (FactdataBurnSetter == null) return false; FactdataBurnSetter.Invoke(s.Burn, new object[] { value }); return true; }
            if (s.Kind == "pool") { s.Field.SetValue(s.Component, value); return true; }
            var mod = s.Field.GetValue(s.Component) as ModifiableValue.Modifier;
            if (mod == null || mod.AppliedTo == null || mod.ModValue < 1) return value == 0;
            if (value < 1) { mod.ModValue = 0; mod.Remove(); return true; }
            mod.ModValue = value;
            mod.AppliedTo.UpdateValue();
            return true;
        }
#endif

        void FactdataTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline) {
#if !COOP_STUBS
                if (InGame) FactdataReleaseAll(); else _factdataHeld.Clear();
#endif
                if (_factdata.Sent > 0 || _factdata.Received > 0) _factdata.Reset(); return; }
            float now = Time.realtimeSinceStartup;
            if (now - _factdataAt < (float)Factdata.TickSeconds) return;
            _factdataAt = now;
#if !COOP_STUBS
            if (!InGame) return;
            if (!FactdataOn) { FactdataReleaseAll(); return; }
            if (session.Mode == SessionMode.Host)
            {
                if (session.PlayerCount < 2) return;
                var units = new List<Factdata.HostUnit>();
                var party = new HashSet<string>(StringComparer.Ordinal);
                foreach (UnitEntityData unit in RealAll(Game.Instance.Player))
                    if (unit != null && party.Add(unit.UniqueId)) units.Add(new Factdata.HostUnit(unit.UniqueId, true, FactdataLine(unit, FactdataSlots(unit))));
                foreach (UnitEntityData unit in Game.Instance.State.Units)
                {
                    if (unit == null || !unit.IsInGame || !unit.IsInCombat || party.Contains(unit.UniqueId)) continue;
                    units.Add(new Factdata.HostUnit(unit.UniqueId, false, FactdataLine(unit, FactdataSlots(unit))));
                }
                Dictionary<string, string> msg = _factdata.HostLook(now, session.ResendPoint, units);
                if (msg == null) return;
                session.SendGame("factdata", msg);   // Factdata.Topic (a literal for the wiring check)
                if (_factdataLogged++ == 0) Log("Co-op: temporary hit points, resistance pools and burn are sent to the other players (first: " + msg.Count + " unit(s))");
                return;
            }
            if (session.Mode != SessionMode.Client || !session.Welcomed) return;
            foreach (string id in new List<string>(_factdata.Units))
            {
                UnitEntityData unit = FindCharacter(id);
                if (unit == null || unit.Descriptor == null) { _factdata.Missing(id); continue; }
                if (unit.Descriptor.State.IsDead) continue;
                Dictionary<string, FactdataSlot> slots = FactdataSlots(unit);
                Dictionary<string, int> set = _factdata.ClientLook(id, FactdataLine(unit, slots));
                if (set == null || set.Count == 0) continue;
                FactdataApply(unit, slots, set);
            }
#endif
        }

#if !COOP_STUBS
        void FactdataApply(UnitEntityData unit, Dictionary<string, FactdataSlot> slots, Dictionary<string, int> set)
        {
            bool wasRemote = ApplyingRemote;
            ApplyingRemote = true;
            var done = new List<string>();
            try
            {
                foreach (var kv in set)
                {
                    if (Factdata.IsHoldKey(kv.Key)) { if (FactdataHold(unit, kv.Key, kv.Value > 0)) done.Add(kv.Key + " " + (kv.Value > 0 ? "held" : "let go")); continue; }
                    FactdataSlot s;
                    if (!slots.TryGetValue(kv.Key, out s)) continue;
                    int was = FactdataValue(s);
                    if (FactdataSet(s, kv.Value)) done.Add(kv.Key + " " + was + "->" + kv.Value);
                }
                if (done.Count > 0) Log("Co-op: " + unit.CharacterName + " set to the host's " + string.Join(", ", done.ToArray()));
            }
            catch (Exception ex) { Once("factdata-apply-" + unit.UniqueId, "Co-op: temporary hit points, pools or burn of " + unit.CharacterName + " could not be set to the host's: " + ex.Message + " (said once per unit; tried " + Factdata.MaxTries + " times per host line)"); }
            finally { ApplyingRemote = wasRemote; }
        }
#endif

        bool FactdataMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "factdata") return false;   // Factdata.Topic
            if (Session == null || Session.Mode != SessionMode.Client) return true;
            int read = _factdata.OnMessage(v);
            if (v != null && read < v.Count) Once("factdata-bad", "Co-op: some of the host's temporary-hit-point, pool or burn lines could not be read; those units are left alone");
            _factdataAt = -100f;
            return true;
        }

        string FactdataBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "factdata" && w[0] != "factdata-hit") return null;
#if COOP_STUBS
            return "skip: no game";
#else
            if (!InGame) return "fail: not in the game";
            string counters = "sent " + _factdata.Sent + ", received " + _factdata.Received + ", set here " + _factdata.Fixes + ", gave up " + _factdata.GaveUp + ", unreadable " + _factdata.Bad + "; switch " + (FactdataOn ? "on" : "off");
            if (w[0] == "factdata-hit")
            {
                if (session == null || session.Mode == SessionMode.Client) return "fail: factdata-hit is for the host (a joined copy deals no damage of its own)";
                int amount;
                if (w.Length < 3 || !int.TryParse(w[2], out amount) || amount < 1 || amount > 1000) return "fail: factdata-hit <member> <n>";
                UnitEntityData target = BotUnit(w[1]);
                if (target == null) return "fail: no party member '" + w[1] + "'";
                string before = Factdata.Line(FactdataRead(FactdataSlots(target)));
                var description = new Kingmaker.RuleSystem.Rules.Damage.DamageDescription { TypeDescription = new Kingmaker.RuleSystem.Rules.Damage.DamageTypeDescription { Type = Kingmaker.RuleSystem.Rules.Damage.DamageType.Direct }, Dice = new Kingmaker.RuleSystem.DiceFormula(0, Kingmaker.RuleSystem.DiceType.Zero), Bonus = amount };
                Kingmaker.RuleSystem.Rulebook.Trigger(new Kingmaker.RuleSystem.Rules.Damage.RuleDealDamage(target, target, new Kingmaker.RuleSystem.Rules.Damage.DamageBundle(description.CreateDamage())));
                return "ok: " + amount + " damage to " + target.CharacterName + "; [" + before + "] -> [" + Factdata.Line(FactdataRead(FactdataSlots(target))) + "], hit points left " + target.HPLeft;
            }
            if (w.Length < 2) return "ok: factdata " + counters;
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            string here = Factdata.Line(FactdataLine(unit, FactdataSlots(unit)));
            Dictionary<string, int> host;
            string hostText = session != null && session.Mode == SessionMode.Client ? (_factdata.HostHas(HostId(unit), out host) ? "; host [" + Factdata.Line(host) + "]" : "; no host line yet") : "";
            return "ok: factdata [" + here + "] " + unit.CharacterName + hostText + "; " + counters;
#endif
        }
    }
}
