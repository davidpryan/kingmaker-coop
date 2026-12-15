using System;
using System.Collections.Generic;
using UnityEngine;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.Utility;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: scripted rolls inside an area effect's round (thread "scriptroll", switch "scriptrolls";
    // blueprint scan row 2). The rule and why: src/Arearound.cs. Hook (src/Main.cs, owner "scriptrolls"): a prefix and a
    // postfix on BlueprintAbilityAreaEffect.HandleRound(MechanicsContext context, AreaEffectEntityData areaEffect).
    //
    // Game members used (2.1.7b member lists and IL; nothing here has run in the game):
    // - AreaEffectEntityData's execution process (CreateExecutionProcess, d__43.MoveNext): m_TimeToNextRound -=
    //   TimeController.GameDeltaTime; when it is &lt;= 0, m_Blueprint.HandleRound(m_Context, this), then m_TimeToNextRound = 6.
    //   The constructor leaves m_TimeToNextRound at 0, so round 0 runs on the area's first tick. HandleRound calls each
    //   AbilityAreaEffectLogic component's HandleRound; AbilityAreaEffectRunAction.OnRound opens an AreaEffectContextData
    //   scope, and for each of UnitsInside opens context.GetDataScope(unit) (a MechanicsContext.Data whose CurrentTarget
    //   is the unit) and runs Round.Run(), synchronously.
    // - ElementsContext.GetData&lt;MechanicsContext.Data&gt;() (public static generic), MechanicsContext.Data.CurrentTarget
    //   (public field TargetWrapper), TargetWrapper.Unit (public field).
    // - AreaEffectEntityData: Blueprint (AssetGuid), Context.MaybeCaster, Position, UniqueId, View.OnUnit, IsEnded; the
    //   private m_Target (TargetWrapper; the unit of an area on a unit), read by reflection (owner "scriptrolls").
    // - For the bot's "area-spawn": new MechanicsContext(UnitEntityData caster, UnitDescriptor owner,
    //   BlueprintScriptableObject blueprint, MechanicsContext parent, TargetWrapper target) (public) and
    //   AreaEffectsController.SpawnAttachedToTarget(MechanicsContext, BlueprintAbilityAreaEffect, UnitEntityData,
    //   TimeSpan?) (public static; IL: Spawn(context, blueprint, unit, duration, true)).
    // GUESSED: that HandleRound is the only caller of the Round lists (the member list shows no other); that an area's
    // m_Target is never replaced after it is made.
    public partial class GameBridge
    {
        readonly RoundScopes _roundScopes = new RoundScopes();
        readonly RoundTags _roundTags = new RoundTags();
        readonly RoundPickLog _roundPicks = new RoundPickLog();
        readonly AreaRoundCounter _roundCounts = new AreaRoundCounter();
        float _roundPruneAt;
        int _roundFallbackSaid, _roundRunsKeyed, _roundRunsCounted;
        public const float RoundPruneEvery = 5f;

        /// <summary>
        /// No session: tags and the bot's pick list go (the counts belong to the session). Not from ScriptForget: that runs
        /// on every tick of a host (it clears what only a joined copy uses), and cleared the host's pick list and tags
        /// each frame (PC run 3, 2026-12-08: the host's "area-picks" listed nothing after sending 185 picks).
        /// </summary>
        void ArearoundForget() { _roundScopes.Clear(); _roundTags.Clear(); _roundPicks.Clear(); _roundCounts.Clear(); }

        /// <summary>This copy loaded a save: open rounds go; the round counts come with the host's table (DecisionStore.Loaded).</summary>
        void ArearoundRealign() { _roundScopes.Clear(); _roundCounts.Clear(); }   // the next round of each area is seeded from the loaded table

        /// <summary>For the bot's "area-picks": a keyed run's value and whether it was the host's.</summary>
        void ScriptNoteRoundPick(ScriptSite site, string value, bool fromHost)
        {
            if (site == null || !site.Keyed || value == null) return;
            _roundPicks.Note(site.Tag, site.At, site.Unit, value, fromHost);
        }

        /// <summary>From the bridge's tick: every few seconds, the subjects of areas that ended a while ago go from the table and the store.</summary>
        void ArearoundTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline) { if (_roundTags.Count > 0 || _roundPicks.Count > 0) ArearoundForget(); return; }
            float now = Time.realtimeSinceStartup;
            if (now - _roundPruneAt < RoundPruneEvery) return;
            _roundPruneAt = now;
            if (_roundTags.Count == 0 && _roundCounts.Count == 0) return;
