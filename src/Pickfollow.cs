using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// The test bot's "{name}" of a "pick" follows the picked member (src/TestBot.cs FillVars). PC rerun round 4 2026-12-14
    /// ch5-dream-party (q31f34fd21004): "{cut}" was the party index the pick chose (2); the party screen took that member out
    /// and back in, the game put it back at the end of the party, and "H owner-is 2 C2" then asked about Harrim, who was C1's
    /// ("Harrim is controlled by Pe01780a4, not C2"); C2's "move {cut}" was refused for the same member. A pick names a member,
    /// so "{name}" is now that member's index in the party as it is when the line runs.
    ///
    /// A member no longer in the party stands for its name, not the index the pick chose. PC rerun 2026-12-15 (job rerun-round6,
    /// qda69da901002) ch5-dream-party: the cut took Amiri (index 2) out; the restore's "H party-screen toggle {cut}" then got
    /// the old index 2, which was Linzi by then, and took Linzi out instead of bringing Amiri back (the joined copies' logs:
    /// "the host's party ... Vyleen, Valerie, Linzi, Harrim, Ekundayo", then "Vyleen, Valerie, Harrim, Ekundayo"). Every later
    /// step failed on that: "H owner-is 2 C2 -> Harrim is controlled by ...", and C2's "no party member 'Amiri' (in the reserve)".
    /// With the name, "party-screen toggle" finds the member in the reserve, and a party-only action fails naming the member.
    /// </summary>
    public static class Pickfollow
    {
        /// <summary>The index "{name}" stands for now: where <paramref name="unitId"/> stands in <paramref name="partyUnitIds"/>,
        /// else the member's <paramref name="name"/> when it is out of the party, else <paramref name="picked"/> (the index the pick chose).</summary>
        public static string Index(string picked, string unitId, IList<string> partyUnitIds, string name = null)
        {
            if (string.IsNullOrEmpty(unitId) || partyUnitIds == null) return picked;
            for (int i = 0; i < partyUnitIds.Count; i++)
                if (partyUnitIds[i] == unitId) return i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            // a name with a space would split the bot's words: then the picked index, as before
            return string.IsNullOrEmpty(name) || name.IndexOf(' ') >= 0 ? picked : name;
        }

        /// <summary>"party-screen toggle &lt;member&gt; [in|out]": null when the toggle goes the way the scenario says (or it says
        /// none), else the failure. inPartyNow: the member stands in the party on the screen before the toggle. The same
        /// run: a toggle meant to bring a member back took another one out, and nothing said so until five steps later.</summary>
        public static string ToggleWay(string memberName, bool inPartyNow, string want)
        {
            if (string.IsNullOrEmpty(want)) return null;
            if (want != "in" && want != "out") return "fail: party-screen toggle <member> [in|out]";
            if (want == "in" && inPartyNow) return "fail: " + memberName + " is already in the party: 'toggle ... in' would take them out (a stale index?)";
            if (want == "out" && !inPartyNow) return "fail: " + memberName + " is not in the party: 'toggle ... out' would bring them in (a stale index?)";
            return null;
        }
    }
}
