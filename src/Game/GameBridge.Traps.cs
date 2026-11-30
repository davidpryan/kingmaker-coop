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
    // Part of GameBridge: the "traps" part (see the region comments). Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
    #if !COOP_STUBS
        #region traps
        // ================================================================ traps: a trap's look and sound on the clients
        //
        // A client's traps do not go off on their own (region "local": OnTriggerTrap). TrapObjectView.TriggerTrap
        // (checked in the game's IL) is: with a BlueprintTrap.ElementsData(triggeringUnit, trap) scope, if
        // Blueprint.TriggerConditions pass, run Blueprint.TrapActions, AkSoundEngine.PostEvent(TriggerSound,
        // gameObject), Deactivate(). The actions are mostly TrapCastSpell / EvaluatedTrapCastSpell: the trap's hidden
        // actor casts a spell through Rulebook.Trigger(new RuleCastSpell(...)), so the damage, saving throws, buffs
        // and area effects are rules, which only the host runs (their results reach the client as corrections).
        //
        // The host now tells the clients when one of its traps went off ("traps.fired": trap map-object UniqueId,
        // triggering unit). The client plays only what is seen and heard, never a rule:
        // - the trap's TriggerSound, and the purely presentational actions in TrapActions (SpawnFx, Play2DSound,
        //   Play3DSound);
        // - for each spell the trap casts: the spell's AbilitySpawnFx (OnStart, then OnApplyEffect, the way
        //   AbilityExecutionProcess spawns them, through AbilitySpawnFx.Spawn with a context that is only built,
        //   never executed), its projectiles (AbilityDeliverProjectile, launched at a point with no rule attached),
        //   and the Fx prefab of any area effect the spell would spawn (ContextActionSpawnAreaEffect), removed
        //   again after the area's simple duration (at most a minute of game time; 3 rounds when it is rolled).
        // Then the trap is switched off here as on the host (Deactivate); "local.objects" would do the same later.

        /// <summary>Client: show the host's traps going off (sound, effects, a combat-log line). On by default.</summary>
        public static bool ClientShowsTrapEffects = true;
        /// <summary>Client: add "Trap ... triggered by ..." to the combat log (the host's lines come from its rules).</summary>
        public static bool ClientTrapLogLine = true;

        const float TrapProjectileWait = 4f;          // seconds an effect waits for its projectile to land
        const double TrapAreaMaxSeconds = 60.0;       // game seconds an area effect's look is kept at most
        const double TrapAreaDefaultSeconds = 18.0;   // 3 rounds when the area's duration is rolled or computed

        public int TrapsSent, TrapsReceived, TrapsPlayed, TrapsFailed;
        string _trapLast = "";

        class TrapPendingApply
        {
            public List<Kingmaker.Controllers.Projectiles.Projectile> Projectiles;
            public Action Apply;
            public float Started;
        }
        readonly List<TrapPendingApply> _trapPending = new List<TrapPendingApply>();
        readonly List<KeyValuePair<GameObject, TimeSpan>> _trapAreaFx = new List<KeyValuePair<GameObject, TimeSpan>>();
        string _trapFxArea = "";

        static readonly System.Reflection.MethodInfo TriggerTrapMethod = typeof(TrapObjectView).GetMethod("TriggerTrap",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, new[] { typeof(UnitEntityData) }, null);

        // ---------------------------------------------------------------- host

        /// <summary>Hook, postfix on TrapObjectView.TriggerTrap(UnitEntityData triggeringUnit) (host): a trap that was
        /// armed before and is off now went off; the clients are told so they can show it.</summary>
        public void AfterTriggerTrap(TrapObjectView trap, UnitEntityData triggeringUnit, bool wasActive)
        {
            if (Session == null || Session.Mode != SessionMode.Host || Session.PlayerCount <= 1 || !InGame) return;
            if (trap == null || !wasActive || trap.TrapActive || trap.Data == null || string.IsNullOrEmpty(trap.Data.UniqueId)) return;
            var v = new Dictionary<string, string>
            {
                { "id", trap.Data.UniqueId },
                { "unit", triggeringUnit != null ? HostId(triggeringUnit) : "" },
                { "name", trap.name ?? "" },
                { "_area", AreaId }
            };
            Session.SendGame("traps.fired", v);
            TrapsSent++;
            LocalNote("traps-sent-" + trap.Data.UniqueId, "Co-op: trap '" + trap.name + "' went off here (" + (triggeringUnit != null ? triggeringUnit.CharacterName : "nobody") + "); the others are shown it", 2f);
        }

        // ---------------------------------------------------------------- client

        void OnHostTrapFired(Dictionary<string, string> v)
        {
            TrapsReceived++;
            if (!ClientShowsTrapEffects || !IsWelcomedClient || !InGame) return;
            string id = Value(v, "id");
            if (Value(v, "_area") != AreaId)
            {
                LocalNote("traps-area", "Co-op: the host's trap '" + Value(v, "name") + "' went off in another area; not shown here", 10f);
                return;
            }
            MapObjectEntityData d = FindMapObject(id);
            var trap = d == null ? null : d.View as TrapObjectView;
            if (trap == null)
            {
                TrapsFailed++;
                LocalNote("traps-missing", "Co-op: the host's trap '" + Value(v, "name") + "' (" + id + ") is not on this copy; its effect is not shown", 10f);
                return;
            }
            UnitEntityData unit = string.IsNullOrEmpty(Value(v, "unit")) ? null : FindUnit(Value(v, "unit"));
            string played = PlayTrapVisuals(trap, unit, true);
            Log("Co-op: the host's trap '" + trap.name + "' went off (" + (unit != null ? unit.CharacterName : "?") + "); shown here without its rules: " + played);
        }

        /// <summary>Shows a trap going off without running a rule: sound, effects, projectiles, area looks; then (when
        /// <paramref name="switchOff"/>) switches it off as TriggerTrap does. Returns what was played.</summary>
        string PlayTrapVisuals(TrapObjectView trap, UnitEntityData unit, bool switchOff)
        {
            var done = new List<string>();
            bool remote = ApplyingRemote;
            ApplyingRemote = true;
            try
            {
                if (_trapFxArea != AreaId) { ClearTrapFx(); _trapFxArea = AreaId; }
                if (!string.IsNullOrEmpty(trap.TriggerSound))
                {
                    try { AkSoundEngine.PostEvent(trap.TriggerSound, trap.gameObject); done.Add("sound " + trap.TriggerSound); }
                    catch (Exception ex) { done.Add("sound failed (" + ex.GetType().Name + ")"); }
                }
                var blueprint = trap.Blueprint;
                var spells = new List<string>();
                if (blueprint != null && blueprint.TrapActions != null)
                {
                    using (new Kingmaker.Blueprints.Area.BlueprintTrap.ElementsData(unit, trap))
                        TrapWalk(blueprint.TrapActions.Actions, trap, unit, done, spells, 0);
                }
                if (ClientTrapLogLine) TrapLogLine(trap, unit, spells);
                if (switchOff && trap.TrapActive)
                {
                    trap.Deactivate();
                    done.Add("switched off");
                }
                TrapsPlayed++;
            }
            catch (Exception ex)
            {
                TrapsFailed++;
                done.Add("stopped: " + ex.GetType().Name + " " + ex.Message);
            }
            finally { ApplyingRemote = remote; }
            _trapLast = trap.name + ": " + (done.Count == 0 ? "nothing to show" : string.Join(", ", done.ToArray()));
            return done.Count == 0 ? "nothing to show" : string.Join(", ", done.ToArray());
        }

        /// <summary>Walks a trap's actions; runs only the ones that are pure sight and sound, and shows the spells it casts.</summary>
        void TrapWalk(Kingmaker.ElementsSystem.GameAction[] actions, TrapObjectView trap, UnitEntityData unit, List<string> done, List<string> spells, int depth)
        {
            if (actions == null || depth > 5) return;
            foreach (Kingmaker.ElementsSystem.GameAction a in actions)
            {
                if (a == null) continue;
                try
                {
                    var cast = a as Kingmaker.Designers.EventConditionActionSystem.Actions.TrapCastSpell;
                    var evaluated = a as Kingmaker.Designers.EventConditionActionSystem.Actions.EvaluatedTrapCastSpell;
                    var conditional = a as Kingmaker.Designers.EventConditionActionSystem.Actions.Conditional;
                    if (cast != null)
                        TrapShowCast(trap.Actor, cast.Spell, cast.TargetPoint, cast.TargetUnit != null ? cast.TargetUnit.GetValue() : unit, cast.ActorPosition, done, spells);
                    else if (evaluated != null)
                    {
                        UnitEntityData actor = trap.Actor;
                        if (evaluated.TrapObject != null)
                        {
                            MapObjectEntityData other = evaluated.TrapObject.GetValue();
                            var otherTrap = other == null ? null : other.View as TrapObjectView;
                            if (otherTrap != null) actor = otherTrap.Actor;
                        }
                        TrapShowCast(actor, evaluated.Spell, evaluated.TargetPoint, evaluated.TriggeringUnit != null ? evaluated.TriggeringUnit.GetValue() : unit, evaluated.ActorPosition, done, spells);
                    }
                    else if (a is Kingmaker.Designers.EventConditionActionSystem.Actions.SpawnFx
                        || a is Kingmaker.Designers.EventConditionActionSystem.Actions.Play3DSound
                        || a is Kingmaker.Designers.EventConditionActionSystem.Actions.Play2DSound)
                    {
                        a.RunAction();
                        done.Add(a.GetType().Name);
                    }
                    else if (conditional != null)
                    {
                        bool yes = true;
                        try { yes = conditional.ConditionsChecker == null || conditional.ConditionsChecker.Check(null); } catch (Exception) { }
                        Kingmaker.ElementsSystem.ActionList branch = yes ? conditional.IfTrue : conditional.IfFalse;
                        if (branch != null) TrapWalk(branch.Actions, trap, unit, done, spells, depth + 1);
                    }
                    else
                    {
                        // Other actions are not run; spells or effects nested in them are still looked for.
                        foreach (var list in TrapNestedLists(a))
                            TrapWalk(list.Actions, trap, unit, done, spells, depth + 1);
                    }
                }
                catch (Exception ex) { done.Add(a.GetType().Name + " not shown (" + ex.GetType().Name + ")"); }
            }
        }

        static IEnumerable<Kingmaker.ElementsSystem.ActionList> TrapNestedLists(object element)
        {
            foreach (var f in element.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
            {
                if (f.FieldType == typeof(Kingmaker.ElementsSystem.ActionList))
                {
                    var list = f.GetValue(element) as Kingmaker.ElementsSystem.ActionList;
                    if (list != null) yield return list;
                }
                else if (f.FieldType == typeof(Kingmaker.ElementsSystem.ActionList[]))
                {
                    var lists = f.GetValue(element) as Kingmaker.ElementsSystem.ActionList[];
                    if (lists != null) foreach (var l in lists) if (l != null) yield return l;
                }
            }
        }

        /// <summary>The look of one spell a trap casts: what AbilityExecutionProcess would spawn, without its rules.</summary>
        void TrapShowCast(UnitEntityData actor, BlueprintAbility spell, Kingmaker.ElementsSystem.PositionEvaluator targetPoint, UnitEntityData targetUnit,
            Kingmaker.ElementsSystem.PositionEvaluator actorPosition, List<string> done, List<string> spells)
        {
            if (spell == null) return;
            spells.Add(spell.Name);
            if (actor == null || actor.View == null) { done.Add(spell.name + ": the trap has no caster here"); return; }
            if (spell.HasVariants) { done.Add(spell.name + ": a spell with variants, not shown"); return; }
            if (actorPosition != null)
            {
                // TrapCastSpell moves its (hidden) caster the same way before casting.
                actor.Position = actorPosition.GetValue();
                actor.View.transform.position = actor.Position;
            }
            var data = new AbilityData(spell, actor.Descriptor);
            TargetWrapper target;
            switch (data.TargetAnchor)
            {
                case AbilityTargetAnchor.Owner: target = actor; break;
                case AbilityTargetAnchor.Unit: target = targetUnit != null ? (TargetWrapper)targetUnit : (TargetWrapper)actor.Position; break;
                default: target = targetPoint != null ? (TargetWrapper)targetPoint.GetValue() : (targetUnit != null ? (TargetWrapper)targetUnit.Position : (TargetWrapper)actor.Position); break;
            }
            var context = new AbilityExecutionContext(data, new AbilityParams(), target, null);
            var spawners = spell.GetComponents<Kingmaker.UnitLogic.Abilities.Components.Base.AbilitySpawnFx>().ToList();
            context.FxSpawners = spawners;
            int fx = 0;
            foreach (var s in spawners)
                if (s.Time == Kingmaker.UnitLogic.Abilities.Components.Base.AbilitySpawnFxTime.OnStart) { s.Spawn(context, null, null); fx++; }

            // Who the effect lands on: the unit aimed at, else the one who set the trap off.
            TargetWrapper selected = target.Unit != null ? target : (targetUnit != null ? (TargetWrapper)targetUnit : null);
            Vector3 landing = target.Point;
            Action apply = () =>
            {
                bool was = ApplyingRemote;
                ApplyingRemote = true;
                try
                {
                    foreach (var s in spawners)
                    {
                        if (s.Time != Kingmaker.UnitLogic.Abilities.Components.Base.AbilitySpawnFxTime.OnApplyEffect) continue;
                        if (s.UsesSelectedTarget) { if (selected != null) s.Spawn(context, selected, null); }
                        else s.Spawn(context, null, null);
                    }
                    TrapShowAreas(spell, selected, landing);
                }
                catch (Exception ex) { LocalNote("traps-apply", "Co-op: a trap effect's look failed here: " + ex.Message, 10f); }
                finally { ApplyingRemote = was; }
            };
            int launched = 0;
            var projectiles = new List<Kingmaker.Controllers.Projectiles.Projectile>();
            var deliver = spell.GetComponent<Kingmaker.UnitLogic.Abilities.Components.AbilityDeliverProjectile>();
            if (deliver != null && deliver.Projectiles != null)
                foreach (Kingmaker.Blueprints.BlueprintProjectile p in deliver.Projectiles)
                {
                    if (p == null) continue;
                    // Aimed at a point, with no rule attached: nothing is rolled or deflected when it lands.
                    var shot = Game.Instance.ProjectileController.Launch(actor, (TargetWrapper)landing, p, Kingmaker.RuleSystem.Rules.AttackResult.Hit, null);
                    if (shot != null) { projectiles.Add(shot); launched++; }
                }
            foreach (var s in spawners) if (s.Time == Kingmaker.UnitLogic.Abilities.Components.Base.AbilitySpawnFxTime.OnApplyEffect) fx++;
            if (projectiles.Count > 0) _trapPending.Add(new TrapPendingApply { Projectiles = projectiles, Apply = apply, Started = Time.realtimeSinceStartup });
            else apply();
            done.Add(spell.name + " (" + fx + " effect(s)" + (launched > 0 ? ", " + launched + " projectile(s)" : "") + ")");
        }

        /// <summary>The Fx of each area effect the spell would spawn, on the point (or unit), removed after its duration.</summary>
        void TrapShowAreas(BlueprintAbility spell, TargetWrapper selected, Vector3 point)
        {
            var areas = new List<Kingmaker.UnitLogic.Mechanics.Actions.ContextActionSpawnAreaEffect>();
            foreach (var run in spell.GetComponents<Kingmaker.UnitLogic.Abilities.Components.AbilityEffectRunAction>())
                if (run != null && run.Actions != null) TrapFindAreas(run.Actions.Actions, areas, 0);
            foreach (var spawn in areas.Distinct())
            {
                if (spawn.AreaEffect == null || spawn.AreaEffect.Fx == null) continue;
                GameObject prefab = spawn.AreaEffect.Fx.Load(false);
                if (prefab == null) continue;
                GameObject go = spawn.OnUnit && selected != null && selected.Unit != null && selected.Unit.View != null
                    ? Kingmaker.Visual.Particles.FxHelper.SpawnFxOnUnit(prefab, selected.Unit.View, null, Vector3.zero)
                    : Kingmaker.Visual.Particles.FxHelper.SpawnFxOnPoint(prefab, point);
                if (go == null) continue;
                _trapAreaFx.Add(new KeyValuePair<GameObject, TimeSpan>(go, Game.Instance.TimeController.GameTime + TimeSpan.FromSeconds(TrapAreaSeconds(spawn.DurationValue))));
            }
        }

        static void TrapFindAreas(Kingmaker.ElementsSystem.GameAction[] actions, List<Kingmaker.UnitLogic.Mechanics.Actions.ContextActionSpawnAreaEffect> found, int depth)
        {
            if (actions == null || depth > 5) return;
            foreach (var a in actions)
            {
                if (a == null) continue;
                var spawn = a as Kingmaker.UnitLogic.Mechanics.Actions.ContextActionSpawnAreaEffect;
                if (spawn != null) { found.Add(spawn); continue; }
                foreach (var list in TrapNestedLists(a)) TrapFindAreas(list.Actions, found, depth + 1);
            }
        }

        /// <summary>Game seconds an area's look stays: its duration when it is a plain number, else 3 rounds; at most a minute.</summary>
        static double TrapAreaSeconds(Kingmaker.UnitLogic.Mechanics.ContextDurationValue duration)
        {
            if (duration == null || duration.BonusValue == null || !duration.BonusValue.IsValueSimple
                || (duration.DiceType != Kingmaker.RuleSystem.DiceType.Zero && duration.DiceCountValue != null && !duration.DiceCountValue.IsZero))
                return TrapAreaDefaultSeconds;
            double unit = 6.0;
            switch (duration.Rate)
            {
                case Kingmaker.UnitLogic.Mechanics.DurationRate.Minutes: unit = 60.0; break;
                case Kingmaker.UnitLogic.Mechanics.DurationRate.TenMinutes: unit = 600.0; break;
                case Kingmaker.UnitLogic.Mechanics.DurationRate.Hours: unit = 3600.0; break;
                case Kingmaker.UnitLogic.Mechanics.DurationRate.Days: unit = 86400.0; break;
            }
            double seconds = duration.BonusValue.Value * unit;
            if (seconds <= 0) return TrapAreaDefaultSeconds;
            return Math.Min(seconds, TrapAreaMaxSeconds);
        }

        void TrapLogLine(TrapObjectView trap, UnitEntityData unit, List<string> spells)
        {
            try
            {
                var ui = Game.Instance.UI;
                var log = ui == null || ui.BattleLogManager == null ? null : ui.BattleLogManager.LogView;
                if (log == null) return;
                string what = spells.Count > 0 ? string.Join(", ", spells.Distinct().Where(s => !string.IsNullOrEmpty(s)).ToArray()) : "";
                string text = "Trap" + (what.Length > 0 ? " (" + what + ")" : "") + " triggered" + (unit != null ? " by " + unit.CharacterName : "") + " - on the host";
                log.AddLogEntry(text, new Color32(214, 160, 92, 255), Kingmaker.UI.Log.LogChannel.Combat, null, Kingmaker.UI.Log.PrefixIcon.None);
            }
            catch (Exception ex) { LocalNote("traps-log", "Co-op: could not add the trap line to the combat log: " + ex.Message, 60f); }
        }

        void ClearTrapFx()
        {
            foreach (var kv in _trapAreaFx) if (kv.Key != null) Kingmaker.Visual.Particles.FxHelper.Destroy(kv.Key);
            _trapAreaFx.Clear();
            _trapPending.Clear();
        }

        void TrapsTick(float dt)
        {
            if (_trapPending.Count == 0 && _trapAreaFx.Count == 0) return;
            if (!InGame || AreaId != _trapFxArea) { _trapAreaFx.Clear(); _trapPending.Clear(); return; }   // the area's Fx went with it
            float now = Time.realtimeSinceStartup;
            for (int i = _trapPending.Count - 1; i >= 0; i--)
            {
                TrapPendingApply p = _trapPending[i];
                bool landed = p.Projectiles.All(new Func<Kingmaker.Controllers.Projectiles.Projectile, bool>(CtProjectileDone));
                if (!landed && now - p.Started < TrapProjectileWait) continue;
                _trapPending.RemoveAt(i);
                p.Apply();
            }
            TimeSpan game = Game.Instance.TimeController.GameTime;
            for (int i = _trapAreaFx.Count - 1; i >= 0; i--)
            {
                if (_trapAreaFx[i].Key != null && game < _trapAreaFx[i].Value) continue;
                if (_trapAreaFx[i].Key != null) Kingmaker.Visual.Particles.FxHelper.Destroy(_trapAreaFx[i].Key);
                _trapAreaFx.RemoveAt(i);
            }
        }

        /// <summary>The game messages of this part. True when the topic was one of them.</summary>
        bool OnTrapsMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "traps.fired") return false;
            if (Session.Mode == SessionMode.Client) OnHostTrapFired(v);
            return true;
        }

        // ---------------------------------------------------------------- test bot

        TrapObjectView BotNearestTrap(UnitEntityData unit, string name, bool armedOnly)
        {
            TrapObjectView best = null;
            float bestDistance = 40f;
            foreach (MapObjectEntityData d in Game.Instance.State.MapObjects)
            {
                var trap = d == null || !d.IsInGame ? null : d.View as TrapObjectView;
                if (trap == null || (armedOnly && !trap.TrapActive)) continue;
                if (!string.IsNullOrEmpty(name) && trap.name.IndexOf(name, StringComparison.OrdinalIgnoreCase) < 0) continue;
                float distance = (trap.transform.position - unit.Position).magnitude;
                if (distance <= bestDistance) { best = trap; bestDistance = distance; }
            }
            return best;
        }

        /// <summary>Bot actions: trap-fire &lt;member&gt; [name] (host: the nearest armed trap goes off at the member,
        /// with its rules), trap-show &lt;member&gt; [name] (this copy: only the look of the nearest trap), trap-stats.</summary>
        string BotTraps(string[] w, Session session)
        {
            var inv = CultureInfo.InvariantCulture;
            if (w[0] == "trap-fire" || w[0] == "trap-show")
            {
                bool fire = w[0] == "trap-fire";
                if (w.Length < 2) return "fail: " + w[0] + " needs a party member (and optionally part of the trap's name)";
                if (fire && session.Mode == SessionMode.Client) return "fail: only the host sets traps off (its rules decide); use trap-show on a client";
                UnitEntityData unit = BotUnit(w[1]);
                if (unit == null) return "fail: no party member '" + w[1] + "'";
                TrapObjectView trap = BotNearestTrap(unit, w.Length > 2 ? w[2] : null, fire);
                if (trap == null) return "fail: no " + (fire ? "armed " : "") + "trap" + (w.Length > 2 ? " named like '" + w[2] + "'" : "") + " within 40 m of " + unit.CharacterName;
                float distance = (trap.transform.position - unit.Position).magnitude;
                if (!fire) return "ok: " + trap.name + " " + distance.ToString("0.0", inv) + " m from " + unit.CharacterName + " shown here only: " + PlayTrapVisuals(trap, unit, false);
                if (TriggerTrapMethod == null) return "fail: TrapObjectView.TriggerTrap not found";
                int sentBefore = TrapsSent;
                TriggerTrapMethod.Invoke(trap, new object[] { unit });
                return "ok: " + trap.name + " " + distance.ToString("0.0", inv) + " m from " + unit.CharacterName + " set off; armed now=" + trap.TrapActive
                    + " clients told=" + (TrapsSent > sentBefore) + " (spells: " + TrapSpellNames(trap) + ")";
            }
            if (w[0] == "trap-stats")
                return "ok: traps sent=" + TrapsSent + " received=" + TrapsReceived + " shown=" + TrapsPlayed + " failed=" + TrapsFailed
                    + " pending=" + _trapPending.Count + " area looks=" + _trapAreaFx.Count + (_trapLast.Length > 0 ? " last: " + _trapLast : "");
            return null;
        }

        static string TrapSpellNames(TrapObjectView trap)
        {
            var names = new List<string>();
            if (trap.Blueprint != null && trap.Blueprint.TrapActions != null && trap.Blueprint.TrapActions.Actions != null)
                foreach (var a in trap.Blueprint.TrapActions.Actions)
                {
                    var c = a as Kingmaker.Designers.EventConditionActionSystem.Actions.TrapCastSpell;
                    var e = a as Kingmaker.Designers.EventConditionActionSystem.Actions.EvaluatedTrapCastSpell;
                    if (c != null && c.Spell != null) names.Add(c.Spell.name);
                    else if (e != null && e.Spell != null) names.Add(e.Spell.name);
                    else if (a != null) names.Add(a.GetType().Name);
                }
            return names.Count == 0 ? "none" : string.Join(", ", names.ToArray());
        }
        #endregion
#endif

    }
}
