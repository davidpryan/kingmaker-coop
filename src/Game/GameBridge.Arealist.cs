using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop.Net;
using UnityEngine;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.Utility;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "areafollow" part (issue #368, the rest of step 2; switch "areafollow", opt-in, both copies).
    // The rule and why: src/Arealist.cs. Hook (src/Main.cs, owner "areafollow"): a postfix on the private
    // AreaEffectEntityData.ShouldUnitBeInside(UnitEntityData unit).
    //
    // Host: every live area in Game.State.AreaEffects (blueprint guid, caster's host id, position, View.OnUnit, the
    // host ids of UnitsInside) as topic "area.list" (AreaSender: on a change at most every 0.25 s, every 1 s anyway).
    // Joined copy (host decides outcomes): AreaFollow pairs its areas with the host's four times a second; the postfix
    // makes ShouldUnitBeInside the host's answer for a paired area (no one inside an unpaired one); a stray is ended with
    // ForceEnd(); a host area missing here is logged and its Fx shown on the point (not for one on a unit).
    //
    // Game members used (2.1.7b member lists and IL; nothing here has run in the game): AreaEffectEntityData
    // ShouldUnitBeInside(UnitEntityData unit) (private, bool; called only from UpdateSingleUnit, which adds the unit
    // to m_UnitsInside and runs HandleUnitEnter when it turns true, and removes it with HandleUnitExit when it turns
    // false; AbilityAreaEffectRunAction.OnRound runs the round actions for UnitsInside), public ForceEnd() (sets
    // m_ForceEnded; the next Tick runs the exit for every unit inside and destroys the area), IsEnded, Blueprint
    // (AssetGuid, AffectDead, IgnoreSleepingUnits, Fx), Context.MaybeCaster, Position, UniqueId, UnitsInside, View.OnUnit
    // (public getter). UnitEntityData.IsInGame, IsSleeping, Descriptor.State.IsDead. FxHelper.SpawnFxOnPoint / Destroy
    // and PrefabLink.Load as GameBridge.Traps.cs uses them. AreaEffectsController.Spawn(MechanicsContext, blueprint,
    // TargetWrapper, TimeSpan?) for the bot's "area-stray" only (it clones the given context for the blueprint).
    // IL (2.1.7b, read 2026-12-08 for #745): UpdateUnits asks every unit in Game.State.Units (State.AwakeUnits when the
    // blueprint has IgnoreSleepingUnits), not only those in the shape's bounds (the bounds query is for map objects);
    // it runs on every Tick, and AreaEffectsController ticks only in the Default, Dialog and Rest modes, never in Pause.
    // So while the game is paused nobody enters or leaves an area here: a new area held empty while still unpaired
    // stays empty until the pause ends (the soak's "in6" on the host, "in0" here, after the host's auto-pause).
    // GUESSED: that forcing ShouldUnitBeInside true for a unit outside the shape does nothing worse than running the
    // area's enter actions for it (what the host did).
    public partial class GameBridge
    {
        readonly AreaSender _areaSender = new AreaSender();
        readonly AreaFollow _areaFollow = new AreaFollow();
        readonly AreaInsideWatch _areaWatch = new AreaInsideWatch();
        readonly Dictionary<string, object> _areaMissingFx = new Dictionary<string, object>(StringComparer.Ordinal);   // GameObject (null: nothing to show); object for the stub build
        float _areaFollowAt = -100f;

        static bool AreaFollowOn { get { return FeatureSwitches.On(FeatureSwitches.AreaFollow); } }

        void ArealistTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline || !AreaFollowOn)
            {
                if (_areaFollow.Known || _areaSender.Sent > 0) { _areaFollow.Reset(); _areaSender.Reset(); _areaWatch.Reset(); }
                AreaMissingFxClear();
                return;
            }
            float now = Time.realtimeSinceStartup;
            if (now - _areaFollowAt < 0.25f) return;
            _areaFollowAt = now;
#if !COOP_STUBS
            if (!InGame) { AreaMissingFxClear(); return; }
            if (session.Mode == SessionMode.Host)
            {
                Dictionary<string, string> msg = _areaSender.HostTick(now, AreaInfosHere(), AreaId, session.PlayerCount, session.Arrivals);
                if (msg != null) session.SendGame("area.list", msg);
                return;
            }
            if (session.Mode != SessionMode.Client || !session.HostDecidesOutcomes) { AreaMissingFxClear(); return; }
            var byId = new Dictionary<string, AreaEffectEntityData>(StringComparer.Ordinal);
            List<AreaInfo> here = AreaInfosHere(byId);
            AreaPlan plan = _areaFollow.Plan(here, now, AreaId);
            foreach (string id in plan.End)
            {
                AreaEffectEntityData area;
                if (!byId.TryGetValue(id, out area) || area.IsEnded) continue;
                area.ForceEnd();
                Log("Co-op: area effect " + AreaName(area) + " exists only on this copy (the host has no such area); ended here");
            }
            foreach (AreaMove mv in plan.Move)
            {
                AreaEffectEntityData area;
                if (!byId.TryGetValue(mv.Id, out area) || area.IsEnded) continue;
                if (AreaMoveTo(area, mv) && mv.From > 1.0)
                    Once("arealist-moved", "Co-op: area effect " + AreaName(area) + " stood " + mv.From.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                        + " m from the host's; moved onto the host's point (first time this session; counted in area-notes)");
            }
            ArealistWatch(plan, byId, here, now);
            foreach (AreaInfo h in plan.NewlyMissing)
                Log("Co-op: the host has area effect " + AreaBlueprintName(h.Blueprint) + (h.OnUnit ? " (on a unit)" : "") + " that this copy does not; its look is shown here, without its effects");
            AreaMissingFxUpdate(plan.Missing);
#endif
        }

        bool ArealistMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "area.list") return false;   // Arealist.Topic
            if (Session == null || Session.Mode != SessionMode.Client || !AreaFollowOn) return true;
            bool first = !_areaFollow.Known;
            if (!_areaFollow.OnMessage(v, Time.realtimeSinceStartup)) { Once("arealist-bad", "Co-op: the host's list of area effects could not be read; ignored"); return true; }
            if (first) Log("Co-op: who is inside each lingering area spell follows the host from now on");
            return true;
        }

        void AreaMissingFxClear()
        {
            if (_areaMissingFx.Count == 0) return;
#if !COOP_STUBS
            foreach (object go in _areaMissingFx.Values) if (go is GameObject) Kingmaker.Visual.Particles.FxHelper.Destroy((GameObject)go);
#endif
            _areaMissingFx.Clear();
        }

