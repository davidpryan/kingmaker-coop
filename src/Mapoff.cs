namespace KingmakerCoop
{
    /// <summary>
    /// Game-free answer of the test bot's "map-state" when the host is no longer on the world map (GameBridge.cs), PC rerun round 3
    /// 2026-12-14 n-drop-map: "retry 180 H map-state arrived -> fail: not on the world map (try 87)" after a journey on a far road,
    /// with nothing said about where the party was instead.
    ///
    /// The answer now names the area, the game mode, a load, a fight and whether the game holds a world-map encounter
    /// (Player.GlobalMap.CurrentEncounterData, read as NotQuietWhy reads it). The scenario header says the journey "may roll an
    /// encounter"; whether that is what took the party off the map needs this line from a run, so nothing else changes yet.
    /// </summary>
    public static class Mapoff
    {
        /// <summary>The step's answer off the world map.</summary>
        public static string Answer(string area, string mode, bool loading, bool inCombat, bool encounter)
        {
            return "fail: not on the world map (in " + (string.IsNullOrEmpty(area) ? "(no area)" : area) + ", mode " + (mode ?? "?") + (loading ? ", loading" : "")
                + ", in combat " + (inCombat ? "yes" : "no") + ", world-map encounter " + (encounter ? "yes" : "no")
                + (Mapencounters.IsEncounterArea(area) ? "; the area of a world-map encounter: 'H map-encounters off' before the journey keeps it free of them" : "") + ")";
        }
    }
}