#if !COOP_STUBS
            if (!InGame) return;
            var live = new HashSet<string>(StringComparer.Ordinal);
            var liveIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (AreaEffectEntityData area in Game.Instance.State.AreaEffects)
            {
                if (area == null || area.IsEnded) continue;
                if (area.UniqueId != null) liveIds.Add(area.UniqueId);
                string tag = ArearoundTag(area);
                if (tag != null) live.Add(tag);
            }
            _roundCounts.Retain(liveIds);
            List<string> stale = _roundTags.TakeStale(live, now);
            if (stale.Count == 0) return;
            var gone = new HashSet<string>(StringComparer.Ordinal);
            foreach (string t in stale) gone.Add(Arearound.Key(t));
            Func<string, bool> ofGone = subject => { string k = Arearound.KeyOf(subject); return k != null && gone.Contains(k); };
            if (session.Mode == SessionMode.Host) session.DecideHost.ForgetSubjects(Arearound.Domain, ofGone);
            else session.DecideStore.ForgetSubjects(Arearound.Domain, ofGone);
#endif
        }

#if !COOP_STUBS
        static System.Reflection.FieldInfo _arearoundTarget;
        static bool _arearoundLooked;

        /// <summary>The unit an area on a unit sits on (its private m_Target), or null.</summary>
        static UnitEntityData ArearoundTargetUnit(AreaEffectEntityData area)
        {
            if (!_arearoundLooked)
            {
                _arearoundLooked = true;
                _arearoundTarget = typeof(AreaEffectEntityData).GetField("m_Target", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            }
            if (_arearoundTarget == null) return null;
            var t = _arearoundTarget.GetValue(area) as TargetWrapper;
            return t != null ? t.Unit : null;
        }

        /// <summary>
        /// The area's tag (src/Arearound.cs). On a unit: the unit's host id (the caster's when the target cannot be read).
        /// On the ground: the point; a joined copy whose area "areafollow" paired with the host's takes the host's point.
        /// </summary>
        string ArearoundTag(AreaEffectEntityData area)
        {
            if (area == null || area.Blueprint == null) return null;
            UnitEntityData caster = area.Context != null ? area.Context.MaybeCaster : null;
            string casterId = caster != null ? HostId(caster) : "";
            bool onUnit = area.View != null && area.View.OnUnit;
            if (onUnit)
            {
                UnitEntityData on = ArearoundTargetUnit(area) ?? caster;
                return Arearound.Tag(area.Blueprint.AssetGuid, casterId, true, on != null ? HostId(on) : null, 0, 0);
            }
            Vector3 p = area.Position;
            double x = p.x, z = p.z;
            if (Session != null && Session.Mode == SessionMode.Client)
            {
                AreaInfo h = _areaFollow.PairedWith(area.UniqueId);
                if (h != null) { x = h.X; z = h.Z; }
            }
            return Arearound.Tag(area.Blueprint.AssetGuid, casterId, false, null, x, z);
        }

        /// <summary>
        /// Prefix on BlueprintAbilityAreaEffect.HandleRound (via Hooks): this area starts a round here. Its number is the
        /// count of its rounds so far, kept on the host decision channel (the host counts, a joined copy passes), so a
        /// copy that loads the host's save takes the host's count. Counted with the switch off too, so the counts stay in
        /// step when it is turned on.
        /// </summary>
        public void ArearoundRoundBegin(AreaEffectEntityData area)
        {
            int frame = Time.frameCount;
            string tag = null;
            long round = -1;
            try
            {
                string role = ScriptRole;
                tag = role != null ? ArearoundTag(area) : null;
                if (tag != null)
                {
                    string subject = Arearound.RoundSubject(tag);
                    if (role == "host") round = Session.DecideHost.Count(Arearound.Domain, subject);
                    else
                    {
                        // Review M6: counted per local area (its tag can change during its life here); the store's
                        // count for the tag only seeds it (after a load it is the host's) and is kept going for the table.
                        round = _roundCounts.Begin(area.UniqueId, tag, Session.DecideStore.Next(Arearound.Domain, subject));
                        Session.DecideStore.Pass(Arearound.Domain, subject);
                    }
                    _roundTags.Seen(tag, Time.realtimeSinceStartup);
                }
            }
            finally { _roundScopes.Push(round >= 0 ? tag : null, round, frame); }   // always one entry, for the postfix's pop
        }

        /// <summary>Postfix on BlueprintAbilityAreaEffect.HandleRound (via Hooks).</summary>
        public void ArearoundRoundEnd() { _roundScopes.Pop(); }

        /// <summary>
        /// Where a run of a scripted element is paired (see ScriptSite): inside an area's round, for the unit the round
        /// runs for, keyed by the area and its round number; anywhere else, counted by the element's name in this game area.
        /// </summary>
        ScriptSite ScriptSiteFor(string name, string kind)
        {
            var site = new ScriptSite { Domain = Decisions.Script, Subject = Scriptroll.KeyIn(name, kind, InGame ? AreaId : null), Name = name, Kind = kind };
            RoundScopes.Scope round = _roundScopes.Current(Time.frameCount);
            if (round == null || round.Tag == null || round.Round < 0) { SpawnpickSite(site); return site; }   // scene scan row 3: inside a spawner's actions, by the spawner
            var data = ElementsContext.GetData<MechanicsContext.Data>();
            UnitEntityData unit = data != null && data.CurrentTarget != null ? data.CurrentTarget.Unit : null;
            string unitId = unit != null ? HostId(unit) : null;
            string subject = Arearound.Subject(kind, name, round.Tag, unitId);
            if (subject == null)
            {
                _roundRunsCounted++;
                if (_roundFallbackSaid++ < 5) Log("Co-op: scripted rolls: " + kind + " " + name + " in an area round " + (unitId == null ? "has no unit (no target in its context)" : "makes too long a subject") + "; it is paired by its count of runs instead");
                return site;
            }
            _roundRunsKeyed++;
            site.Domain = Arearound.Domain; site.Subject = subject; site.At = round.Round; site.Tag = round.Tag; site.Unit = unitId;
            return site;
        }

        /// <summary>
        /// Test bot (scenario gaze-random-pick):
        ///   area-spawn &lt;area blueprint guid&gt; on &lt;spawned|spawned-prev|member&gt; [secs N]
        ///       makes an area of that blueprint on the unit, cast by it, on this copy only (run it on every copy; the
        ///       unit must be one both copies know, such as one the host's bot spawned); default 120 s.
        ///   area-immortal &lt;spawned|spawned-prev|member&gt; [damage] [off]
        ///       host: puts the game's invulnerability cheat buff (BlueprintRoot.Cheats.Iddqd, as "protect") on that unit
        ///       or takes it off, so a spawned gazer is not killed by the party before its gaze has run its rounds;
        ///       "damage": TestImmortalityBuff instead (no damage, but no spell immunity: src/Immortalpick.cs)
        ///   area-rounds        this copy's live areas with their tag's round count, the switch, and how many scripted
        ///       rolls ran inside area rounds here (keyed, or by the count because no unit or tag was found)
        ///   area-picks &lt;from&gt; &lt;to&gt; [only &lt;member&gt;] [expect-host]
        ///       the picks scripted rolls made in area rounds from..to (inclusive) on this copy, in a fixed order, last in
        ///       the answer after "picks", and how many were rolled here; "expect-same picks 1000" compares two copies.
        ///       "only": that party member's picks. "expect-host" (a joined copy): fails when there are none or any of
        ///       them was rolled here.
        /// </summary>
        string ArearoundBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "area-spawn" && w[0] != "area-rounds" && w[0] != "area-picks" && w[0] != "area-immortal")) return null;
            if (!InGame) return "fail: not in the game";
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (w[0] == "area-picks")
            {
                long from, to;
                if (w.Length < 3 || !long.TryParse(w[1], System.Globalization.NumberStyles.None, inv, out from) || !long.TryParse(w[2], System.Globalization.NumberStyles.None, inv, out to) || to < from)
                    return "fail: area-picks <from round> <to round> [only <member>] [expect-host]";
                string only = null; bool expectHost = false;
                for (int i = 3; i < w.Length; i++)
                {
                    if (w[i] == "expect-host") expectHost = true;
                    else if (w[i] == "only" && i + 1 < w.Length)
                    {
                        UnitEntityData m = BotUnit(w[++i]);
                        if (m == null) return "fail: no party member '" + w[i] + "'";
                        only = HostId(m);
                    }
                    else return "fail: area-picks does not know '" + w[i] + "'";
                }
                int own, count;
                string digest = _roundPicks.Digest(from, to, out own, out count, only);
                string text = count + " pick(s), " + own + " rolled here; picks " + digest;
                if (expectHost)
                {
                    if (session == null || session.Mode != SessionMode.Client) return "fail: expect-host is for a joined copy; " + text;
                    if (count == 0) return "fail: no picks in rounds " + from + ".." + to + " here";
                    if (own > 0) return "fail: " + text;
                }
                return "ok: " + text;
            }
            if (w[0] == "area-rounds")
            {
                var lines = new List<string>();
                foreach (AreaEffectEntityData area in Game.Instance.State.AreaEffects)
                {
                    if (area == null || area.IsEnded) continue;
                    string tag = ArearoundTag(area);
                    long rounds = tag == null || session == null ? -1 : session.Mode == SessionMode.Host
                        ? session.DecideHost.Occurrences(Arearound.Domain, Arearound.RoundSubject(tag))
                        : _roundCounts.Next(area.UniqueId) >= 0 ? _roundCounts.Next(area.UniqueId) : session.DecideStore.Next(Arearound.Domain, Arearound.RoundSubject(tag));
                    lines.Add((area.Blueprint != null ? area.Blueprint.name : "?") + " rounds " + rounds);
                }
                return "ok: switch " + (ScriptRollOn ? "on" : "off") + "; rolls in area rounds here: " + _roundRunsKeyed + " keyed, " + _roundRunsCounted + " counted; " + lines.Count + " area(s): " + (lines.Count == 0 ? "none" : string.Join(", ", lines.ToArray()))
                    + "; " + (session != null ? session.DecisionsReport(Arearound.Domain) : "no session");
            }
            if (w[0] == "area-immortal")
            {
                if (w.Length < 2) return "fail: area-immortal <spawned|spawned-prev|member> [damage] [off]";
                if (session != null && session.Mode == SessionMode.Client) return "fail: only the host (its buffs are copied to the others)";
                Immortalpick.Pick pick = Immortalpick.Read(w);
                if (pick.Error != null) return pick.Error;
                UnitEntityData who = BotUnitOrSpawned(w[1]);
                if (who == null)
                {
                    string rec = w[1] == "spawned" ? _botspawnLastId : w[1] == "spawned-prev" ? _botspawnPrevId : null;
                    return Immortalpick.Missing(pick, w[1], !string.IsNullOrEmpty(rec), ArearoundNoUnit(w[1]));
                }
                var root = Kingmaker.Blueprints.Root.BlueprintRoot.Instance;
                Kingmaker.UnitLogic.Buffs.Blueprints.BlueprintBuff cheat = root != null && root.Cheats != null ? root.Cheats.Iddqd : null;
                Kingmaker.UnitLogic.Buffs.Blueprints.BlueprintBuff damageOnly = ResourcesLibrary.TryGetBlueprint<Kingmaker.UnitLogic.Buffs.Blueprints.BlueprintBuff>(Immortalpick.DamageOnlyBuff);
                if (pick.Off)
                {
                    // either protection comes off
                    foreach (Kingmaker.UnitLogic.Buffs.Blueprints.BlueprintBuff b in new[] { cheat, damageOnly })
                    {
                        if (b == null) continue;
                        var had = who.Descriptor.Buffs.GetBuff(b);
                        if (had != null) had.Remove();
                    }
                    bool still = (cheat != null && who.Descriptor.Buffs.GetBuff(cheat) != null) || (damageOnly != null && who.Descriptor.Buffs.GetBuff(damageOnly) != null);
                    return (still ? "fail: " : "ok: ") + who.CharacterName + " (" + HostId(who) + ") " + (still ? "cannot be killed now" : "can be killed now") + (who.Descriptor.State.IsDead ? "; it is dead" : "");
                }
                Kingmaker.UnitLogic.Buffs.Blueprints.BlueprintBuff buff = pick.Kind == Immortalpick.Kind.DamageOnly ? damageOnly : cheat;
                if (buff == null) return "skip: the game's data has no " + (pick.Kind == Immortalpick.Kind.DamageOnly ? "TestImmortalityBuff (" + Immortalpick.DamageOnlyBuff + ")" : "invulnerability cheat buff");
                if (who.Descriptor.Buffs.GetBuff(buff) == null) who.Descriptor.Buffs.AddBuff(buff, who, (TimeSpan?)null);
                bool now = who.Descriptor.Buffs.GetBuff(buff) != null;
                return (now ? "ok: " : "fail: ") + who.CharacterName + " (" + HostId(who) + ") " + (now ? "cannot be killed now: " + Immortalpick.Describe(pick.Kind) : "can be killed now") + (who.Descriptor.State.IsDead ? "; it is dead" : "");
            }
            if (w.Length < 4 || w[2] != "on") return "fail: area-spawn <area blueprint guid> on <spawned|spawned-prev|member> [secs N]";
            var bp = ResourcesLibrary.TryGetBlueprint<BlueprintAbilityAreaEffect>(w[1]);
            if (bp == null) return "fail: no area effect blueprint " + w[1];
            UnitEntityData unit = BotUnitOrSpawned(w[3]);
            if (unit == null || !unit.IsInGame) return "fail: " + ArearoundNoUnit(w[3]);
            double secs = 120;
            if (w.Length > 5 && w[4] == "secs" && (!double.TryParse(w[5], System.Globalization.NumberStyles.Float, inv, out secs) || secs < 1 || secs > 3600)) return "fail: secs must be 1 to 3600";
            var context = new MechanicsContext(unit, unit.Descriptor, bp, null, new TargetWrapper(unit));
            AreaEffectEntityData made = Kingmaker.Controllers.AreaEffectsController.SpawnAttachedToTarget(context, bp, unit, TimeSpan.FromSeconds(secs));
            if (made == null) return "fail: the game made no area";
            return "ok: made " + bp.name + " on " + unit.CharacterName + " (" + HostId(unit) + ") for " + secs.ToString("0", inv) + " s here; tag " + ArearoundTag(made);
        }
        /// <summary>Why a bot unit word found nobody: the id it stands for, and whether that unit exists here, dead or alive.</summary>
        string ArearoundNoUnit(string which)
        {
            string id = which == "spawned" ? _botspawnLastId : which == "spawned-prev" ? _botspawnPrevId : null;
            if (id == null) return "no party member '" + which + "' here";
            if (id == "") return "no unit '" + which + "' (this copy has no such spawn on record)";
            UnitEntityData u = null;
            foreach (UnitEntityData x in Game.Instance.State.Units) if (x.UniqueId == id) { u = x; break; }
            return "no unit '" + which + "' here (id " + id + (u == null ? ": not in this area's units, destroyed or never made" : ": in game " + u.IsInGame + ", dead " + u.Descriptor.State.IsDead) + ")";
        }
#else
        string ArearoundBotAction(string[] w, Session session) { return null; }
#endif
    }
}
