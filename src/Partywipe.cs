namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The party-defeated hook (GameBridge.AllowGameOverCheck, src/Game/GameBridge.Partywipe.cs) belongs to the switch "partywipe".</summary>
        static readonly OwnerPart PartywipeOwners = new OwnerPart(FeatureSwitches.PartyWipe, "src/Partywipe.cs")
            .Patches("GameOverPrefix");
    }

    /// <summary>
    /// Thread "partywipe" (gap 2 of the audit of 2026-12-07), free of game types. The host's game is the truth about whether
    /// the party is defeated. On a welcomed joined copy the game's own party-defeated check (GameOverController.Tick) is
    /// skipped: that copy's characters can all be down for a moment between the host's corrections (damage arrives before
    /// healing, or the copy killed them while a host's revive is still on its way), and its own game must not end on that.
    /// Before this thread the skip was unconditional and had no switch. Now:
    /// - <see cref="OwnCheck"/> decides per tick: run the game's check (host, offline, not yet welcomed, switch off), wait
    ///   for the host (the host's game goes on), or follow the host (the host is on a game-over screen: the "showgameover"
    ///   thread, src/Showgameover.cs, ends this copy's game with the host's reason, so the check stays off here too).
    /// - <see cref="WaitLine"/>: when every character here is down while the host plays on, a line says so (at most once
    ///   per <see cref="NoticeEverySeconds"/>), so player 2 does not stare at a dead party without a word.
    /// - <see cref="ReviveGate"/> and <see cref="ReviveOutcome"/>: the stand-up of a character the host has alive (the
    ///   correction path in GameBridge.ApplySnapshot). Seen when the whole party was down on a copy: the game's Resurrect
    ///   touches the unit's view and can throw; the state is then set directly, and only if that throws too is the revive
    ///   given up (logged, retried at the next correction).
    /// Not run in the game: scenario tests/scenarios/party-wipe.txt never ran.
    /// </summary>
    public static class Partywipe
    {
        public enum Check { Run, WaitForHost, FollowHost }
        public enum Gate { Pending, Throttled, Go }
        public enum Outcome { Revived, SetDirectly, GaveUp }

        public const double NoticeEverySeconds = 30;

        /// <summary>What this copy's own party-defeated check does now. Only <see cref="Check.Run"/> lets the game's check run.</summary>
        public static Check OwnCheck(bool welcomedClient, bool switchOn, string hostActivity)
        {
            if (!welcomedClient || !switchOn) return Check.Run;
            return Activity.IsGameOver(hostActivity ?? "") ? Check.FollowHost : Check.WaitForHost;
        }

        /// <summary>True when a notice about an all-down party here is due: only while the host's game goes on, then at most once per interval.</summary>
        public static bool NoticeDue(Check check, bool everyoneDownHere, double secondsSinceLast)
        {
            return check == Check.WaitForHost && everyoneDownHere && secondsSinceLast >= NoticeEverySeconds;
        }

        public static string WaitLine()
        {
            return "Co-op: every character here is down, but the host's game goes on; this copy waits for the host's snapshots and ends its game only with the host's.";
        }

        /// <summary>
        /// A character dead here and alive for the host: whether to stand it up now. The difference must have lasted two
        /// corrections (pending), and a unit is revived at most once in five seconds (throttled; see <see cref="LifeChangeKey"/>).
        /// </summary>
        public static Gate ReviveGate(bool differenceLasted, bool lifeChangeDue)
        {
            if (!differenceLasted) return Gate.Pending;
            return lifeChangeDue ? Gate.Go : Gate.Throttled;
        }

        /// <summary>
        /// The key of the five-second throttle on a unit's life changes. Kills and revivals are throttled apart: the throttle
        /// stops this copy repeating one change before the game has settled it, but a revival after a kill (or a kill after a
        /// revival) is a new state on the host, not a repeat. PC run q886 (raise-after-death): the host raised a character
        /// 2.7 s after the joined copy had made it dead for good to match, and the shared throttle held the revival back
        /// until 5.3 s after the kill, so for 2.6 s the copies disagreed.
        /// </summary>
        public static string LifeChangeKey(string unitId, bool revive)
        {
            return (unitId ?? "") + (revive ? "|up" : "|down");
        }

        /// <summary>
        /// Bot "party-wipe confirm" (host) and "party-down": the answer after a wipe. Run 906b q906b018 (and every earlier run of
        /// scenario party-wipe): the wipe set MarkedForDeath, which out of combat (without the "true death" setting) is a
        /// death the game undoes at once (each member stood up with 1 hit point and RecentlyDeadBuff), so no game over came and
        /// the scenario failed three steps later on the host's activity. The wipe now kills for good (GameHelper.KillUnit:
        /// ForceKill, which UnitLifeController.OnUnitDeath turns into IsFinallyDead for a party member, IL 2.1.7b), and this
        /// check names a member still standing at once. <paramref name="standing"/>: controllable characters still conscious
        /// (the game's GameOverController ends the game when none is conscious and not Immortal); <paramref name="immortal"/>:
        /// those with the Immortality flag (never counted down by that check).
        /// </summary>
        public static string DownCheck(int total, int standing, int immortal, string firstStanding)
        {
            if (total <= 0) return "fail: no controllable character here";
#if COOP_MUT
            if (Mut.On("partywipe_downcheck_ok")) return "ok: every one of " + total + " controllable character(s) is down";
#endif
            if (immortal > 0) return "fail: " + immortal + " of " + total + " controllable character(s) are Immortal: the game never ends on them (pick another save)";
            if (standing > 0) return "fail: " + standing + " of " + total + " controllable character(s) still stand (first: " + (firstStanding ?? "?") + "); a death the game undoes (out of combat, not final) does not end the game";
            return "ok: every one of " + total + " controllable character(s) is down; the game-over screen follows on the game's next check";
        }

        /// <summary>How a stand-up ended: the game's own revive, the direct state set after it threw, or given up.</summary>
        public static Outcome ReviveOutcome(bool gameReviveThrew, bool directSetThrew)
        {
            if (!gameReviveThrew) return Outcome.Revived;
            return directSetThrew ? Outcome.GaveUp : Outcome.SetDirectly;
        }
    }
}
