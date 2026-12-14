using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// The test bot's "{name}" of a "pick" follows the picked member (src/TestBot.cs FillVars). PC rerun round 4 2026-12-14
    /// ch5-dream-party (q31f34fd21004): "{cut}" was the party index the pick chose (2); the party screen took that member out
    /// and back in, the game put it back at the end of the party, and "H owner-is 2 C2" then asked about Harrim, who was C1's
    /// ("Harrim is controlled by Pe01780a4, not C2"); C2's "move {cut}" was refused for the same member. A pick names a member,
    /// so "{name}" is now that member's index in the party as it is when the line runs. A member no longer in the party keeps
    /// the index the pick chose, as before ("{name.name}" still finds it in the reserve, run B).
    /// </summary>
    public static class Pickfollow
    {
        /// <summary>The index "{name}" stands for now: where <paramref name="unitId"/> stands in <paramref name="partyUnitIds"/>,
        /// else <paramref name="picked"/> (the index the pick chose).</summary>
        public static string Index(string picked, string unitId, IList<string> partyUnitIds)
        {
            if (string.IsNullOrEmpty(unitId) || partyUnitIds == null) return picked;
            for (int i = 0; i < partyUnitIds.Count; i++)
                if (partyUnitIds[i] == unitId) return i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return picked;
        }
    }
}
