namespace KingmakerCoop
{
    /// <summary>
    /// The test bot's "combat-state in|out" on any copy (game part: GameBridge.Botloadsave.cs), free of game types. PC job
    /// 2026-12-16-rerun-round9 load-combat-save passed hollow: "own-save combatplain in-combat -> skip: the game refuses to save
    /// in combat (SaveManager.IsSaveAllowed is false)". No player can make a save in a fight (SaveManager.IsSaveAllowed is false
    /// while Player.IsInCombat, and Game.SaveGame's SaveRoutine returns without saving then), so the scenario now loads a save
    /// made a moment BEFORE a fight and starts the fight after the load. This word says whether this copy is in that fight.
    /// </summary>
    public static class Combatstate
    {
        public const string Usage = "fail: combat-state in|out";

        /// <summary>
        /// The answer for <paramref name="w"/> ("combat-state", "in"|"out") given this copy's state: "ok:" when the party's
        /// combat state is the one asked for, else "fail:" (so "retry" waits for it). <paramref name="enemiesInCombat"/> is the
        /// number of living enemies in combat here, for the log.
        /// </summary>
        public static string Answer(string[] w, bool inGame, bool partyInCombat, int enemiesInCombat, string where)
        {
            if (w == null || w.Length != 2 || (w[1] != "in" && w[1] != "out")) return Usage;
            if (!inGame) return "fail: not in a game";
            bool want = w[1] == "in";
            string state = "the party is " + (partyInCombat ? "in combat" : "not in combat") + " in " + (string.IsNullOrEmpty(where) ? "(no area)" : where)
                + ", " + enemiesInCombat + " living enem" + (enemiesInCombat == 1 ? "y" : "ies") + " in combat here";
            return (partyInCombat == want ? "ok: " : "fail: wanted " + (want ? "in combat" : "out of combat") + "; ") + state;
        }
    }
}
