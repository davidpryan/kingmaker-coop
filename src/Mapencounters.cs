namespace KingmakerCoop
{
    /// <summary>
    /// Test bot word "map-encounters off|restore" (game part in src/Game/GameBridge.BotMap.cs), PC rerun round 4 2026-12-14
    /// n-drop-map (q31f34fd21004): during the far journey the host's game rolled the world-map encounter SE_TutorialEncounter
    /// ("entering the world-map encounter SE_TutorialEncounter cr 0, 0 unit(s)" in the host's log), the party stood in that
    /// area for the rest of the window and "retry 180 H map-state arrived" failed. A scenario about something else (a drop
    /// during a journey) must not depend on the road's dice.
    ///
    /// How the game rolls them (2.1.7b IL, RandomEncountersController.Tick): nothing while GlobalMapState.CurrentEncounterData
    /// is set; then "if (!Settings.EncountersEnabled) return;" before RollTravelEncounter(), Settings being
    /// Game.Instance.BlueprintRoot.RE (RandomEncountersRoot, public bool field EncountersEnabled, read nowhere else). Both the
    /// custom encounters of an edge (RandomEncounterSelector.TrySelectCustom) and the random ones are rolled inside
    /// RollTravelEncounter, so the flag stops both. It is loaded game data, not saved: the word keeps the value it found and
    /// "restore" puts it back (an "always" line, scenariolint option-not-restored).
    /// </summary>
    public static class Mapencounters
    {
        public const string Usage = "fail: map-encounters off|restore";

        /// <summary>
        /// The new value of EncountersEnabled for the words, or null with <paramref name="answer"/> saying why not.
        /// <paramref name="saved"/> is the value found before the first "off" (null: nothing saved); it is updated here.
        /// </summary>
        public static bool? Apply(string[] w, bool current, ref bool? saved, out string answer)
        {
            string word = w != null && w.Length == 2 ? w[1] : null;
            if (word == "off")
            {
                if (saved == null) saved = current;
                answer = "ok: world-map random encounters off (they were " + (saved.Value ? "on" : "off") + "; map-encounters restore puts that back); RandomEncountersRoot.EncountersEnabled false";
                return false;
            }
            if (word == "restore")
            {
                if (saved == null) { answer = "ok: nothing to restore (world-map random encounters " + (current ? "on" : "off") + ")"; return null; }
                bool back = saved.Value;
                saved = null;
                answer = "ok: world-map random encounters back " + (back ? "on" : "off");
                return back;
            }
            answer = Usage;
            return null;
        }

        /// <summary>True for the area of a world-map encounter by its name (RE_... random, SE_... special such as SE_TutorialEncounter).</summary>
        public static bool IsEncounterArea(string area)
        {
            return !string.IsNullOrEmpty(area) && (area.StartsWith("RE_", System.StringComparison.Ordinal) || area.StartsWith("SE_", System.StringComparison.Ordinal));
        }
    }
}
