using System;
using System.Collections.Generic;
using UnityEngine;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.UnitLogic.Commands;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "fizzle" part (issue #324 item 3; switch "fizzlehost", opt-in, both copies). The rule, the
    // message and why are in the game-free src/Fizzle.cs.
    //
    // Host: a listener on the game's event bus (IGlobalRulebookHandler<RuleCheckConcentration>.OnEventDidTrigger, no
    // Harmony hook; subscribed while somebody is joined and the switch is on) sends "cast.fizzle" for each failed check
    // and queues a concentration line for the joined players' combat log (the "clog" batch, while "clog" is on).
    // Joined copy: two prefixes in Main.cs skip UnitUseAbility.MakeConcentrationCheck(RuleDealDamage) and
    // MakeConcentrationCheckIfCastingIsDifficult() (FizzleAllowOwnCheck); a message from the host sets the failed mark
    // on the caster's running cast of that spell (now, or within Fizzle.KeepSeconds, looked at every frame while a
    // message waits), and the game's own FailIfConcentrationCheckFailed loses the spell on its next tick, with its
    // interrupt effect.
    //
    // Game members used (2.1.7b member lists and IL; nothing here has run in the game): RuleCheckConcentration public
    // Spell (AbilityData), DC, Concentration, ResultRoll (= d20 + Concentration), Success (ResultRoll >= DC), Initiator;
    // UnitEntityData.Commands.Standard (public get); UnitCommand.IsRunning (public get); UnitUseAbility.Spell (public
    // field), ConcentrationCheckFailed (public get, private set: set through its property's setter by reflection,
    // owner "fizzlehost"); UnitUseAbility.OnTick calls FailIfConcentrationCheckFailed (IL), which shows
    // SpawnInterruptFx, ends the order (ForceFinish Fail) and spends the spell.
    // GUESSED: that a cast's order runs on a joined copy until the host's message comes (true for player 2's own
    // casts, which start there first; for the host's units their order arrives before the message on the same
    // reliable channel, but the cast may already be over when the message comes: counted as late).
    public partial class GameBridge
    {
        readonly Fizzle _fizzle = new Fizzle();
        int _fizzleSent;
        /// <summary>Joined copy: own concentration checks skipped (counted by the prefixes).</summary>
        static int _fizzleSkipped;

        static bool FizzleOn { get { return FeatureSwitches.On(FeatureSwitches.FizzleHost); } }

        /// <summary>Prefix (Main.cs) on both of UnitUseAbility's checks: false skips this copy's own roll.</summary>
        public static bool FizzleAllowOwnCheck()
        {
            if (!Fizzle.SkipOwnCheck(FizzleOn, Main.HostDecidesOutcomes)) return true;
            _fizzleSkipped++;
            return false;
        }

#if !COOP_STUBS
        sealed class FizzleWatcher : Kingmaker.PubSubSystem.IGlobalRulebookHandler<RuleCheckConcentration>
        {
            public GameBridge Bridge;
            public void OnEventAboutToTrigger(RuleCheckConcentration evt) { }
            public void OnEventDidTrigger(RuleCheckConcentration evt)
            {
                try { Bridge.FizzleHostCheck(evt); }
                catch (Exception ex) { Bridge.Once("fizzle-host", "Co-op: a concentration check could not be sent to the joined players: " + ex.Message); }
            }
        }
        FizzleWatcher _fizzleWatcher;
        bool _fizzleSubscribed;
        static System.Reflection.MethodInfo _fizzleSetter;
        static bool _fizzleLooked;

        static bool FizzleLookup()
        {
            if (!_fizzleLooked)
            {
                _fizzleLooked = true;
                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                System.Reflection.PropertyInfo p = typeof(UnitUseAbility).GetProperty("ConcentrationCheckFailed", flags);
                _fizzleSetter = p != null ? p.GetSetMethod(true) : null;
            }
            return _fizzleSetter != null;
        }

        bool FizzleHostActive
        {
            get
            {
                Session session = Session;
                return session != null && session.Mode == SessionMode.Host && session.PlayerCount > 1 && FizzleOn;
            }
        }

        /// <summary>Every frame: the host listens while somebody is joined; a joined copy looks at waiting messages.</summary>
        void FizzleTick(Session session)
        {
            bool want = FizzleHostActive;
            if (want != _fizzleSubscribed)
            {
                _fizzleSubscribed = want;
                try
                {
                    if (want) { if (_fizzleWatcher == null) _fizzleWatcher = new FizzleWatcher { Bridge = this }; Kingmaker.PubSubSystem.EventBus.Subscribe(_fizzleWatcher); }
                    else if (_fizzleWatcher != null) Kingmaker.PubSubSystem.EventBus.Unsubscribe(_fizzleWatcher);
                }
                catch (Exception ex) { Once("fizzle-subscribe", "Co-op: cannot listen to concentration checks (" + ex.Message + "); a spell lost on the host still goes off on the joined copies"); }
            }
            if (session == null || session.Mode != SessionMode.Client || _fizzle.Waiting == 0 || !InGame) return;
            double now = Time.realtimeSinceStartup;
            foreach (string hostId in _fizzle.WaitingUnits(now))
            {
                UnitUseAbility cast = FizzleRunningCast(hostId);
                if (cast != null && _fizzle.Take(hostId, cast.Spell.Blueprint.AssetGuid, now)) FizzleMark(cast, "waited");
            }
        }

        void FizzleHostCheck(RuleCheckConcentration evt)
        {
            if (evt == null || evt.Initiator == null || evt.Spell == null || evt.Spell.Blueprint == null || !InGame) return;
            Session session = Session;
            if (session == null || !FizzleOn || session.Mode != SessionMode.Host) return;
            if (ClogHostActive)
                ClogAdd(new ClogEntry { Kind = Clog.Concentration, From = ClogId(evt.Initiator), Roll = evt.ResultRoll - evt.Concentration, Bonus = evt.Concentration,
                    Against = evt.DC, Result = evt.Success ? "pass" : "fail", Stat = evt.Spell.Blueprint.name });
            if (!evt.Success) CastwaitHostLost(evt.Initiator, evt.Spell.Blueprint.AssetGuid);   // switch "castwait"
            if (!Fizzle.HostSends(FizzleOn, true, session.PlayerCount, evt.Success)) return;
            session.SendGame("cast.fizzle", Fizzle.Encode(HostId(evt.Initiator), evt.Spell.Blueprint.AssetGuid));
            if (_fizzleSent++ == 0) Log("Co-op: spells lost to a failed concentration check are told to the joined players (first: " + evt.Initiator.CharacterName + ", " + evt.Spell.Blueprint.name + ")");
        }

        /// <summary>The unit's running cast (with a spell), or null.</summary>
        UnitUseAbility FizzleRunningCast(string hostId)
        {
            UnitEntityData unit = FindUnit(hostId);
            UnitUseAbility cast = unit != null && unit.Commands != null ? unit.Commands.Standard as UnitUseAbility : null;
            return cast != null && cast.IsRunning && cast.Spell != null && cast.Spell.Blueprint != null ? cast : null;
        }

        void FizzleMark(UnitUseAbility cast, string how)
        {
            if (cast.ConcentrationCheckFailed) return;
            if (!FizzleLookup()) { Once("fizzle-lookup", "Co-op: a cast's concentration mark cannot be set in this game version; spells lost on the host still go off here"); return; }
            _fizzleSetter.Invoke(cast, new object[] { true });
            CastwaitLostHere(cast, cast.Executor, cast.Spell.Blueprint.AssetGuid);   // switch "castwait": it still takes the host's answer
            Once("fizzle-mark-" + how, "Co-op: " + (cast.Executor != null ? cast.Executor.CharacterName : "a caster") + " lost " + cast.Spell.Blueprint.name
                + " on the host (failed concentration); lost here too (first time" + (how == "waited" ? ", the cast started after the host's message" : "") + ")");
        }

        bool FizzleMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "cast.fizzle") return false;   // Fizzle.Topic
            Session session = Session;
            if (session == null || session.Mode != SessionMode.Client) return true;
            if (!FizzleOn) { Once("fizzle-off", "Co-op: the host said a spell was lost to concentration; not used here: 'Lost spells from the host' is switched off on this copy"); return true; }
            string hostId, spell;
            if (!Fizzle.Decode(v, out hostId, out spell)) { Once("fizzle-bad", "Co-op: a lost-spell message from the host could not be read; ignored"); return true; }
            _fizzle.Received++;
            double now = Time.realtimeSinceStartup;
            UnitUseAbility cast = InGame ? FizzleRunningCast(hostId) : null;
            if (cast != null && cast.Spell.Blueprint.AssetGuid == spell) { _fizzle.NoteApplied(); FizzleMark(cast, "now"); return true; }
            _fizzle.Keep(hostId, spell, now);
            return true;
        }
#else
        void FizzleTick(Session session) { }
        bool FizzleMessage(string topic, Dictionary<string, string> v, int fromPlayer) { return topic == "cast.fizzle"; }
#endif

        /// <summary>Test bot: fizzle-stats: "ok: lost &lt;n&gt; | sent ..., received ..., applied ..." (lost: sent on the host, received on a joined copy).</summary>
        string FizzleBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "fizzle-stats") return null;
            if (!FizzleOn) return "skip: 'Lost spells from the host' (fizzlehost) is switched off on this copy";
            int lost = session != null && session.Mode == SessionMode.Host ? _fizzleSent : _fizzle.Received;
            return "ok: lost " + lost + " | " + _fizzle.Summary(_fizzleSent, _fizzleSkipped);
        }
    }
}
