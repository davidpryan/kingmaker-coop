namespace KingmakerCoop
{
    /// <summary>
    /// The test bot's "savebuff-state [mark | rolled &lt;n&gt; | applied &lt;n&gt; | none]" (game part src/Game/GameBridge.Savebuff.cs),
    /// PC rerun round 4 2026-12-14 savebuff (q31f34fd21002): "retry 20 H ability-buffs spawned Sleep expect on -> Kobold Sentinel
    /// has 0 buff(s) from Sleep here [alive, hp 18 ...]" after two casts at DC 60.
    ///
    /// Sleep's buff (CloakofDreamsEffectBuff: BuffStatusCondition Sleeping, AddIncomingDamageTrigger -> ContextActionRemoveSelf;
    /// blueprint dump) ends at the first RuleDealDamage on the sleeper, whatever the amount ([IL 2.1.7b]
    /// AddIncomingDamageTrigger.OnEventDidTrigger(RuleDealDamage) runs its actions with no check). The spawned kobold is
    /// immortal ("area-immortal ... damage" zeroes damage, the rule still runs) and the party fights it, so whether the buff is
    /// still on when the bot looks is timing. What the scenario needs to know is whether the host's own save failed and the
    /// buff was applied there; the counters of src/Savebuff.cs (save branches run, buff applications inside one) say that,
    /// counted since a mark. A natural 20 still passes a DC 60 save and a natural 1 fails a DC 1 one ([IL]
    /// RuleSavingThrow.IsSuccessRoll), so "none" answers skip, not fail, when the host's DC 1 save failed by a natural 1.
    /// </summary>
    public static class Savebuffseen
    {
        /// <summary>The answer; <paramref name="text"/> is the plain state line; marks are kept in <paramref name="markRun"/>, <paramref name="markApplied"/>.</summary>
        public static string Answer(string[] w, string text, int run, int applied, ref int markRun, ref int markApplied)
        {
            string counts = "; save branches run here " + run + ", buff applications in a save branch " + applied + " (since the mark: " + (run - markRun) + " and " + (applied - markApplied) + ")";
            if (w == null || w.Length < 2) return "ok: " + text + counts;
            int n;
            switch (w[1])
            {
                case "mark":
                    markRun = run; markApplied = applied;
                    return "ok: marked at " + run + " save branch(es) and " + applied + " buff application(s) in one";
                case "rolled":
                    if (w.Length != 3 || !int.TryParse(w[2], out n)) break;
                    return (run - markRun >= n ? "ok: " : "fail: wanted " + n + " save branch(es) since the mark; ") + text + counts;
                case "applied":
                    if (w.Length != 3 || !int.TryParse(w[2], out n)) break;
                    return (applied - markApplied >= n ? "ok: " : "fail: wanted " + n + " buff application(s) in a save branch since the mark (the host's save failed and its buff was applied); ") + text + counts;
                case "none":
                    if (w.Length != 2) break;
                    return applied - markApplied == 0 ? "ok: no buff applied in a save branch since the mark" + counts
                        : "skip: a save failed here since the mark and its buff was applied (a natural 1 fails any save): the rest compares the joined copy against a host that kept the victim awake" + counts;
            }
            return "fail: savebuff-state [mark | rolled <n> | applied <n> | none]";
        }
    }
}
