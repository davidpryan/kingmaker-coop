using System;
using System.Collections.Generic;
using Kingmaker.EntitySystem.Entities;
#if !COOP_STUBS
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Facts;
using Kingmaker.Designers.EventConditionActionSystem.Events;
using Kingmaker.ElementsSystem;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.View.MapObjects;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "healthtrig" part (issue #386, switch "healthtrig", opt-in, joined copy). Checked in the
    // 2.1.7b IL:
    // - IDamageHandler.HandleDamageDealt(RuleDealDamage) is raised only in RuleDealDamage.<OnTrigger>b__83_0, inside
    //   OnTrigger, which OutcomePrefix skips on a joined copy whose host decides outcomes.
    // - public void UnitHealthTrigger / EvaluatedUnitHealthTrigger / DamageTypeTrigger.HandleDamageDealt(RuleDealDamage
    //   dealDamage) test the target and the damage, then call this.Actions.Run() (public ActionList Actions); no once-only
    //   state of their own. public void DamageToMapObjectTrigger.Trigger(RuleDealDamage dealDamage) tests the damage type
    //   and calls Actions.Run(); its only caller is InvisibleKittenComponent.HandleDamageDealt (a MapObjectComponent and
    //   IDamageHandler), through MapObject.FactHolder.Fact.CallComponents<DamageToMapObjectTrigger>, which sets no context.
    // - The three unit triggers are GameLogicComponents (Fact, CreateContextData() = new FactData(Fact),
    //   GetSubscribingUnit()); SubscriptionManager.RaiseEvent wraps each IContextDataProvider subscriber's call in
    //   using (CreateContextData()). Fact.Components is a List<GameLogicComponent>, Fact.Blueprint a BlueprintFact.
    // Host (always, while hosting; no game change): a prefix on each handler notes the component and its Actions, a
    // prefix on ActionList.Run sees that very list start and decides it on the host decision channel (domain "trigger",
    // #433 step 6; "trigger.fired" before), the postfix forgets it.
    // Joined copy (HealthtrigDrain, every frame): each firing taken from the channel once, in order; with the switch on and
    // the host deciding outcomes, the same component is found among this copy's
    // IDamageHandler subscribers and its Actions run once, in the component's own context, as the game would have.
    // Not under ApplyingRemote: the list's orders for units that are not the party's are the host's to relay, as for
    // every other trigger that runs here. With the switch off, each firing is logged once per component.
    // Why not raise HandleDamageDealt here from the host's damage: the triggers would test this copy's hit points, which
    // the snapshot sets apart from any hit (a threshold crossed between two snapshots never fires, or fires on another
    // hit), DamageTypeTrigger would fire per relayed hit, and every other IDamageHandler (combat texts, sounds) would get
    // hits it never had. The host already decided; this copy runs exactly the lists the host ran.
    public partial class GameBridge
    {
        // object-typed: GameLogicComponent and ActionList are not core game types (tools/coretypes)
        static object _healthtrigComp, _healthtrigList, _healthtrigTarget;
        int _healthtrigSent, _healthtrigReceived, _healthtrigRan, _healthtrigNotFound, _healthtrigNotRun, _healthtrigFailed;
        string _healthtrigLast = "none";

        static bool HealthtrigOn { get { return FeatureSwitches.On(FeatureSwitches.HealthTrig); } }

#if !COOP_STUBS
        static ActionList HealthtrigActionsOf(GameLogicComponent c, out string kind)
        {
            kind = null;
            UnitHealthTrigger u = c as UnitHealthTrigger;
            if (u != null) { kind = Healthtrig.Unit; return u.Actions; }
            EvaluatedUnitHealthTrigger e = c as EvaluatedUnitHealthTrigger;
            if (e != null) { kind = Healthtrig.EvaluatedUnit; return e.Actions; }
            DamageTypeTrigger d = c as DamageTypeTrigger;
            if (d != null) { kind = Healthtrig.DamageType; return d.Actions; }
            DamageToMapObjectTrigger m = c as DamageToMapObjectTrigger;
            if (m != null) { kind = Healthtrig.MapObject; return m.Actions; }
            return null;
        }

        /// <summary>Hook, prefix on the four handlers: the host notes which list may run now.</summary>
        public static void HealthtrigBefore(GameLogicComponent comp, RuleDealDamage rule)
        {
            _healthtrigComp = null; _healthtrigList = null; _healthtrigTarget = null;
            GameBridge bridge = Main.Bridge;
            Session session = bridge != null ? bridge.Session : null;
            if (comp == null || session == null || session.Mode != SessionMode.Host) return;
            string kind;
            ActionList list = HealthtrigActionsOf(comp, out kind);
            if (list == null) return;
            _healthtrigComp = comp; _healthtrigList = list; _healthtrigTarget = rule != null ? rule.Target : null;
        }

        /// <summary>Hook, postfix on the four handlers.</summary>
        public static void HealthtrigAfter() { _healthtrigComp = null; _healthtrigList = null; _healthtrigTarget = null; }

        /// <summary>Hook, prefix on ActionList.Run: the noted list starts, so the host's trigger fired.</summary>
        public static void HealthtrigListRuns(ActionList list)
        {
            if (_healthtrigList == null || !ReferenceEquals(list, _healthtrigList)) return;
            GameLogicComponent comp = _healthtrigComp as GameLogicComponent;
            UnitEntityData target = _healthtrigTarget as UnitEntityData;
            _healthtrigList = null;   // once per handler call; nested lists are other lists
            GameBridge bridge = Main.Bridge;
            if (bridge != null && comp != null) bridge.HealthtrigFired(comp, target);
        }

        void HealthtrigFired(GameLogicComponent comp, UnitEntityData target)
        {
            try
            {
                Session session = Session;
                Fact fact = comp.Fact;
                if (session == null || session.Mode != SessionMode.Host || fact == null || fact.Blueprint == null) return;
                string kind;
                HealthtrigActionsOf(comp, out kind);
                UnitEntityData owner = comp.GetSubscribingUnit();
                var f = new Healthtrig.Fired
                {
                    Kind = kind, FactGuid = fact.Blueprint.AssetGuid, FactName = fact.Blueprint.name, Index = fact.Components.IndexOf(comp),
                    ComponentName = comp.name, OwnerId = owner != null ? owner.UniqueId : null, TargetId = target != null ? target.UniqueId : null,
                };
                if (f.Index < 0 || string.IsNullOrEmpty(f.FactGuid)) { Once("healthtrig-noidx", "Co-op: health trigger: a " + Healthtrig.ClassOf(kind) + " ran on the host but could not be named for the others"); return; }
                session.DecideHost.Decide(Decisions.Trigger, Healthtrig.Subject(f), Healthtrig.Value(f), UnityEngine.Time.realtimeSinceStartup);   // #433 step 6
                _healthtrigSent++;
                _healthtrigLast = "sent " + Healthtrig.Describe(f);
                Once("healthtrig-sent|" + Healthtrig.Key(f), "Co-op: health trigger: " + Healthtrig.Describe(f) + " ran on the host (damage to " + (target != null ? target.CharacterName : "?") + "); sent to the others");
            }
            catch (Exception ex) { Once("healthtrig-send", "Co-op: health trigger: a firing was not sent: " + ex.Message); }
        }

        /// <summary>"trigger.fired" was the topic before #433 step 6: a host of another build sends it; ignored (firings come on "host.decide").</summary>
        bool HealthtrigMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "trigger.fired") return false;   // Healthtrig.Topic
            Once("healthtrig-old", "Co-op: health trigger: the host sends firings the old way (\"trigger.fired\", another build); ignored");
            return true;
        }

        /// <summary>
        /// Joined copy, every frame (#433 step 6): each firing the host decided on the channel, in order, once. A firing from
        /// before this copy's last load is dropped by the store (stale epoch), a duplicate too, and one from after a save
        /// this copy is about to load waits for that load.
        /// </summary>
        readonly List<string> _healthtrigReady = new List<string>();

        void HealthtrigDrain()
        {
            Session session = Session;
            if (session == null || session.Mode != SessionMode.Client) return;
            if (!InGame || session.AreaMismatch) return;   // n-edge E4: not used up while loading or still in another area
            List<string> ready = session.DecideStore.ReadySubjects(Decisions.Trigger, _healthtrigReady);   // stage 3: no list per frame
            if (ready.Count == 0) return;
            ready = new List<string>(ready);   // the loop below may run game code that reaches the store again
            double now = UnityEngine.Time.realtimeSinceStartup;
            foreach (string subject in ready)
            {
                DecisionAnswer a = session.DecideStore.Ask(Decisions.Trigger, subject, false, 0, now);
                if (a.Verdict != DecisionVerdict.Use) continue;   // the host could not send it (skip), or this copy is unsynced: nothing to run
                Healthtrig.Fired f;
                if (!Healthtrig.FromDecision(subject, a.Value, out f)) { Once("healthtrig-bad", "Co-op: health trigger: a firing from the host could not be read; ignored"); continue; }
                HealthtrigRun(f);
            }
        }

        void HealthtrigRun(Healthtrig.Fired f)
        {
            if (Healthtrig.IsItem(f.Kind)) { ItemtrigRun(f); return; }   // game data scan row 11 (GameBridge.Itemtrig.cs)
            _healthtrigReceived++;
            string key = Healthtrig.Key(f);
            if (!Main.HostDecidesOutcomes) { _healthtrigLast = "not run (this copy deals its own damage): " + Healthtrig.Describe(f); return; }   // its own handlers fire here
            if (!HealthtrigOn)
            {
                _healthtrigNotRun++;
                _healthtrigLast = "not run (switch off): " + Healthtrig.Describe(f);
                Once("healthtrig-off|" + key, "Co-op: health trigger: " + Healthtrig.Describe(f) + " ran on the host; this copy does not run it ('healthtrig' is off): what it spawns, plays or hides is missing here");
                return;
            }
            if (!InGame) { _healthtrigNotFound++; _healthtrigLast = "not found (not in a game): " + Healthtrig.Describe(f); return; }
            try
            {
                var finder = new HealthtrigFinder { Bridge = this, Want = f };
                EventBus.RaiseEvent<IDamageHandler>(new Action<IDamageHandler>(finder.Look));
                if (finder.List == null)
                {
                    _healthtrigNotFound++;
                    _healthtrigLast = "not found: " + Healthtrig.Describe(f);
                    Once("healthtrig-missing|" + key, "Co-op: health trigger: " + Healthtrig.Describe(f) + " ran on the host, but this copy has no such trigger listening (another area, or the fact is not active here); not run");
                    return;
                }
                if (finder.Context != null) { using (finder.Context.CreateContextData()) finder.List.Run(); }
                else finder.List.Run();   // DamageToMapObjectTrigger: CallComponents sets no context on the host either
                _healthtrigRan++;
                _healthtrigLast = "ran: " + Healthtrig.Describe(f);
                Once("healthtrig-ran|" + key, "Co-op: health trigger: " + Healthtrig.Describe(f) + " ran on the host; its actions were run here too");
            }
            catch (Exception ex)
            {
                _healthtrigFailed++;
                _healthtrigLast = "failed: " + Healthtrig.Describe(f);
                Once("healthtrig-fail|" + key, "Co-op: health trigger: running " + Healthtrig.Describe(f) + " here failed: " + ex.Message);
            }
        }

        /// <summary>Looks through this copy's IDamageHandler subscribers for the host's component (a class of its own, so
        /// the delegate's game type stays out of GameBridge's fields).</summary>
        sealed class HealthtrigFinder
        {
            public GameBridge Bridge;
            public Healthtrig.Fired Want;
            public ActionList List;
            public GameLogicComponent Context;

            public void Look(IDamageHandler h)
            {
                if (List != null || h == null) return;
                try
                {
                    InvisibleKittenComponent kitten = h as InvisibleKittenComponent;
                    if (kitten != null)
                    {
                        if (Want.Kind != Healthtrig.MapObject || kitten.MapObject == null || kitten.MapObject.FactHolder == null) return;
                        Fact fact = kitten.MapObject.FactHolder.Fact;
                        if (fact == null || fact.Blueprint == null) return;
                        List<GameLogicComponent> all = fact.Components;
                        for (int i = 0; i < all.Count; i++)
                        {
                            DamageToMapObjectTrigger t = all[i] as DamageToMapObjectTrigger;
                            if (t == null || !Healthtrig.Matches(Want, Healthtrig.MapObject, fact.Blueprint.AssetGuid, i, t.name, null)) continue;
                            List = t.Actions;   // no context: the host's CallComponents sets none
                            return;
                        }
                        return;
                    }
                    GameLogicComponent c = h as GameLogicComponent;
                    if (c == null || c.Fact == null || c.Fact.Blueprint == null) return;
                    string kind;
                    ActionList list = HealthtrigActionsOf(c, out kind);
                    if (list == null || kind != Want.Kind) return;
                    UnitEntityData owner = c.GetSubscribingUnit();
                    if (!Healthtrig.Matches(Want, kind, c.Fact.Blueprint.AssetGuid, c.Fact.Components.IndexOf(c), c.name, owner != null ? Bridge.HostId(owner) : null)) return;
                    List = list; Context = c;
                }
                catch (Exception) { }   // one odd subscriber does not stop the search
            }
        }

        /// <summary>Test bot: "healthtrig-state" (the switch, the counters and the last firing seen on this copy).</summary>
        string HealthtrigBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "healthtrig-state") return null;
            if (w.Length > 1)
            {
                // "healthtrig-state <sent|received|ran|notfound|failed> [n]": fails unless that counter is at least n (default 1)
                int least = 1, have = w[1] == "sent" ? _healthtrigSent : w[1] == "received" ? _healthtrigReceived : w[1] == "ran" ? _healthtrigRan : w[1] == "notfound" ? _healthtrigNotFound : w[1] == "failed" ? _healthtrigFailed : -1;
                if (have < 0 || (w.Length > 2 && !int.TryParse(w[2], out least))) return "fail: healthtrig-state [sent|received|ran|notfound|failed [n]]";
                return (have >= least ? "ok: " : "fail: wanted " + w[1] + " at least " + least + ", it is " + have + "; ") + "sent " + _healthtrigSent + ", received " + _healthtrigReceived + ", ran " + _healthtrigRan + ", not found " + _healthtrigNotFound + ", failed " + _healthtrigFailed + "; last: " + _healthtrigLast;
            }
            return "ok: switch " + (HealthtrigOn ? "on" : "off") + ", sent " + _healthtrigSent + ", received " + _healthtrigReceived + ", ran " + _healthtrigRan
                + ", not found " + _healthtrigNotFound + ", not run (off) " + _healthtrigNotRun + ", failed " + _healthtrigFailed + "; last: " + _healthtrigLast;
        }
#else
        bool HealthtrigMessage(string topic, Dictionary<string, string> v, int fromPlayer) { return topic == "trigger.fired"; }
        void HealthtrigDrain() { }
        string HealthtrigBotAction(string[] w, Session session) { return null; }
#endif
    }
}
