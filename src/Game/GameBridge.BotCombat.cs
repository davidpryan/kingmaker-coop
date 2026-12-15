#if !COOP_STUBS
using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Facts;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using KingmakerCoop.Net;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botcombat" part (issue #354 section E). Test bot only; nothing here runs for players,
    // sends a message of its own or installs a hook. Rules: src/Botcombat.cs (game-free, with the guids it uses).
    //
    // The scenarios for the opt-in host decisions (prone #266, confusion #218, pits #262, mirror images #267, stealth
    // #216) needed an enemy that trips, a caster of the spell, or a guessed blueprint name. These actions let each
    // scenario bring its own from the early save (Oleg's trading post):
    //
    //   spawn-fact <fact guid> [else <unit guid>] [prefer <name part>] [words of "spawn"...]          (host)
    //       spawns the unit blueprint whose AddFacts hold that fact (a feature such as the tripping bite): suitable
    //       ones first (BotspawnLib.Unsuitable), then names containing the part, then the lowest CR (Botcombat.Choose).
    //       None: the "else" unit guid, if given. The blueprint is handed to "spawn" (its guid and the remaining words),
    //       so everything else is as there: the clients make the unit under the host's id.
    //   ability-add <member> <ability guid|name> [dc <n>] [off]                                       (THIS copy)
    //       the ability (a spell) becomes one of the member's own abilities (UnitDescriptor.Abilities), usable without a
    //       spellbook or a slot, like a spell-like ability; caster level = character level (RuleCalculateAbilityParams,
    //       read in the IL, with no spellbook). dc: AbilityData.OverrideDC on this copy. Nothing carries abilities
    //       between copies: send it to H and to C (an order the host relays is looked up in the copy's own abilities,
    //       FindAbility). off: takes it away; on the host also every buff on the member that came from that ability
    //       (Buff.Context.SourceAbility), so a Mirror Image cast is ended too (the clients get that with the buff
    //       corrections).
    //   ability-use <member> <ability guid|name> [at self|enemy|<member>]                              (either copy)
    //       orders the member to use that own ability, as a click on the action bar would (UnitUseAbility, which the
    //       order hook relays). at: default enemy when the ability can target enemies, else self. A unit target the
    //       ability cannot take is aimed at the ground under it (Botcombat.Aim). On a joined copy only for a member this
    //       player controls (SpellcastNotOwn).
    //   cast-blocked <member>         "yes: <why>" when the member cannot be counted on to cast a spell (casting forbidden now,
    //                                 polymorphed, or a toggle whose buff forbids spells such as rage), else "no" (src/Castready.cs);
    //                                 asked by the bot's "pick ... caster"
    //   ability-buffs <member> <ability guid|name> [expect on|off]                                      (either copy)
    //       the buffs on the member that came from that ability (Buff.Context.SourceAbility: a cast landed); expect on:
    //       fails unless there is one, off: unless there is none
    //   pit-count <n>                 this copy: units in a pit (UnitPartInPit) at least n (0: none at all)
    //   stealth-set <member> on|off   the action bar's stealth button for the member (StealthSwitchButton.SetStealthEnabled
    //                                 through the existing lookup, so the existing prefix sends it as a click would)
    //   stealth-state [expect-host | expect <member> on|off]
    //                                 who is in stealth on this copy; expect-host (joined copy): the same as the host's
    //                                 newest list (of the units this copy knows); expect: that member is (not) hidden here
    //
    // Game members used (2.1.7b member lists and IL; none of this has run in the game): BlueprintUnit.AddFacts
    // (public field BlueprintUnitFact[]), .CR; ResourcesLibrary.GetBlueprints<BlueprintUnit>(), TryGetBlueprint<T>(guid),
    // GetBlueprints<BlueprintAbility>() (through BotgiveLib.Spell); UnitDescriptor.Abilities (public field
    // AbilityCollection): AddFact(BlueprintFact, MechanicsContext) (FactCollection, public), GetAbility(BlueprintAbility),
    // RemoveFact(BlueprintFact); Ability.Data (public field AbilityData); AbilityData.OverrideDC (public set),
    // IsAvailableForCast; BlueprintAbility.CanTargetSelf/CanTargetEnemies/CanTargetFriends/CanTargetPoint (public
    // fields); UnitUseAbility(AbilityData, TargetWrapper); TargetWrapper(UnitEntityData), TargetWrapper(Vector3, float);
    // UnitDescriptor.Buffs.Enumerable, Buff.Context.SourceAbility, Buff.Remove(), Buff.MakePermanent() (public; IL: clears m_EndTime, then Owner.Buffs.UpdateNextEvent()), Buff.IsPermanent, Buff.TimeLeft; UnitPartInPit; Game.State.AwakeUnits,
    // UnitState.IsInStealth (public get).
    // GUESSED: that wolves of the game carry the tripping bite in AddFacts (the gunslinger mod builds its own summons
    // that way); that a spell given as an own ability casts as a spell-like ability does.
    public partial class GameBridge
    {
#if !COOP_STUBS
        /// <summary>Bot actions of this part; null when the words are not one of them.</summary>
        string BotcombatAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            if (w[0] != "spawn-fact" && w[0] != "ability-add" && w[0] != "ability-use" && w[0] != "ability-buffs" && w[0] != "buff-give" && w[0] != "pit-count" && w[0] != "stealth-set" && w[0] != "stealth-state" && w[0] != "cast-blocked") return null;
            if (!InGame) return "fail: not in a game";
            if (w[0] == "cast-blocked")
            {
                if (w.Length != 2) return "fail: cast-blocked <member>";
                UnitEntityData who = BotUnit(w[1]);
                return who == null ? "fail: no party member '" + w[1] + "'" : Castready.Answer(who.CharacterName, BotcombatLib.CastWhy(who));
            }
            if (w[0] == "spawn-fact") return BotcombatSpawn(w, session);
            if (w[0] == "ability-add") return BotcombatAdd(w, session);
            if (w[0] == "ability-use") return BotcombatUse(w, session);
            if (w[0] == "ability-buffs") return BotcombatBuffs(w);
            if (w[0] == "buff-give") return BotcombatBuffGive(w);
            if (w[0] == "pit-count") return BotcombatPit(w);
            if (w[0] == "stealth-set") return BotcombatStealthSet(w, session);
            return BotcombatStealthState(w, session);
        }

        string BotcombatSpawn(string[] w, Session session)
        {
            const string usage = "fail: spawn-fact <fact guid> [else <unit guid>] [prefer <name part>] [near <member>] [dist <m>] [enemy|neutral|asis] [hp <n>]";
            if (w.Length < 2 || !Botcombat.IsGuid(w[1])) return usage;
            if (session.Mode == SessionMode.Client) return "fail: only the host spawns (clients make the host's unit under its id)";
            int at = 2;
            string fallback = null, prefer = "";
            while (at + 1 < w.Length && (w[at] == "else" || w[at] == "prefer"))
            {
                if (w[at] == "else") { if (!Botcombat.IsGuid(w[at + 1])) return usage; fallback = w[at + 1].ToLowerInvariant(); }
                else prefer = w[at + 1];
                at += 2;
            }
            string fact = w[1].ToLowerInvariant();
            BlueprintUnitFact factBp = ResourcesLibrary.TryGetBlueprint<BlueprintUnitFact>(fact);
            List<BlueprintUnit> carriers = BotcombatLib.Carriers(fact);
            string how;
            BlueprintUnit bp = null;
            if (carriers.Count > 0)
            {
                int i = Botcombat.Choose(BotcombatLib.Rows(carriers), prefer);
                if (i >= 0) bp = carriers[i];
                how = "chosen among " + carriers.Count + " unit blueprint(s) carrying " + (factBp != null ? factBp.name : "fact") + " " + fact + ": " + BotcombatLib.Describe(carriers, 8);
            }
            else how = "no unit blueprint carries " + (factBp != null ? factBp.name + " " + fact : "fact " + fact + " (no such blueprint)");
            if (bp == null && fallback != null)
            {
                bp = ResourcesLibrary.TryGetBlueprint<BlueprintUnit>(fallback);
                how += bp != null ? "; took the fallback " + bp.name + " " + fallback : "; the fallback " + fallback + " is no unit blueprint either";
            }
            if (bp == null) return "skip: " + how;
            var words = new List<string> { "spawn", bp.AssetGuid };
            for (int i = at; i < w.Length; i++) words.Add(w[i]);
            string answer = BotspawnAction(words.ToArray(), session);
            if (answer == null) return "fail: the spawn action did not answer";
            Log("Co-op: test bot: spawn-fact took " + bp.name + " (" + bp.AssetGuid + "); " + how);
            return answer + "; spawn-fact took " + bp.name + " " + bp.AssetGuid + " cr " + bp.CR + " (" + how + ")";
        }

        string BotcombatAdd(string[] w, Session session)
        {
            const string usage = "fail: ability-add <member> <ability guid|name> [dc <n>] [off]";
            if (w.Length < 3) return usage;
            bool off = false; int dc = 0;
            for (int i = 3; i < w.Length; i++)
            {
                if (w[i] == "off") off = true;
                else if (w[i] == "dc" && i + 1 < w.Length && int.TryParse(w[i + 1], out dc) && dc >= 1 && dc <= 99) i++;
                else return usage + " (dc 1 to 99)";
            }
            UnitEntityData unit = BotUnit(w[1]);
            // "off" is a closing step: a member who is not in the party (a twin switched out, a set-up that never ran) has
            // nothing to take, and the scenario's backup-load restores the rest (q886: n-twins-switch, twins-switch)
            if (unit == null) return off ? "ok: no party member '" + w[1] + "' on this copy; nothing to take" : "fail: no party member '" + w[1] + "'";
            string why;
            BlueprintAbility bp = BotgiveLib.Spell(w[2], out why);
            if (bp == null) return why;
            Ability has = unit.Descriptor.Abilities.GetAbility(bp);
            if (off)
            {
                int ended = 0;
                if (session.Mode != SessionMode.Client)
                    foreach (Buff buff in unit.Descriptor.Buffs.Enumerable.ToList())
                        if (buff != null && buff.Context != null && buff.Context.SourceAbility == bp) { buff.Remove(); ended++; }
                if (has != null) unit.Descriptor.Abilities.RemoveFact(bp);
                return "ok: " + bp.name + " " + bp.AssetGuid + (has != null ? " taken from " : " was not one of the abilities of ") + unit.CharacterName + " on this copy"
                    + (session.Mode != SessionMode.Client ? "; " + ended + " buff(s) from it ended" : "");
            }
            if (has == null) has = unit.Descriptor.Abilities.AddFact(bp, null) as Ability;
            if (has == null) return "fail: the game did not add " + bp.name + " to " + unit.CharacterName;
            if (dc > 0 && has.Data != null) has.Data.OverrideDC = dc;
            return "ok: " + bp.name + " " + bp.AssetGuid + " is one of " + unit.CharacterName + "'s abilities on this copy" + (dc > 0 ? ", dc " + dc : "")
                + "; ready " + (has.Data != null && has.Data.IsAvailableForCast ? "yes" : "no") + "; targets " + BotcombatLib.Targets(bp);
        }

        string BotcombatUse(string[] w, Session session)
        {
            const string usage = "fail: ability-use <member> <ability guid|name> [at self|enemy|<member>]";
            if (w.Length < 3 || (w.Length > 3 && (w.Length != 5 || w[3] != "at"))) return usage;
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            { string notOwn = SpellcastNotOwn(unit, session); if (notOwn != null) return notOwn; }
            string why;
            BlueprintAbility bp = BotgiveLib.Spell(w[2], out why);
            if (bp == null) return why;
            Ability has = unit.Descriptor.Abilities.GetAbility(bp);
            if (has == null || has.Data == null) return "skip: " + bp.name + " is not one of " + unit.CharacterName + "'s abilities on this copy (ability-add first)";
            if (!has.Data.IsAvailableForCast)
            {
                string castWhy = bp.Type == AbilityType.Spell ? BotcombatLib.CastWhy(unit) : null;   // PC rerun round 4: say what is in the way
                return "skip: " + unit.CharacterName + " cannot use " + bp.name + " now" + (castWhy != null ? " (" + castWhy + "; 'pick ... caster' passes over such members)" : "");
            }
            string to = w.Length > 4 ? w[4] : (bp.CanTargetEnemies ? "enemy" : "self");
            UnitEntityData on;
            if (to == "self") on = unit;
            else if (to == "enemy")
            {
                on = Nearest(unit, u => !u.Descriptor.State.IsDead && unit.IsEnemy(u), 60f);
                if (on == null) return "skip: no living enemy within 60 m of " + unit.CharacterName;
            }
            else
            {
                on = BotUnitOrSpawned(to);
                if (on == null) return "fail: no party member '" + to + "'" + (to == "spawned" ? " (nothing spawned on this copy, or not in the area)" : "");
            }
            bool enemy = on != unit && unit.IsEnemy(on);
            string aim = Botcombat.Aim(on == unit, enemy, bp.CanTargetSelf, bp.CanTargetEnemies, bp.CanTargetFriends, bp.CanTargetPoint);
            if (aim == null) return "fail: " + bp.name + " cannot be aimed at " + on.CharacterName + " (targets " + BotcombatLib.Targets(bp) + ")";
            TargetWrapper target = aim == "unit" ? new TargetWrapper(on) : new TargetWrapper(on.Position, unit.Orientation);
            unit.Commands.Run(new UnitUseAbility(has.Data, target));
            return "ok: " + unit.CharacterName + " ordered to use " + bp.name + " " + (aim == "unit" ? "on " : "at the ground under ") + on.CharacterName
                + ", " + (on.Position - unit.Position).magnitude.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m away"
                + (session.Mode == SessionMode.Client ? "; sent to the host" : "");
        }

        /// <summary>A party member, or with "spawned" the unit the bot last spawned on this copy (run B, savebuff).</summary>
        UnitEntityData BotUnitOrSpawned(string which)
        {
            if (which != "spawned" && which != "spawned-prev") return BotUnit(which);
            string id = which == "spawned" ? _botspawnLastId : _botspawnPrevId;
            if (id == "") return null;
            UnitEntityData u = FindUnit(id);
            return u != null && u.IsInGame ? u : null;
        }

        /// <summary>buff-give &lt;member|spawned&gt; &lt;buff guid&gt; [off]: puts a buff blueprint on a unit on THIS copy (run it on both), or takes it off.</summary>
        string BotcombatBuffGive(string[] w)
        {
            const string usage = "fail: buff-give <member|spawned> <buff guid> [off]";
            if (w.Length < 3 || w.Length > 4 || (w.Length == 4 && w[3] != "off") || !Botcombat.IsGuid(w[2])) return usage;
            UnitEntityData unit = BotUnitOrSpawned(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'" + (w[1] == "spawned" ? " (nothing spawned on this copy, or not in the area)" : "");
            Kingmaker.UnitLogic.Buffs.Blueprints.BlueprintBuff bp = ResourcesLibrary.TryGetBlueprint<Kingmaker.UnitLogic.Buffs.Blueprints.BlueprintBuff>(w[2].ToLowerInvariant());
            if (bp == null) return "fail: no buff blueprint " + w[2];
            if (w.Length == 4)
            {
                Buff has = unit.Descriptor.Buffs.GetBuff(bp);
                if (has != null) has.Remove();
                return "ok: " + bp.name + (has != null ? " taken from " : " was not on ") + unit.CharacterName + " on this copy";
            }
            if (unit.Descriptor.Buffs.GetBuff(bp) == null) unit.Descriptor.Buffs.AddBuff(bp, unit, (System.TimeSpan?)null);
            return unit.Descriptor.Buffs.GetBuff(bp) != null ? "ok: " + bp.name + " is on " + unit.CharacterName + " on this copy" : "fail: the game did not add " + bp.name + " to " + unit.CharacterName;
        }

        string BotcombatBuffs(string[] w)
        {
            Buffkeep.Args args = Buffkeep.Parse(w);
            if (args == null) return Buffkeep.Usage;
            if (args.Keep) { string refused = Buffkeep.KeepRefused(Session != null && Session.Mode == SessionMode.Client); if (refused != null) return refused; }
            UnitEntityData unit = BotUnitOrSpawned(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'" + (w[1] == "spawned" ? " (nothing spawned on this copy, or not in the area)" : "");
            string why;
            BlueprintAbility bp = BotgiveLib.Spell(w[2], out why);
            if (bp == null) return why;
            var names = new List<string>();
            // A joined copy's buffs are copies of the host's (MatchBuffs / BuffparamsAdd): their context is the target's own,
            // with no SourceAbility. There a buff counts when its blueprint is one the ability applies (round 2, 2026-12-10:
            // timed-buff-clock's "C ability-buffs spawned HoldPerson expect on" failed with HoldPersonBuff copied at once).
            HashSet<BlueprintBuff> applied = Session != null && Session.Mode == SessionMode.Client ? AbilityAppliedBuffs(bp) : null;
            foreach (Buff buff in unit.Descriptor.Buffs.Enumerable)
            {
                if (buff == null || buff.Blueprint == null) continue;
                bool fromIt = buff.Context != null && buff.Context.SourceAbility == bp;
                bool copied = !fromIt && applied != null && applied.Contains(buff.Blueprint) && (buff.Context == null || buff.Context.SourceAbility == null);
                if (!fromIt && !copied) continue;
                // PC rerun 2026-12-15 (roundsave): a cast at caster level 1 ended after one round; "keep" makes the host's permanent (src/Buffkeep.cs)
                bool keptNow = false;
                if (args.Keep && fromIt && !buff.IsPermanent) { buff.MakePermanent(); keptNow = true; }
                names.Add(buff.Blueprint.name + " " + buff.Blueprint.AssetGuid + (copied ? " (the host's, copied)" : "") + " (" + Buffkeep.Left(buff.IsPermanent, buff.IsPermanent ? 0 : buff.TimeLeft.TotalSeconds, keptNow) + ")");
            }
            string text = unit.CharacterName + " has " + names.Count + " buff(s) from " + bp.name + " here" + (names.Count > 0 ? ": " + string.Join(", ", names.ToArray()) : "");
            // Run D: "0 buffs" for Sleep could not be told from a cast that never ran; the state it was asked in goes with the answer.
            text += " [" + (unit.Descriptor.State.IsDead ? "dead" : "alive") + (unit.IsSleeping ? ", asleep" : "") + ", hp " + unit.Descriptor.HPLeft + ", " + (Game.Instance.IsPaused ? "game paused" : "game running") + ", mode " + Game.Instance.CurrentMode + ", " + unit.Descriptor.Buffs.Enumerable.Count() + " buff(s) of all kinds]";
            if (args.Want < 0) return "ok: " + text;
            return (Botcombat.CountOk(names.Count, args.Want) ? "ok: " : "fail: ") + text;
        }

        /// <summary>The buffs an ability's effect applies (ContextActionApplyBuff anywhere in its AbilityEffectRunAction action lists,
        /// nested ones too: ContextActionConditionalSaved.Failed and the like are found by their ActionList fields).</summary>
        static HashSet<BlueprintBuff> AbilityAppliedBuffs(BlueprintAbility bp)
        {
            var found = new HashSet<BlueprintBuff>();
            var seen = new HashSet<object>();
            foreach (var run in bp.GetComponents<Kingmaker.UnitLogic.Abilities.Components.AbilityEffectRunAction>())
                if (run != null) AbilityBuffsWalk(run.Actions, found, seen, 0);
            return found;
        }

        static void AbilityBuffsWalk(Kingmaker.ElementsSystem.ActionList list, HashSet<BlueprintBuff> found, HashSet<object> seen, int depth)
        {
            if (list == null || list.Actions == null || depth > 8) return;
            foreach (Kingmaker.ElementsSystem.GameAction a in list.Actions)
            {
                if (a == null || !seen.Add(a)) continue;
                var apply = a as Kingmaker.UnitLogic.Mechanics.Actions.ContextActionApplyBuff;
                if (apply != null && apply.Buff != null) found.Add(apply.Buff);
                foreach (System.Reflection.FieldInfo f in a.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                    if (f.FieldType == typeof(Kingmaker.ElementsSystem.ActionList)) AbilityBuffsWalk(f.GetValue(a) as Kingmaker.ElementsSystem.ActionList, found, seen, depth + 1);
            }
        }

        string BotcombatPit(string[] w)
        {
            int want;
            if (w.Length != 2 || !int.TryParse(w[1], out want) || want < 0) return "fail: pit-count <n>   (at least n units in a pit here; 0: none)";
            var names = new List<string>();
            foreach (UnitEntityData unit in Game.Instance.State.Units)
                if (unit != null && unit.IsInGame && unit.Get<UnitPartInPit>() != null) names.Add(unit.CharacterName + " " + unit.Get<UnitPartInPit>().State);
            bool ok = Botcombat.CountOk(names.Count, want);
            return (ok ? "ok: " : "fail: wanted " + (want == 0 ? "none" : "at least " + want) + "; ") + names.Count + " in a pit here"
                + (names.Count > 0 ? " (" + string.Join(", ", names.ToArray()) + ")" : "") + (ok || want == 0 ? "" : "; " + PitHere());
        }

        /// <summary>Nightly 2026-12-15 pit: why no unit is in a pit here (src/Pitwhy.cs). Game.State.AreaEffects, AreaEffectEntityData
        /// .IsEnded/.Blueprint/.UnitsInside/.Position (as GameBridge.Arealist.cs), BlueprintScriptableObject.GetComponent&lt;AreaEffectPit&gt;.</summary>
        string PitHere()
        {
            try
            {
                int areas = 0, inside = 0;
                var where = new List<UnityEngine.Vector3>();
                foreach (AreaEffectEntityData area in Game.Instance.State.AreaEffects)
                {
                    if (area == null || area.IsEnded || area.Blueprint == null || area.Blueprint.GetComponent<Kingmaker.UnitLogic.Abilities.Components.AreaEffects.AreaEffectPit>() == null) continue;
                    areas++; where.Add(area.Position);
                    foreach (UnitEntityData u in area.UnitsInside) if (u != null) inside++;
                }
                UnitEntityData spawned = BotUnitOrSpawned("spawned");
                string s = null;
                if (spawned != null)
                {
                    s = spawned.CharacterName + (spawned.Descriptor.State.IsDead ? " dead" : " alive");
                    if (where.Count > 0) s += " " + where.Min(p => (p - spawned.Position).magnitude).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m from the nearest pit";
                }
                return Pitwhy.Line(Game.Instance.IsPaused, Game.Instance.CurrentMode.ToString(), Game.Instance.Player.IsInCombat, areas, inside, s);
            }
            catch (Exception ex) { return "here: could not look (" + ex.GetType().Name + ")"; }
        }

        string BotcombatStealthSet(string[] w, Session session)
        {
            if (w.Length != 3 || (w[2] != "on" && w[2] != "off")) return "fail: stealth-set <member> on|off";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            { string notOwn = SpellcastNotOwn(unit, session); if (notOwn != null) return notOwn; }
            if (StealthSetter == null) return "skip: the stealth button's method was not found in this game version";
            bool on = w[2] == "on";
            if (on && Game.Instance.Player.IsInCombat) return "skip: the party is in combat (the stealth button is off in combat)";
            StealthSetter.Invoke(null, new object[] { unit, on });   // the prefix (OnStealthToggle) sends it as a click would
            return "ok: " + unit.CharacterName + " told to " + (on ? "sneak" : "stop sneaking") + " (the button's own call)" + (session.Mode == SessionMode.Client ? "; sent to the host" : "");
        }

        string BotcombatStealthState(string[] w, Session session)
        {
            var hereIds = new HashSet<string>(StringComparer.Ordinal);
            var known = new HashSet<string>(StringComparer.Ordinal);
            var names = new List<string>();
            foreach (UnitEntityData u in Game.Instance.State.AwakeUnits)
            {
                if (u == null) continue;
                string id = HostId(u);
                known.Add(id);
                if (u.Descriptor.State.IsInStealth) { hereIds.Add(id); names.Add(u.CharacterName); }
            }
            bool client = session.Mode == SessionMode.Client;
            string text = "in stealth here: " + (names.Count == 0 ? "none" : string.Join(", ", names.ToArray())) + "; switch " + (FeatureSwitches.On(FeatureSwitches.StealthHost) ? "on" : "off")
                + (session.Mode == SessionMode.Host ? "; sent " + _stealth.Sent + " list(s)" : "")
                + (client ? "; host's list " + (_stealth.Known ? _stealth.Ids.Count + " unit(s), " + _stealth.Received + " received" : "not received") + ", own rolls skipped " + StealthSkipped : "");
            if (w.Length == 1) return "ok: " + text;
            if (w.Length == 2 && w[1] == "expect-host")
            {
                if (!client) return "fail: expect-host is for a joined copy; " + text;
                if (!_stealth.Known) return "fail: nothing from the host yet; " + text;
                List<string> add, remove;
                HostUnitList.Diff(_stealth.Ids, hereIds, known, out add, out remove);
                return (add.Count == 0 && remove.Count == 0 ? "ok: " : "fail: not the host's (" + add.Count + " to hide, " + remove.Count + " to show); ") + text;
            }
            if (w.Length == 4 && w[1] == "expect" && (w[3] == "on" || w[3] == "off"))
            {
                UnitEntityData unit = BotUnit(w[2]);
                if (unit == null) return "fail: no party member '" + w[2] + "'";
                bool hidden = unit.Descriptor.State.IsInStealth;
                return (hidden == (w[3] == "on") ? "ok: " : "fail: ") + unit.CharacterName + (hidden ? " is" : " is not") + " in stealth here; " + text;
            }
            return "fail: stealth-state [expect-host | expect <member> on|off]";
        }

        // In a nested class: its lambdas over blueprint types must not become delegate caches of GameBridge itself (tools/coretypes).
        static class BotcombatLib
        {
            /// <summary>Why the unit cannot be counted on to cast a spell (src/Castready.cs), or null. [IL 2.1.7b]
            /// AbilityData.IsAvailableForCast reads UnitState.SpellCastingForbidden for spells and UnitBody.IsPolymorphed;
            /// StandartRageBuff carries ForbidSpellCasting (blueprint dump).</summary>
            internal static string CastWhy(UnitEntityData unit)
            {
                Func<BlueprintBuff, bool> forbids = b => b != null && b.ComponentsArray != null && b.ComponentsArray.OfType<Kingmaker.UnitLogic.FactLogic.ForbidSpellCasting>().Any();
                List<string> buffs = unit.Descriptor.Buffs.Enumerable.Where(b => b != null && forbids(b.Blueprint)).Select(b => b.Blueprint.name).Distinct().ToList();
                List<string> toggles = unit.Descriptor.ActivatableAbilities.Enumerable
                    .Where(t => t != null && t.Blueprint != null && forbids(t.Blueprint.Buff)).Select(t => t.Blueprint.name + (t.IsOn ? " on" : " off")).Distinct().ToList();
                return Castready.Why((bool)unit.Descriptor.State.SpellCastingForbidden, unit.Descriptor.Body.IsPolymorphed, buffs, toggles);
            }

            /// <summary>The unit blueprints whose AddFacts hold the fact with this guid (lower case).</summary>
            internal static List<BlueprintUnit> Carriers(string factGuid)
            {
                var found = new List<BlueprintUnit>();
                foreach (BlueprintUnit bp in ResourcesLibrary.GetBlueprints<BlueprintUnit>())
                {
                    if (bp == null || bp.name == null || bp.AddFacts == null) continue;
                    foreach (BlueprintUnitFact f in bp.AddFacts)
                        if (f != null && string.Equals(f.AssetGuid, factGuid, StringComparison.OrdinalIgnoreCase)) { found.Add(bp); break; }
                }
                return found;
            }

            internal static List<Botcombat.Unit> Rows(List<BlueprintUnit> units)
            {
                return units.Select(b => new Botcombat.Unit { Name = b.name, Guid = b.AssetGuid, CR = b.CR, Poor = BotspawnLib.Unsuitable(b) }).ToList();
            }

            internal static string Describe(List<BlueprintUnit> units, int most)
            {
                return string.Join(", ", units.OrderBy(b => b.CR).ThenBy(b => b.name, StringComparer.Ordinal).Take(most).Select(b => b.name + " cr" + b.CR + (BotspawnLib.Unsuitable(b) != null ? " (poor)" : "")).ToArray())
                    + (units.Count > most ? ", ..." : "");
            }

            internal static string Targets(BlueprintAbility bp)
            {
                var t = new List<string>();
                if (bp.CanTargetSelf) t.Add("self");
                if (bp.CanTargetEnemies) t.Add("enemies");
                if (bp.CanTargetFriends) t.Add("friends");
                if (bp.CanTargetPoint) t.Add("point");
                return t.Count == 0 ? "nothing" : string.Join("/", t.ToArray());
            }
        }
#else
        string BotcombatAction(string[] w, Session session) { return null; }
#endif
    }
}
