using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using KingmakerCoop.Net;
using UnityEngine;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Parts;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "neglsync" part (switch "neglsync", both copies; rule in src/Neglsync.cs). PC runs q944-2 and
    // q940x002/x003 (2026-12-10, energy-drain and reload-state): host negl 1, joined copy 0. The corrections copied the
    // NegativeLevelsBuff, but the levels live in UnitPartNegativeLevels and nothing carried them.
    //
    // Host: once a second, with two or more players, every unit in the game and every character (RealAll), its
    // UnitPartNegativeLevels entries split by EnergyDrainType (Permanent / the others) with the longest seconds left
    // (EndTime - GameTime) of the others; topic "neglsync" (unit id = "permanent,temporary[,seconds]", "" for none).
    // Joined copy: for each unit the host has a line for, the same split here; when it differs two looks running, takes
    // levels with RemoveTemporary(false) / RemovePermanent(false) and adds them with Add(type, n, null, duration, Fortitude)
    // (Temporary with the host's seconds left, so this copy rolls no SaveOrBecamePermanent save of its own; the host's
    // result arrives as a permanent level).
    //
    // Read in the IL of 2.1.7b (ikdasm, 2026-12-10; compiled against, not run):
    // - UnitPartNegativeLevels: private readonly List<Data> m_LevelsData; Data is a private nested class with public
    //   fields Type (EnergyDrainType: Temporary 0, SaveOrBecamePermanent 1, Permanent 2), Count (int), EndTime
    //   (TimeSpan?), RelatedBuff. public int Count { get; } sums the Counts. Add(EnergyDrainType, int count,
    //   MechanicsContext parentContext, TimeSpan? duration, SavingThrowType) -> UpdateBuff (UnitHelper.AddBuff of
    //   BlueprintRoot.SystemMechanics.NegativeLevelsBuff, then NegativeLevelComponent.Apply(count): the penalties) ->
    //   m_LevelsData.Add. RemoveTemporary(false) / RemovePermanent(false): one level, 0 or 1 returned; at a total of 0
    //   the part removes itself. A null parent context is fine; UpdateBuff throws NullReferenceException when the buff
    //   is refused (dead unit, buffs disabled, an immunity), and the level is then not added (NOTES.md 2026-12-08).
    // - NegativeLevelComponent.OnRemoved -> part.OnBuffExpired(buff), which finds the entry by RelatedBuff, returns for
    //   one already removed, and for a SaveOrBecamePermanent one rolls a saving throw (dice on each copy; this part puts
    //   the host's result right afterwards).
    // GUESSED (not run in the game): that a unit's UniqueId is the same on every copy for party members and area units
    // (the corrections already count on it; summons go through the pairing aliases via FindUnit).
    //
    // Bot action:
    //   neglsync [<member>]   this copy's split for the member (or the counters); on a joined copy also the host's line
    public partial class GameBridge
    {
        readonly Neglsync _neglsync = new Neglsync();
        float _neglsyncAt = -100f;
        int _neglsyncLogged;

        static bool NeglsyncOn { get { return FeatureSwitches.On(FeatureSwitches.NeglSync); } }

#if !COOP_STUBS
        static readonly FieldInfo NeglLevelsField = HookcheckTry(() => typeof(UnitPartNegativeLevels).GetField("m_LevelsData", BindingFlags.NonPublic | BindingFlags.Instance));   // null-safe (hookcheck)
        static FieldInfo _neglType, _neglCount, _neglEnd;

        /// <summary>MatchBuffs and the snapshot: the negative-levels buff belongs to the part while the switch is on (both copies).</summary>
        static bool NeglsyncSkipsBuff(BlueprintBuff b)
        {
            if (b == null || !NeglsyncOn || NeglLevelsField == null) return false;
            BlueprintRoot root = BlueprintRoot.Instance;
            return root != null && root.SystemMechanics != null && b == root.SystemMechanics.NegativeLevelsBuff;
        }

        /// <summary>The unit's levels, split; false when the game's list cannot be read in this build.</summary>
        static bool NeglsyncRead(UnitEntityData unit, out Neglsync.Levels levels)
        {
            levels = new Neglsync.Levels();
            if (NeglLevelsField == null) return false;
            UnitPartNegativeLevels part = unit.Get<UnitPartNegativeLevels>();
            if (part == null) return true;
            var list = NeglLevelsField.GetValue(part) as IEnumerable;
            if (list == null) return true;
            int permanent = 0, temporary = 0; double seconds = 0;
            TimeSpan now = Game.Instance.TimeController.GameTime;
            foreach (object data in list)
            {
                if (data == null) continue;
                if (_neglCount == null)
                {
                    Type t = data.GetType();
                    _neglType = t.GetField("Type"); _neglCount = t.GetField("Count"); _neglEnd = t.GetField("EndTime");
                    if (_neglType == null || _neglCount == null) { _neglCount = null; return false; }
                }
                int n = (int)_neglCount.GetValue(data);
                if (n <= 0) continue;
                if ((EnergyDrainType)_neglType.GetValue(data) == EnergyDrainType.Permanent) { permanent += n; continue; }
                temporary += n;
                object end = _neglEnd != null ? _neglEnd.GetValue(data) : null;   // TimeSpan? boxes as TimeSpan or null
                if (end is TimeSpan) seconds = Math.Max(seconds, ((TimeSpan)end - now).TotalSeconds);
            }
            levels = new Neglsync.Levels(permanent, temporary, (int)Math.Min(int.MaxValue, Math.Ceiling(seconds)));
            return true;
        }
#endif

        void NeglsyncTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline) { if (_neglsync.Sent > 0 || _neglsync.Received > 0) _neglsync.Reset(); return; }
            float now = Time.realtimeSinceStartup;
            if (now - _neglsyncAt < (float)Neglsync.TickSeconds) return;
            _neglsyncAt = now;
