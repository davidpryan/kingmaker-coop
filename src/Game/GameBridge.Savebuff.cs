using System;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "savebuff" part (issue #366, switch "savebuffhost", opt-in until a game run, joined copy
    // only). The rule is Savebuff in src/Savebuff.cs (game-free).
    //
    // ContextActionSavingThrow.RunAction and AbilityEffectRunAction.Apply roll a RuleSavingThrow with this copy's dice and
    // run their actions in a SavingThrowData scope; ContextActionConditionalSaved.RunAction (public override, no
    // parameters, fields Succeed/Failed: ActionList) runs the branch this copy's result picked, and the
    // ContextActionApplyBuff / ContextActionRemoveBuff in it (both public override RunAction(), no parameters; public
    // field ToCaster) change the target's buffs here. Here, with the switch on:
    //   SavebuffBranchPrefix/Postfix (src/Main.cs) count how deep this copy is inside such branches (reset every tick:
    //   actions run synchronously, so a branch that threw cannot leave it set past the frame);
    //   SavebuffApplyPrefix/SavebuffRemovePrefix skip the buff change on a joined copy whose host decides outcomes when
    //   the target's buffs came with a correction in the last 2 s (the "buffs covered" table of part "roundsave",
    //   noted in ApplySnapshot); the host's buff then arrives through MatchBuffs (with "buffparams", its caster level
    //   and DC). A target whose buffs are not carried keeps this copy's own result.
    //   SavebuffRandomPrefix/Postfix (src/Main.cs, #370/#387) count how deep this copy is inside a spell's random pick
    //   (ContextActionRandomize, ContextActionOnRandomTargetsAround, ContextActionOnRandomAreaTarget); inside one, every
    //   buff change is left to the host for a target whose buffs are carried, the caster's own included.
    // Not covered: WeaponDebuffOnAttack (rolls its save and adds its buff directly, no ConditionalSaved), and the
    // report-only count of proposal 1 in the issue.
    // Bot action: savebuff-state [mark | rolled <n> | applied <n> | none]   the counters and the switch; since a mark: save
    //             branches run here and buff applications inside one (any copy, switch either way; src/Savebuffseen.cs).
    //
    // Game members used (2.1.7b member lists and IL; none of this has run in the game): ContextActionConditionalSaved.
    // RunAction(), ContextActionApplyBuff.RunAction() and .ToCaster, ContextActionRemoveBuff.RunAction() and .ToCaster,
    // ContextAction.Target (non-public instance property, TargetWrapper; read by reflection), TargetWrapper.Unit.
    // GUESSED: which spells use ConditionalSaved for their condition (no blueprints in the cloud); that skipping the
    // buff change has no other effect here (a buff's activation actions, e.g. a fall prone, then run only when the
    // host's copy arrives).
    public partial class GameBridge
    {
        public static readonly Savebuff SavebuffRule = new Savebuff();
        /// <summary>Set by Main: the prefixes are installed (ActionLeftToHost asks).</summary>
        public static bool SavebuffApplyHooked, SavebuffRemoveHooked;
        static System.Reflection.PropertyInfo _savebuffTarget;
        static bool _savebuffLooked;

        /// <summary>Client: this buff change is the host's here (asked by the prefixes in src/Main.cs and by ActionLeftToHost).</summary>
        public static bool SavebuffLeftToHost(object action, bool toCaster, bool remove, bool count)
        {
            if (count) SavebuffRule.NoteBuffAction(remove);   // every copy, switch either way: "savebuff-state applied" (src/Savebuffseen.cs)
            bool on = FeatureSwitches.On(FeatureSwitches.SaveBuffHost);
            bool inRandom = SavebuffRule.RandomDepth > 0;   // #370/#387: inside a spell's random pick
            if (!on || (SavebuffRule.Depth <= 0 && !inRandom) || !Main.HostDecidesOutcomes) return false;
            bool client = Main.Bridge != null && Main.Bridge.Session != null && Main.Bridge.Session.Mode == SessionMode.Client;
            if (!client || (toCaster && !inRandom)) return false;
#if COOP_STUBS
            return false;
#else
            Kingmaker.EntitySystem.Entities.UnitEntityData unit = SavebuffTarget(action);
            if (unit == null) return false;
            bool covered = RoundsaveRule.BuffsCovered(unit.UniqueId, Time.realtimeSinceStartup);
            bool skip = Savebuff.LeaveToHost(client, Main.HostDecidesOutcomes, on, SavebuffRule.Depth, SavebuffRule.RandomDepth, toCaster, covered);
            if (!count) return skip;
            if (!skip) { SavebuffRule.OwnUncovered++; return false; }
            if (remove) SavebuffRule.SkippedRemove++; else SavebuffRule.SkippedApply++;
            if (inRandom) SavebuffRule.SkippedInRandom++;
            if (Main.Bridge != null) Main.Bridge.Once("savebuff-skip", "Co-op: buffs that a saving throw decides are left to the host here; they come with the host's corrections (said once)");
            return true;
#endif
        }

        /// <summary>Game data scan row 8: true when this copy skips a Demoralize run and leaves it to the host (prefix in src/Main.cs).</summary>
        public static bool SavebuffDemoralizeLeftToHost(object action)
        {
#if COOP_STUBS
            return false;
#else
            bool on = FeatureSwitches.On(FeatureSwitches.SaveBuffHost);
            bool client = Main.Bridge != null && Main.Bridge.Session != null && Main.Bridge.Session.Mode == SessionMode.Client;
            if (!on || !client || !Main.HostDecidesOutcomes) return false;
            Kingmaker.EntitySystem.Entities.UnitEntityData unit = SavebuffTarget(action);
            if (unit == null) return false;
            if (!Savebuff.DemoralizeLeftToHost(client, Main.HostDecidesOutcomes, on, RoundsaveRule.BuffsCovered(unit.UniqueId, Time.realtimeSinceStartup))) return false;
            SavebuffRule.SkippedDemoralize++;
            if (Main.Bridge != null) Main.Bridge.Once("savebuff-demoralize", "Co-op: Demoralize is rolled on the host; its Shaken or Frightened comes here with the host's corrections (said once)");
            return true;
#endif
        }

        void SavebuffTick()
        {
            SavebuffRule.Tick();
        }

#if !COOP_STUBS
        static Kingmaker.EntitySystem.Entities.UnitEntityData SavebuffTarget(object action)
        {
            if (action == null) return null;
            if (!_savebuffLooked)
            {
                _savebuffLooked = true;
                try { _savebuffTarget = typeof(Kingmaker.UnitLogic.Mechanics.Actions.ContextAction).GetProperty("Target", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic); }
                catch (Exception) { _savebuffTarget = null; }
                if (_savebuffTarget == null && Main.Bridge != null) Main.Bridge.Log("Co-op: the target of a buff action cannot be read here; each copy applies its own save's buffs as before");
            }
            if (_savebuffTarget == null) return null;
            var t = _savebuffTarget.GetValue(action, null) as Kingmaker.Utility.TargetWrapper;
            return t == null ? null : t.Unit;
        }
#endif

        string SavebuffBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "savebuff-state") return null;
            return Savebuffseen.Answer(w, SavebuffStateText(), SavebuffRule.BranchesRun, SavebuffRule.BranchApplies, ref _savebuffMarkRun, ref _savebuffMarkApplied);
        }

        static int _savebuffMarkRun, _savebuffMarkApplied;

        static string SavebuffStateText()
        {
            return "buffs left to the host " + SavebuffRule.SkippedApply + " applied, " + SavebuffRule.SkippedRemove + " removed (" + SavebuffRule.SkippedInRandom + " of them in a random pick); Demoralize left to the host " + SavebuffRule.SkippedDemoralize + "; made here (buffs not carried) " + SavebuffRule.OwnUncovered
                + "; depth resets " + SavebuffRule.DepthResets + "; switch " + (FeatureSwitches.On(FeatureSwitches.SaveBuffHost) ? "on" : "off");
        }
    }
}
