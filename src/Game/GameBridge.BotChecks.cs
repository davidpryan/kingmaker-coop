using System;
using System.Collections.Generic;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Designers.EventConditionActionSystem.Actions;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using UnityEngine;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: test-bot words for rolls and conditions each copy evaluates on its own (risk rows "automatic
    // skill check whose failure kills a unit", walkthrough-middle item 15, and S8 "conditions on what this copy sees").
    // Test bot only: nothing here runs for players, installs a hook or sends a message. No new rule: the checks below go
    // through the existing parts ("scriptrolls" for the check, the map-object sync for perception), and these words only
    // make the situation and report each copy's side of it.
    //
    //   autocheck-kill <stat> <dc> <member>   runs a RollPartySkillCheck made here, named "coopbot-autocheck-<stat>-<dc>",
    //                                         outside a conversation, whose OnFailure is the game's Kill action on the
    //                                         member's summon (made before with summon-make): the shape of an automatic
    //                                         check "whose failure costs a companion's life". Both copies, host first.
    //                                         Answers "ok: failed|passed; summon dead|alive; ..." (expect-same ok: 4).
    //   autocheck-ready <stat> <dc>           a joined copy: ok when the host's result for its next run is here (retry).
    //   spot-hidden [metres]                  host: the nearest map object with a Perception check that is not found yet
    //                                         is found the way PartyPerceptionController.RollPerception does on a pass
    //                                         (IsPerceptionCheckPassed = true, then IPerceptionHandler.OnEntityNoticed on
    //                                         the event bus: the event PerceptionTrigger reacts to).
    //   spot-count [n]                        either copy: the map objects this copy's event bus announced as noticed
    //                                         since this copy's first spot-* word, with how often; fails below n.
    //                                         Answers "ok: noticed <k>: <name> x<times>, ..." (expect-same noticed 3).
    //   sees <viewer> <target>                either copy: UnitGroupMemory.Find(target).Visible of the viewer's group, the
    //                                         value CheckUnitSeeUnit returns. A unit is a party member (name or index) or
    //                                         "summon:<member>". Answers "ok: visible yes|no; ..." (expect-same visible).
    //
    // Game members used, checked in the 2.1.7b Assembly-CSharp with Cecil (none of this has run in the game):
    // RollPartySkillCheck (Stat, DC, OnSuccess, OnFailure; RunAction, as "script-check" uses it); Kill (public fields
    // target, Killer, Critical, DisableBattleLog, RemoveExp; RunAction: GameHelper.KillUnit(target.GetValue(), killer,
    // Critical)); Evaluator<T>.GetValue() and Element.GetCaption() (public abstract; the compiler asked for both); ActionList.Actions;
    // StaticEntityData.IsPerceptionCheckPassed (public get/set); EntityViewBase.PerceptionCheckComponent (public get) and
    // PerceptionCheckComponent.DC; IPerceptionHandler.OnEntityNoticed(StaticEntityData, UnitEntityData) (its only
    // member; raised only by PartyPerceptionController.RollPerception and SpotMapObject.RunAction, and by this mod's
    // ApplyObject on a joined copy); EventBus.Subscribe(object) / RaiseEvent<T>(Action<T>) (public static);
    // UnitEntityData.Memory, UnitGroupMemory.Find(UnitEntityData), UnitGroupMemory.UnitInfo.Visible (public field).
    // Guessed: that the game accepts an evaluator class from a mod made with ScriptableObject.CreateInstance (mods for
    // this game commonly do the same with their own elements and components).
    public partial class GameBridge
    {
#if !COOP_STUBS
        /// <summary>The unit the bot's Kill action is aimed at (a test-bot element, never in a blueprint).</summary>
        sealed class BotChecksUnit : UnitEvaluator
        {
            public UnitEntityData Unit;
            public override UnitEntityData GetValue() { return Unit; }
            public override string GetCaption() { return "coop bot: the bot's summon"; }
        }

        /// <summary>Counts IPerceptionHandler.OnEntityNoticed on this copy, by map object (test bot only).</summary>
        sealed class BotChecksNoticed : IPerceptionHandler
        {
            public readonly Dictionary<string, int> Times = new Dictionary<string, int>();
            public readonly List<string> Order = new List<string>();
            public void OnEntityNoticed(StaticEntityData entity, UnitEntityData spotter)
            {
                var d = entity as MapObjectEntityData;
                string name = d != null && d.View != null ? d.View.name : (entity != null ? entity.UniqueId : "?");
                int n;
                Times.TryGetValue(name, out n);
                if (n == 0) Order.Add(name);
                Times[name] = n + 1;
            }
        }

        object _botChecksNoticed;   // BotChecksNoticed (object: no feature type in a GameBridge field)

        string BotChecksAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            switch (w[0])
            {
                case "autocheck-kill": return BotChecksKill(w, session);
                case "autocheck-ready": return BotChecksReady(w);
                case "spot-hidden": return BotChecksSpot(w, session);
                case "spot-count": return BotChecksCount(w);
                case "sees": return BotChecksSees(w);
                default: return null;
            }
        }

        static string BotChecksName(string stat, string dc) { return "coopbot-autocheck-" + stat + "-" + dc; }

        string BotChecksReady(string[] w)
        {
            if (w.Length < 3) return "fail: autocheck-ready <stat> <dc>";
            if (ScriptRole != "client") return "ok: not a joined copy; nothing to wait for";
            if (!ScriptRollOn) return "ok: 'scriptrolls' is off here; nothing to wait for";
            // PC run q886 (2026-12-09): the plain Key found "0 host result(s)" while the check then used the host's result: a run
            // outside an area's round is keyed with the area's name (ScriptSiteFor: Scriptroll.KeyIn), as "script-ready" asks.
            string key = Scriptroll.KeyIn(BotChecksName(w[1], w[2]), Scriptroll.Party, InGame ? AreaId : null);
            int ready = Session.DecideStore.ReadyFor(Decisions.Script, key);
            return (ready >= 1 ? "ok: " : "fail: ") + ready + " host result(s) here for the next run of " + key;
        }

        string BotChecksKill(string[] w, Session session)
        {
            if (!InGame) return "fail: not in a game";
            if (InDialogMode) return "skip: in a conversation (checks there use the host's results through dialog.check)";
            Kingmaker.EntitySystem.Stats.StatType stat; int dc;
            if (w.Length < 4 || !Enum.IsDefined(typeof(Kingmaker.EntitySystem.Stats.StatType), w[1]) || !int.TryParse(w[2], out dc))
                return "fail: autocheck-kill <stat, e.g. SkillMobility> <dc> <member whose summon the failure kills>";
            stat = (Kingmaker.EntitySystem.Stats.StatType)Enum.Parse(typeof(Kingmaker.EntitySystem.Stats.StatType), w[1]);
            UnitEntityData member = BotUnit(w[3]);
            if (member == null) return "fail: no party member '" + w[3] + "'";
            UnitEntityData summon = BotsummonFindAny(member) ?? BotsummonFindAny(member, true);   // a living one first (an earlier step's dead summon may still be listed)
            if (summon == null) return "fail: " + member.CharacterName + " has no summon on this copy (summon-make first)";
            bool deadBefore = summon.Descriptor.State.IsDead || !summon.IsInGame;
            var check = ScriptableObject.CreateInstance<RollPartySkillCheck>();
            check.name = BotChecksName(w[1], w[2]);
            check.Stat = stat; check.DC = dc;
            check.OnSuccess = new ActionList { Actions = new GameAction[0] };
            if (deadBefore) check.OnFailure = new ActionList { Actions = new GameAction[0] };   // the host's death came first: the branch has nothing left to kill
            else
            {
                var target = ScriptableObject.CreateInstance<BotChecksUnit>();
                target.name = "coopbot-autocheck-target";
                target.Unit = summon;
                var kill = ScriptableObject.CreateInstance<Kill>();
                kill.name = "coopbot-autocheck-kill";
                kill.target = target;
                check.OnFailure = new ActionList { Actions = new GameAction[] { kill } };
            }
            int passed0 = _scriptPassed, checked0 = _scriptChecked, own0 = ScriptOwnCount;
            check.RunAction();
            // PC run q886: the Kill action (GameHelper.KillUnit) only sets ForceKill; the game's life controller applies the
            // death on its next tick, so the host answered "summon alive" for a summon that died a frame later. Marked counts.
            bool deadAfter = summon.Descriptor.State.IsDead || !summon.IsInGame || summon.Descriptor.State.ForceKill;
            if (_scriptChecked == checked0) return "fail: the check's result was not noted (no session?)";
            bool passed = _scriptPassed > passed0;
            return "ok: " + (passed ? "passed" : "failed") + "; summon " + (deadAfter ? "dead" : "alive") + "; " + summon.CharacterName
                + (deadBefore ? " was dead before the check here (the host's death came first)" : "")
                + "; switch " + (ScriptRollOn ? "on" : "off") + ScriptOwnNote(own0, 1);
        }

        BotChecksNoticed BotChecksListener()
        {
            var l = _botChecksNoticed as BotChecksNoticed;
            if (l != null) return l;
            l = new BotChecksNoticed();
            EventBus.Subscribe(l);
            _botChecksNoticed = l;
            return l;
        }

        string BotChecksSpot(string[] w, Session session)
        {
            if (!InGame) return "fail: not in a game";
            BotChecksListener();
            if (session != null && session.Mode == SessionMode.Client) return "fail: only the host finds hidden objects (a joined copy rolls no perception of its own)";
            float within = 40f;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (w.Length > 1 && !float.TryParse(w[1], System.Globalization.NumberStyles.Float, inv, out within)) return "fail: spot-hidden [metres]";
            UnitEntityData me = Game.Instance.Player.MainCharacter.Value;
            if (me == null) return "fail: no main character";
            MapObjectEntityData best = null;
            float bestDistance = within;
            foreach (MapObjectEntityData d in Game.Instance.State.MapObjects)
            {
                if (d == null || !d.IsInGame || d.View == null || d.View.PerceptionCheckComponent == null || d.IsPerceptionCheckPassed) continue;
                float distance = (d.View.transform.position - me.Position).magnitude;
                if (distance <= bestDistance) { best = d; bestDistance = distance; }
            }
            if (best == null) return "skip: no hidden map object (Perception check, not found yet) within " + within.ToString("0", inv) + " m";
            best.IsPerceptionCheckPassed = true;
            MapObjectEntityData found = best;
            EventBus.RaiseEvent<IPerceptionHandler>(h => h.OnEntityNoticed(found, me));
            string id = found.UniqueId ?? "";
            return "ok: found " + found.View.name + " (DC " + found.View.PerceptionCheckComponent.DC + ", " + bestDistance.ToString("0.0", inv) + " m, id " + (id.Length > 8 ? id.Substring(id.Length - 8) : id) + ")";
        }

        string BotChecksCount(string[] w)
        {
            BotChecksNoticed l = BotChecksListener();
            int need = 0;
            if (w.Length > 1 && (!int.TryParse(w[1], out need) || need < 0)) return "fail: spot-count [n]";
            var parts = new List<string>();
            foreach (string name in l.Order) parts.Add(name + " x" + l.Times[name]);
            string text = "noticed " + l.Order.Count + (parts.Count > 0 ? ": " + string.Join(", ", parts.ToArray()) : "");
            return (l.Order.Count >= need ? "ok: " : "fail: ") + text;
        }

        UnitEntityData BotChecksUnitOf(string which)
        {
            if (which != null && which.StartsWith("summon:", StringComparison.Ordinal))
            {
                UnitEntityData member = BotUnit(which.Substring(7));
                return member != null ? BotsummonFindAny(member) : null;
            }
            return BotUnit(which);
        }

        string BotChecksSees(string[] w)
        {
            if (!InGame) return "fail: not in a game";
            if (w.Length < 3) return "fail: sees <viewer> <target> (a party member's name or index, or summon:<member>)";
            UnitEntityData viewer = BotChecksUnitOf(w[1]), target = BotChecksUnitOf(w[2]);
            if (viewer == null || target == null) return "fail: no unit '" + (viewer == null ? w[1] : w[2]) + "' on this copy";
            var info = viewer.Memory != null ? viewer.Memory.Find(target) : null;
            return "ok: visible " + (info != null && info.Visible ? "yes" : "no") + "; " + viewer.CharacterName + " -> " + target.CharacterName + (info == null ? " (not in the viewer's memory)" : "");
        }
#else
        string BotChecksAction(string[] w, Session session) { return null; }
#endif
    }
}
