using System;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "killhost" part (issue #367, switch "killhost", on by default, joined copy only). The rule
    // is Killhost in src/Killhost.cs (game-free).
    //
    // ContextActionKillTarget.RunAction (public override, no parameters; 2.1.7b IL): unless the target is missing or
    // GameHelper.IsAttackingGreenNPC(caster, target), Target.Unit.Descriptor.State.MarkedForDeath = true, and
    // UnitLifeController kills the unit on its next tick. No damage rule is involved, so OutcomePrefix does not stop it.
    // It runs inside the spell's save branch (ContextActionConditionalSaved), so each copy killed by its own dice.
    // Here KillhostPrefix (src/Main.cs) skips it on a joined copy whose host decides outcomes when the host's corrections
    // named the target in the last 2 s (the "seen" table of part "roundsave", noted in ApplySnapshot): the host's death
    // then arrives with the snapshot's Dead, and ApplySnapshot kills the unit after two corrections (KillUnit for
    // non-party units, MarkedForDeath for party members), with no experience given twice. A unit no correction named
    // is still killed here (the host's death could not reach it otherwise).
    // Bot action: killhost-state   the counters, and whether the unit last spawned by the bot is alive here.
    //
    // Game members used (2.1.7b member lists and IL; none of this has run in the game): ContextActionKillTarget.RunAction(),
    // ContextAction.Target (non-public instance property, TargetWrapper; read by reflection), TargetWrapper.Unit (public
    // field), UnitEntityData.UniqueId, UnitState.IsDead.
    // GUESSED: which spells use ContextActionKillTarget (no blueprints in the cloud; Phantasmal Killer and similar), and
    // that skipping it leaves nothing else undone on the joined copy (the IL shows nothing besides MarkedForDeath).
    public partial class GameBridge
    {
        /// <summary>Set by Main: the prefix is installed (ActionLeftToHost asks).</summary>
        public static bool KillhostHooked;
        static System.Reflection.PropertyInfo _killhostTarget;
        static bool _killhostLooked;

        /// <summary>Client: this kill is the host's here (asked by KillhostPrefix in src/Main.cs and by ActionLeftToHost).</summary>
        public static bool KillhostLeftToHost(object action, bool count)
        {
            bool on = FeatureSwitches.On(FeatureSwitches.KillHost);
            if (!on || !Main.HostDecidesOutcomes) return false;
            bool client = Main.Bridge != null && Main.Bridge.Session != null && Main.Bridge.Session.Mode == SessionMode.Client;
            if (!client) return false;
#if COOP_STUBS
            return false;
#else
            Kingmaker.EntitySystem.Entities.UnitEntityData unit = KillhostTarget(action);
            if (unit == null) return false;   // the game logs its own "invalid target" and does nothing
            bool seen = RoundsaveRule.Seen(unit.UniqueId, Time.realtimeSinceStartup);
            bool skip = Killhost.LeaveToHost(client, Main.HostDecidesOutcomes, on, seen);
            if (!count) return skip;
            if (!skip) { Killhost.OwnUncovered++; return false; }
            Killhost.Skipped++;
            if (Main.Bridge != null && Killhost.Skipped <= 20) Main.Bridge.Log("Co-op: a save-or-die kill on " + unit.CharacterName + " is left to the host here (it dies here only if it died on the host)");
            return true;
#endif
        }

#if !COOP_STUBS
        static Kingmaker.EntitySystem.Entities.UnitEntityData KillhostTarget(object action)
        {
            if (action == null) return null;
            if (!_killhostLooked)
            {
                _killhostLooked = true;
                try { _killhostTarget = typeof(Kingmaker.UnitLogic.Mechanics.Actions.ContextAction).GetProperty("Target", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic); }
                catch (Exception) { _killhostTarget = null; }
                if (_killhostTarget == null && Main.Bridge != null) Main.Bridge.Log("Co-op: the target of a save-or-die kill cannot be read here; each copy kills by its own save as before");
            }
            if (_killhostTarget == null) return null;
            var t = _killhostTarget.GetValue(action, null) as Kingmaker.Utility.TargetWrapper;
            return t == null ? null : t.Unit;
        }
#endif

        string KillhostBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "killhost-state") return null;
            string text = "kills left to the host " + Killhost.Skipped + ", killed here without a correction " + Killhost.OwnUncovered
                + "; switch " + (FeatureSwitches.On(FeatureSwitches.KillHost) ? "on" : "off");
#if COOP_STUBS
            return "ok: " + text;
#else
            Kingmaker.EntitySystem.Entities.UnitEntityData u = _botspawnUnit;
            string last = u == null ? "none" : (u.Descriptor.State.IsDead ? "dead" : "alive");
            if (w.Length > 2 && w[1] == "expect")
            {
                if (u == null) return "skip: nothing spawned on this copy; " + text;
                return (last == w[2] ? "ok: " : "fail: ") + "spawned unit " + last + " here; " + text;
            }
            return "ok: spawned unit " + last + " here; " + text;
#endif
        }
    }
}
