using System;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "roundsave" part (issue #365, switch "roundsavehost", opt-in until a game run, joined copy
    // only). The rule is Roundsave in src/Roundsave.cs (game-free).
    //
    // BuffStatusCondition.OnNewRound (public virtual, no parameters; 2.1.7b IL): if SaveEachRound, a RuleSavingThrow
    // against Buff.Context.Params.DC and Buff.Remove() when it passes; nothing else. BuffSaveOrDieEachRound.OnNewRound:
    // a RuleSavingThrow against m_StackDC, Owner.State.MarkedForDeath = true when it fails, then m_StackDC += IncreaseDC.
    // On a joined copy both outcomes are the host's already: MatchBuffs removes a buff the host no longer has, and the
    // snapshot's Dead kills a unit the host's save killed (two corrections). A buff MatchBuffs copied was added with
    // AddBuff(blueprint, unit, duration), whose context keeps AbilityParams.Empty (DC 11, CL 1, read by reflection), so
    // the joined copy's own save almost always passed and freed a held unit there every round, until the next correction.
    // With the switch on, the joined copy skips both round saves for units the host's corrections cover (Roundsave).
    //
    // Game members used (2.1.7b member lists and IL; none of this has run in the game): BuffStatusCondition.OnNewRound(),
    // BuffStatusCondition.SaveEachRound (public field), BuffSaveOrDieEachRound.OnNewRound(), BuffLogic.Buff / the
    // component's Owner (UnitDescriptor.Unit), unit.UniqueId.
    // GUESSED: that skipping OnNewRound has no other effect on the joined copy (the IL shows none besides the save, the
    // removal or death, and the DC stack of the save-or-die component), and which shipped buffs save each round (Hold
    // Person's does, per another mod's source).
    public partial class GameBridge
    {
        public static readonly Roundsave RoundsaveRule = new Roundsave();

        /// <summary>Client: a correction named this local unit (called from ApplySnapshot).</summary>
        static void RoundsaveNote(string localUnitId, bool withBuffs)
        {
            if (!FeatureSwitches.On(FeatureSwitches.RoundsaveHost) && !FeatureSwitches.On(FeatureSwitches.KillHost) && !FeatureSwitches.On(FeatureSwitches.SaveBuffHost)) return;   // #367 reads Seen, #366 BuffsCovered
            RoundsaveRule.Note(localUnitId, Time.realtimeSinceStartup, withBuffs);
        }

        static bool RoundsaveClient()
        {
            return Main.Bridge != null && Main.Bridge.Session != null && Main.Bridge.Session.Mode == SessionMode.Client;
        }

        /// <summary>Client: this unit's round save of the given kind is the host's here (asked by the prefixes in src/Main.cs).</summary>
        public static bool RoundsaveLeftToHost(Roundsave.Kind kind, bool saveEachRound, string localUnitId)
        {
            bool on = FeatureSwitches.On(FeatureSwitches.RoundsaveHost);
            RoundsaveRule.Asked++;
            double now = Time.realtimeSinceStartup;
            bool cov = RoundsaveRule.BuffsCovered(localUnitId, now), seen = RoundsaveRule.Seen(localUnitId, now);
            string why = Roundsave.WhyKept(RoundsaveClient(), Main.HostDecidesOutcomes, on, kind, saveEachRound, cov, seen);
            if (why != "") { RoundsaveRule.KeptHere++; RoundsaveRule.LastKept = kind + ": " + why; return false; }
            bool skip = true;
            if (kind == Roundsave.Kind.StatusCondition) RoundsaveRule.SkippedStatus++; else if (kind == Roundsave.Kind.PoisonStat) RoundsaveRule.SkippedPoison++; else RoundsaveRule.SkippedDie++;
            if (Main.Bridge != null) Main.Bridge.Once("roundsave-" + kind, "Co-op: a per-round saving throw (" + (kind == Roundsave.Kind.StatusCondition ? "condition that ends on a save" : kind == Roundsave.Kind.PoisonStat ? "poison or disease" : "save or die") + ") is left to the host here; its result comes with the host's corrections (said once)");
            return true;
        }

        long _roundsaveMark;

        string RoundsaveBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "roundsave-state") return null;
            long left = RoundsaveRule.SkippedStatus + RoundsaveRule.SkippedPoison + RoundsaveRule.SkippedDie;
            // "mark", then "expect left": a round save was left to the host on this copy since the mark (counted every
            // time; the log line is said once per session, so a scenario after another one may never see it)
            if (w.Length > 1 && w[1] == "mark") { _roundsaveMark = left; return "ok: marked at " + left + " round save(s) left to the host"; }
            bool expectLeft = w.Length > 2 && w[1] == "expect" && w[2] == "left";
            if (w.Length > 1 && !expectLeft) return "fail: roundsave-state [mark | expect left]";
            return (expectLeft && left <= _roundsaveMark ? "fail: none left to the host since the mark (" + _roundsaveMark + "); " : "ok: ") + "round saves left to the host: " + RoundsaveRule.SkippedStatus + " condition(s), " + RoundsaveRule.SkippedPoison + " poison(s), " + RoundsaveRule.SkippedDie + " save-or-die; units covered " + RoundsaveRule.Count
                + "; switch " + (FeatureSwitches.On(FeatureSwitches.RoundsaveHost) ? "on" : "off")
                + "; asked " + RoundsaveRule.Asked + " time(s), kept here " + RoundsaveRule.KeptHere + (RoundsaveRule.LastKept != "" ? " (latest: " + RoundsaveRule.LastKept + ")" : "");
        }
    }
}