#if !COOP_STUBS
            if (!InGame || !NeglsyncOn) return;
            if (NeglLevelsField == null) { Once("neglsync-field", "Co-op: negative levels cannot be read in this game build (UnitPartNegativeLevels.m_LevelsData); they are not copied from the host"); return; }
            if (session.Mode == SessionMode.Host)
            {
                if (session.PlayerCount < 2) return;
                var units = new List<Neglsync.HostUnit>();
                var party = new HashSet<string>(StringComparer.Ordinal);
                foreach (UnitEntityData unit in RealAll(Game.Instance.Player))
                {
                    Neglsync.Levels l;
                    if (unit == null || !NeglsyncRead(unit, out l)) continue;
                    if (party.Add(unit.UniqueId)) units.Add(new Neglsync.HostUnit(unit.UniqueId, true, l));
                }
                foreach (UnitEntityData unit in Game.Instance.State.Units)
                {
                    Neglsync.Levels l;
                    if (unit == null || !unit.IsInGame || party.Contains(unit.UniqueId) || !NeglsyncRead(unit, out l)) continue;
                    units.Add(new Neglsync.HostUnit(unit.UniqueId, false, l));
                }
                Dictionary<string, string> msg = _neglsync.HostLook(now, session.ResendPoint, units);
                if (msg == null) return;
                session.SendGame("neglsync", msg);   // Neglsync.Topic (a literal for the wiring check)
                if (_neglsyncLogged++ == 0) Log("Co-op: negative levels are sent to the other players (first: " + msg.Count + " unit(s))");
                return;
            }
            if (session.Mode != SessionMode.Client || !session.Welcomed) return;
            foreach (string id in new List<string>(_neglsync.Units))
            {
                UnitEntityData unit = FindCharacter(id);
                if (unit == null || unit.Descriptor == null) { _neglsync.Missing(id); continue; }
                if (unit.Descriptor.State.IsDead) continue;   // the game refuses levels on the dead; the host's death comes with the snapshot
                Neglsync.Levels here;
                if (!NeglsyncRead(unit, out here)) return;
                Neglsync.Plan plan = _neglsync.ClientLook(id, here);
                if (plan == null || !plan.Any) continue;
                NeglsyncApply(unit, plan);
            }
#endif
        }

#if !COOP_STUBS
        void NeglsyncApply(UnitEntityData unit, Neglsync.Plan plan)
        {
            bool wasRemote = ApplyingRemote;
            ApplyingRemote = true;
            try
            {
                UnitPartNegativeLevels part = unit.Get<UnitPartNegativeLevels>();
                for (int i = 0; i < plan.RemoveTemporary && part != null; i++) { part.RemoveTemporary(false); part = unit.Get<UnitPartNegativeLevels>(); }
                for (int i = 0; i < plan.RemovePermanent && part != null; i++) { part.RemovePermanent(false); part = unit.Get<UnitPartNegativeLevels>(); }
                if (plan.AddPermanent > 0)
                    unit.Ensure<UnitPartNegativeLevels>().Add(EnergyDrainType.Permanent, plan.AddPermanent, null, null, SavingThrowType.Fortitude);
                if (plan.AddTemporary > 0)
                    unit.Ensure<UnitPartNegativeLevels>().Add(EnergyDrainType.Temporary, plan.AddTemporary, null, plan.Seconds > 0 ? (TimeSpan?)TimeSpan.FromSeconds(plan.Seconds) : null, SavingThrowType.Fortitude);
                Neglsync.Levels after;
                NeglsyncRead(unit, out after);
                Log("Co-op: negative levels of " + unit.CharacterName + " set to the host's: " + plan + " (here " + plan.Here + " -> " + after + ", host " + plan.Host + ")");
            }
            catch (Exception ex) { Once("neglsync-apply-" + unit.UniqueId, "Co-op: negative levels of " + unit.CharacterName + " could not be set to the host's (" + plan + "): " + ex.Message + " (said once per unit; tried " + Neglsync.MaxTries + " times per host line)"); }
            finally { ApplyingRemote = wasRemote; }
        }
#endif

        bool NeglsyncMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "neglsync") return false;   // Neglsync.Topic
            if (Session == null || Session.Mode != SessionMode.Client) return true;
            int read = _neglsync.OnMessage(v);
            if (v != null && read < v.Count) Once("neglsync-bad", "Co-op: some of the host's negative-level lines could not be read; those units are left alone");
            _neglsyncAt = -100f;   // look at the next tick
            return true;
        }

        string NeglsyncBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "neglsync") return null;
#if COOP_STUBS
            return "skip: no game";
#else
            if (!InGame) return "fail: not in the game";
            string counters = "sent " + _neglsync.Sent + ", received " + _neglsync.Received + ", set here " + _neglsync.Fixes + ", gave up " + _neglsync.GaveUp + ", unreadable " + _neglsync.Bad + "; switch " + (NeglsyncOn ? "on" : "off");
            if (w.Length < 2) return "ok: neglsync " + counters;
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            Neglsync.Levels here;
            if (!NeglsyncRead(unit, out here)) return "skip: negative levels cannot be read in this build";
            Neglsync.Levels host;
            string hostText = session != null && session.Mode == SessionMode.Client ? (_neglsync.HostHas(HostId(unit), out host) ? "; host " + host : "; no host line yet") : "";
            return "ok: neglsync " + unit.CharacterName + " " + here + hostText + "; " + counters;
#endif
        }
    }
}