#if !COOP_STUBS
        /// <summary>This copy's live areas as the list describes them (host ids; Id = UniqueId here).</summary>
        List<AreaInfo> AreaInfosHere(Dictionary<string, AreaEffectEntityData> byId = null)
        {
            var list = new List<AreaInfo>();
            foreach (AreaEffectEntityData area in Game.Instance.State.AreaEffects)
            {
                if (area == null || area.IsEnded || area.Blueprint == null) continue;
                UnitEntityData caster = area.Context != null ? area.Context.MaybeCaster : null;
                Vector3 p = area.Position;
                var a = new AreaInfo
                {
                    Id = area.UniqueId,
                    Blueprint = area.Blueprint.AssetGuid,
                    Caster = caster != null ? HostId(caster) : "",
                    X = p.x, Z = p.z,
                    OnUnit = area.View != null && area.View.OnUnit,
                };
                foreach (UnitEntityData u in area.UnitsInside) if (u != null) a.Inside.Add(HostId(u));
                list.Add(a);
                if (byId != null) byId[area.UniqueId] = area;
            }
            return list;
        }

        static string AreaName(AreaEffectEntityData area) { return area.Blueprint != null ? area.Blueprint.name : "?"; }

        /// <summary>
        /// Joined copy: a paired area whose units inside differ from the host's (units known here) for 3 s is logged once
        /// with the reason per unit: not known here, not eligible (out of the game, dead, asleep), the area's own spell
        /// resistance answer here ("sr overcome/resisted/none": none = not settled, e.g. held for the host's result), and
        /// the distance from the host's area. Reads only; changes nothing.
        /// </summary>
        void ArealistWatch(AreaPlan plan, Dictionary<string, AreaEffectEntityData> byId, List<AreaInfo> here, float now)
        {
            var live = new HashSet<string>(StringComparer.Ordinal);
            foreach (AreaInfo a in here)
            {
                live.Add(a.Id);
                AreaInfo h = _areaFollow.PairedWith(a.Id);
                if (h == null || h.Cut) continue;
                var hostKnown = new List<UnitEntityData>();
                int unknown = 0;
                foreach (string id in h.Inside) { UnitEntityData u = FindUnit(id); if (u != null && u.IsInGame) hostKnown.Add(u); else unknown++; }
                if (!_areaWatch.Note(a.Id, hostKnown.Count, a.Inside.Count, now, Game.Instance.IsPaused)) continue;
                AreaEffectEntityData area = byId[a.Id];
                var bp = area.Blueprint;
                var why = new List<string>();
                foreach (UnitEntityData u in hostKnown.Take(8))
                {
                    if (a.Inside.Contains(HostId(u))) continue;
                    bool eligible = u.IsInGame && (!u.Descriptor.State.IsDead || (bp != null && bp.AffectDead)) && (bp == null || !bp.IgnoreSleepingUnits || !u.IsSleeping);
                    bool sr; string srText = _areaSr.TryGet(area.UniqueId, u.UniqueId, out sr) ? (sr ? "overcome" : "resisted") : "none";
                    why.Add(u.CharacterName + "(" + HostId(u) + ") eligible=" + (eligible ? "yes" : "no") + " sr=" + srText
                        + " " + (u.Position - area.Position).magnitude.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "m");
                }
                double off = Arealist.Distance(a, h);
                Log("Co-op: area effect " + AreaName(area) + " has " + a.Inside.Count + " inside here, the host " + h.Inside.Count
                    + " (" + hostKnown.Count + " known here, " + unknown + " not) for 3 s; paired " + off.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m from the host's"
                    + "; spell resistance " + (AreahostOn ? "areahost on: " + (Session != null ? Session.DecisionsReport(Areadecide.Domain) : "") : "areahost off")
                    + "; " + _areaFollow.Report() + "; missing inside here: " + (why.Count == 0 ? "none (more inside here than on the host)" : string.Join(", ", why.ToArray())));
            }
            _areaWatch.Keep(live);
        }

        static System.Reflection.FieldInfo _areaPositionField;
        static bool _areaPositionLooked;

        /// <summary>
        /// Moves an area on the ground onto the host's point (x, z; this copy's height kept). 2.1.7b IL: Position reads
        /// View.transform.position, or the private m_Position when there is no view; CreateViewForData puts the view at
        /// m_Position, and the area's shape is a component of the view's object, so moving the transform moves the shape
        /// that ShouldUnitBeInside and UpdateUnits' bounds read. m_Position is set too so a save written now keeps it.
        /// GUESSED: that nothing else caches the old point (the Fx is a child of the view and moves with it).
        /// </summary>
        bool AreaMoveTo(AreaEffectEntityData area, AreaMove mv)
        {
            Vector3 p = area.Position;
            var to = new Vector3((float)mv.X, p.y, (float)mv.Z);
            if (!_areaPositionLooked)
            {
                _areaPositionLooked = true;
                _areaPositionField = typeof(AreaEffectEntityData).GetField("m_Position", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (_areaPositionField == null) Once("arealist-noposfield", "Co-op: an area effect's saved point (m_Position) is not in this game version; only its view is moved");
            }
            if (_areaPositionField != null) _areaPositionField.SetValue(area, to);
            if (area.View != null) area.View.transform.position = to;
            return true;
        }

        static string AreaBlueprintName(string guid)
        {
            var bp = ResourcesLibrary.TryGetBlueprint<BlueprintAbilityAreaEffect>(guid);
            return bp != null ? bp.name : guid;
        }

        /// <summary>The Fx of each missing host area on its point, until the host's area ends or is paired here.</summary>
        void AreaMissingFxUpdate(List<AreaInfo> missing)
        {
            var keep = new HashSet<string>(StringComparer.Ordinal);
            foreach (AreaInfo h in missing)
            {
                if (h.OnUnit) continue;
                string key = Arealist.HostKey(h);
                keep.Add(key);
                if (_areaMissingFx.ContainsKey(key)) continue;
                GameObject go = null;
                var bp = ResourcesLibrary.TryGetBlueprint<BlueprintAbilityAreaEffect>(h.Blueprint);
                if (bp != null && bp.Fx != null)
                {
                    GameObject prefab = bp.Fx.Load(false);
                    if (prefab != null) go = Kingmaker.Visual.Particles.FxHelper.SpawnFxOnPoint(prefab, new Vector3((float)h.X, AreaGroundY(h), (float)h.Z));
                }
                _areaMissingFx[key] = go;   // null: no look to show; not tried again while it stays missing
            }
            foreach (string key in _areaMissingFx.Keys.Where(k => !keep.Contains(k)).ToList())
            {
                if (_areaMissingFx[key] is GameObject) Kingmaker.Visual.Particles.FxHelper.Destroy((GameObject)_areaMissingFx[key]);
                _areaMissingFx.Remove(key);
            }
        }

        /// <summary>The list carries no height: the caster's, when it is here, else the first party member's.</summary>
        float AreaGroundY(AreaInfo h)
        {
            UnitEntityData caster = string.IsNullOrEmpty(h.Caster) ? null : FindUnit(h.Caster);
            if (caster != null) return caster.Position.y;
            UnitEntityData any = Game.Instance.Player.Party.FirstOrDefault();
            return any != null ? any.Position.y : 0f;
        }

        /// <summary>From the postfix: this copy's answer replaced by the host's where the host decides.</summary>
        public bool AreaInside(AreaEffectEntityData area, UnitEntityData unit, bool local)
        {
            if (!AreaFollowOn || area == null || unit == null || !Main.HostDecidesOutcomes) return local;
            Session session = Session;
            if (session == null || session.Mode != SessionMode.Client) return local;
            bool? host = _areaFollow.Inside(area.UniqueId, HostId(unit));
            if (host == null) return local;
            var bp = area.Blueprint;
            bool eligible = unit.IsInGame && (!unit.Descriptor.State.IsDead || (bp != null && bp.AffectDead)) && (bp == null || !bp.IgnoreSleepingUnits || !unit.IsSleeping);
            bool result = Arealist.Decide(local, host, eligible);
            if (result != local)
            {
                if (result) _areaFollow.PutIn++; else _areaFollow.KeptOut++;
            }
            return result;
        }
#endif

        /// <summary>
        /// Bot actions (part "areafollow"):
        ///   area-list [expect-host]   the live areas here (name, caster, units inside); expect-host (joined copy): fails
        ///                             unless every area here is paired with one of the host's, no host area is missing,
        ///                             and each paired area has the host's units inside (of those this copy knows)
        ///   area-stray                joined copy: a copy of the first live area, 6 m east, on this copy only (60 s)
        ///   area-end-local            joined copy: ends the first live area on this copy only (the host keeps it)
        ///   area-notes [expect-ended N] [expect-missing N]
        ///                             the counters (strays ended, missing, units kept out / put in) and the Fx shown;
        ///                             with expect-*: fails unless the joined copy's counter is at least N
        ///   area-end-all              ends every live area on this copy (a scenario's clean-up; run it on both copies)
        /// </summary>
        string ArealistBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "area-list" && w[0] != "area-stray" && w[0] != "area-end-local" && w[0] != "area-notes" && w[0] != "area-end-all")) return null;
