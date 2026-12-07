using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
#if !COOP_STUBS
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Mechanics;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "buffparams" part (issue #366, switch "buffparams", on by default, both copies).
    // Checked in the 2.1.7b IL:
    // - public Buff BuffCollection.AddBuff(BlueprintBuff blueprint, UnitEntityData caster, TimeSpan? duration,
    //   AbilityParams abilityParams = null) makes new MechanicsContext(caster, Owner, blueprint, null, null) and never
    //   reads abilityParams. MechanicsContext.get_Params returns m_Params, else ParentContext.Params, else
    //   AbilityParams.Empty (new AbilityParams(): SpellSource 2, CasterLevel 1, SpellLevel 1, DC 11, Metamagic 0).
    // - public Buff BuffCollection.AddBuff(BlueprintBuff blueprint, MechanicsContext parentContext, TimeSpan? duration)
    //   adds under parentContext.CloneFor(blueprint, Owner) = new MechanicsContext(parent.MaybeCaster, owner, blueprint,
    //   parent, null): its Params come from the parent (unless the buff's own ContextAbilityParamsCalculator sets them,
    //   as it does on the host), and the constructor copies the parent's SpellLevel.
    // - MechanicsContext: public ctor (UnitEntityData caster, UnitDescriptor owner, BlueprintScriptableObject blueprint,
    //   MechanicsContext parent, TargetWrapper mainTarget); private field m_Params (AbilityParams); property SpellLevel
    //   with a private setter. AbilityParams: public settable CasterLevel, SpellLevel, DC; public Clone().
    // Host: the snapshot notes each listed buff's Context.Params (CasterLevel, DC, SpellLevel) and sends "buff.params"
    // for those that are not the defaults, once per unit and buff and again when they change (Buffparams).
    // Joined copy: MatchBuffs adds a copied buff under a parent context carrying the host's numbers; on any problem it
    // falls back to the old AddBuff (defaults), logged once. The caster stays the target itself (#324 item 1).
    public partial class GameBridge
    {
        readonly BuffparamsHost _buffparamsHost = new BuffparamsHost();
        readonly BuffparamsTable _buffparamsTable = new BuffparamsTable();
        long _buffparamsPeers = -1;
        int _buffparamsApplied, _buffparamsFallbacks;

        static bool BuffparamsOn { get { return FeatureSwitches.On(FeatureSwitches.BuffParams); } }

#if !COOP_STUBS
        static System.Reflection.FieldInfo _buffparamsParamsField;
        static System.Reflection.PropertyInfo _buffparamsSpellLevel;
        static bool _buffparamsLooked;

        static bool BuffparamsLookup()
        {
            if (!_buffparamsLooked)
            {
                _buffparamsLooked = true;
                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
                _buffparamsParamsField = typeof(MechanicsContext).GetField("m_Params", flags);
                _buffparamsSpellLevel = typeof(MechanicsContext).GetProperty("SpellLevel", flags);
            }
            return _buffparamsParamsField != null && _buffparamsSpellLevel != null && _buffparamsSpellLevel.GetSetMethod(true) != null;
        }

        /// <summary>Host, from Snapshot(): notes a listed buff's numbers.</summary>
        void BuffparamsNote(string unitId, Buff buff)
        {
            if (!BuffparamsOn || buff == null) return;
            try
            {
                MechanicsContext context = buff.Context;
                AbilityParams p = context != null ? context.Params : null;
                if (p == null) return;
                _buffparamsHost.Note(unitId, buff.Blueprint.AssetGuid, p.CasterLevel, p.DC, p.SpellLevel);
            }
            catch (Exception ex) { Once("buffparams-note", "Co-op: buff numbers: a buff's caster level and DC could not be read: " + ex.Message); }
        }

        /// <summary>Host, at the end of Snapshot(): sends what was noted. A change in who is connected sends everything again.</summary>
        void BuffparamsFlush()
        {
            Session session = Session;
            if (session == null || session.Mode != SessionMode.Host || !BuffparamsOn) return;
            long peers = session.Players.Count;
            foreach (var p in session.Players) peers = peers * 131 + p.Id;   // who is connected, without making strings 4 times a second
            if (peers != _buffparamsPeers) { _buffparamsPeers = peers; _buffparamsHost.Clear(); return; }   // noted again next time
            if (_buffparamsHost.Pending == 0) return;
            int before = _buffparamsHost.Sent;
            foreach (Dictionary<string, string> v in _buffparamsHost.Take()) session.SendGame("buff.params", v);   // Buffparams.Topic
            if (before == 0) Log("Co-op: buff numbers: the host sends the caster level, DC and spell level of its buffs to the other players");
        }

        /// <summary>
        /// Joined copy, from MatchBuffs: adds the host's buff, with the host's caster level, DC and spell level when the
        /// host sent them. Throws what AddBuff throws (the caller logs it).
        /// </summary>
        void BuffparamsAdd(UnitEntityData unit, BlueprintBuff blueprint, TimeSpan? duration, string hostUnitId)
        {
            Buffparams.Entry e;
            if (BuffparamsOn && _buffparamsTable.TryGet(hostUnitId, blueprint.AssetGuid, out e))
            {
                MechanicsContext parent = null;
                try
                {
                    if (BuffparamsLookup())
                    {
                        parent = new MechanicsContext(unit, unit.Descriptor, blueprint, null, null);
                        var p = new AbilityParams { CasterLevel = e.CasterLevel, DC = e.DC, SpellLevel = e.SpellLevel };
                        _buffparamsParamsField.SetValue(parent, p);
                        _buffparamsSpellLevel.SetValue(parent, e.SpellLevel, null);
                    }
                }
                catch (Exception ex) { parent = null; Once("buffparams-ctx", "Co-op: buff numbers: the host's caster level and DC could not be set on a copied buff; it gets the defaults: " + ex.Message); }
                if (parent == null) Once("buffparams-lookup", "Co-op: buff numbers: this game build has no MechanicsContext.m_Params/SpellLevel; copied buffs get the defaults (caster level 1, DC 11)");
                if (parent != null)
                {
                    unit.Descriptor.Buffs.AddBuff(blueprint, parent, duration);
                    if (_buffparamsApplied++ == 0) Log("Co-op: buff numbers: copied buffs carry the host's caster level, DC and spell level (first: " + blueprint.name + " on " + unit.CharacterName + ", CL " + e.CasterLevel + ", DC " + e.DC + ", spell level " + e.SpellLevel + ")");
                    return;
                }
                _buffparamsFallbacks++;
            }
            unit.Descriptor.Buffs.AddBuff(blueprint, unit, duration);
        }

        bool BuffparamsMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "buff.params") return false;   // Buffparams.Topic
            if (Session == null || Session.Mode != SessionMode.Client) return true;
            int bad;
            List<Buffparams.Entry> entries = Buffparams.Decode(v, out bad);
            if (bad > 0) Once("buffparams-bad", "Co-op: buff numbers: " + bad + " entr" + (bad == 1 ? "y" : "ies") + " from the host could not be read; those buffs get the defaults");
            if (!BuffparamsOn) { Once("buffparams-off", "Co-op: buff numbers: the host sends them, but 'buffparams' is off on this copy; copied buffs get caster level 1, DC 11"); return true; }
            _buffparamsTable.Put(entries, bad);
            return true;
        }

        /// <summary>Test bot: "buff-params [unit id]" (the counters; with an id, that unit's buffs with their numbers here).</summary>
        string BuffparamsBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "buff-params") return null;
            if (!InGame) return "fail: not in a game";
            string counters = "switch " + (BuffparamsOn ? "on" : "off") + ", host noted " + _buffparamsHost.Noted + ", sent " + _buffparamsHost.Sent
                + ", received " + _buffparamsTable.Received + " (unreadable " + _buffparamsTable.Bad + "), kept " + _buffparamsTable.Count
                + ", applied " + _buffparamsApplied + ", fell back " + _buffparamsFallbacks;
            if (w.Length < 2) return "ok: " + counters;
            UnitEntityData unit = BotUnitOrSpawned(w[1]) ?? FindUnit(w[1]);   // run C: a party index or "spawned", as ability-buffs takes
            if (unit == null) return "fail: no unit " + w[1];
            var parts = new List<string>();
            foreach (Buff buff in unit.Descriptor.Buffs.Enumerable)
            {
                AbilityParams p = buff.Context != null ? buff.Context.Params : null;
                if (p == null) continue;
                parts.Add(buff.Blueprint.name + " CL " + p.CasterLevel + " DC " + p.DC + " SL " + p.SpellLevel);
            }
            return "ok: " + unit.CharacterName + ": " + (parts.Count == 0 ? "no buffs" : string.Join("; ", parts.ToArray())) + "; " + counters;
        }
#else
        void BuffparamsNote(string unitId, Buff buff) { }
        void BuffparamsFlush() { }
        void BuffparamsAdd(UnitEntityData unit, BlueprintBuff blueprint, TimeSpan? duration, string hostUnitId) { unit.Descriptor.Buffs.AddBuff(blueprint, unit, duration); }
        bool BuffparamsMessage(string topic, Dictionary<string, string> v, int fromPlayer) { return topic == "buff.params"; }
        string BuffparamsBotAction(string[] w, Session session) { return null; }
#endif
    }
}