#if COOP_STUBS
            return "skip: no game";
#else
            if (!InGame) return "fail: not in the game";
            bool client = session != null && session.Mode == SessionMode.Client;
            if (w[0] == "area-end-all")
            {
                int n = 0;
                foreach (AreaEffectEntityData area in Game.Instance.State.AreaEffects) if (area != null && !area.IsEnded) { area.ForceEnd(); n++; }
                return "ok: ended " + n + " area(s) here";
            }
            if (w[0] == "area-notes")
            {
                string notes = "switch " + (AreaFollowOn ? "on" : "off") + (session != null && session.Mode == SessionMode.Host ? "; sent " + _areaSender.Sent + " list(s)" : "")
                    + (client ? "; " + _areaFollow.Report() + ", inside differing 3 s " + _areaWatch.Differing + "; looks shown " + _areaMissingFx.Values.Count(g => g is GameObject) : "");
                for (int i = 1; i + 1 < w.Length; i += 2)
                {
                    int want;
                    if (!int.TryParse(w[i + 1], out want)) return "fail: " + w[i] + " needs a number";
                    if (w[i] != "expect-ended" && w[i] != "expect-missing") return "fail: unknown " + w[i];
                    if (!client) return "fail: " + w[i] + " is for a joined copy; " + notes;
                    int have = w[i] == "expect-ended" ? _areaFollow.Ended : _areaFollow.MissingSeen;
                    if (have < want) return "fail: " + w[i] + " " + want + ", have " + have + "; " + notes;
                }
                return "ok: " + notes;
            }
            var byId = new Dictionary<string, AreaEffectEntityData>(StringComparer.Ordinal);
            List<AreaInfo> here = AreaInfosHere(byId);
            if (w[0] == "area-stray" || w[0] == "area-end-local")
            {
                if (!client) return "fail: " + w[0] + " is for a joined copy";
                if (here.Count == 0) return "skip: no live area here";
                AreaEffectEntityData first = byId[here[0].Id];
                if (w[0] == "area-end-local") { first.ForceEnd(); return "ok: ended " + AreaName(first) + " here only"; }
                if (first.Context == null) return "skip: the area has no context to copy";
                Vector3 p = first.Position + new Vector3(6f, 0f, 0f);
                AreaEffectEntityData made = Kingmaker.Controllers.AreaEffectsController.Spawn(first.Context, first.Blueprint, new TargetWrapper(p, 0f), TimeSpan.FromSeconds(60));
                return made != null ? "ok: made a copy of " + AreaName(first) + " here only, 6 m east" : "fail: the game made no area";
            }
            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (UnitEntityData u in Game.Instance.State.Units) if (u.IsInGame) known.Add(HostId(u));
            var lines = new List<string>();
            var problems = new List<string>();
            foreach (AreaInfo a in here)
            {
                AreaEffectEntityData area = byId[a.Id];
                lines.Add(AreaName(area) + "<" + (a.Caster.Length > 0 ? a.Caster : "none") + " in " + a.Inside.Count);
                if (!client) continue;
                AreaVerdict? v = _areaFollow.VerdictOf(a.Id);
                AreaInfo h = _areaFollow.PairedWith(a.Id);
                if (v != AreaVerdict.Follow || h == null) { problems.Add(AreaName(area) + " not paired with a host area (" + (v == null ? "no plan" : v.ToString()) + ")"); continue; }
                if (h.Cut) continue;
                var hostIn = new HashSet<string>(h.Inside.Where(known.Contains), StringComparer.Ordinal);
                var hereIn = new HashSet<string>(a.Inside, StringComparer.Ordinal);
                if (!hostIn.SetEquals(hereIn)) problems.Add(AreaName(area) + " has " + hereIn.Count + " inside here, the host " + hostIn.Count
                    + (Game.Instance.IsPaused ? " (the game is paused here: no area changes who is inside until it is unpaused)" : ""));
            }
            string text = here.Count + " area(s): " + (lines.Count == 0 ? "none" : string.Join(", ", lines.ToArray()));
            if (w.Length > 1 && w[1] == "expect-host")
            {
                if (!client) return "fail: expect-host is for a joined copy; " + text;
                if (!_areaFollow.Usable(Time.realtimeSinceStartup, AreaId)) return "fail: no fresh host list; " + text;
                int pairedHost = here.Count(a => _areaFollow.PairedWith(a.Id) != null);
                if (_areaFollow.Host.Count > pairedHost) problems.Add((_areaFollow.Host.Count - pairedHost) + " host area(s) missing here");
                return problems.Count == 0 ? "ok: " + text + "; as the host's" : "fail: " + string.Join("; ", problems.ToArray()) + "; " + text;
            }
            return "ok: " + text;
#endif
        }
    }
}
