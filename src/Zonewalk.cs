using System;

namespace KingmakerCoop
{
    /// <summary>
    /// The test bot's zone walk (zone-pick, zone-walk, zone-walk back in src/Game/GameBridge.Zonesync.cs), free of game types.
    ///
    /// PC job 2026-12-16-hollow-rerun (zone-edge, zone-fight on fixture varnhold-lot-road): the walk in and "zone-inside yes"
    /// passed, but after "zone-walk back" Linzi still stood inside the picked zone ('FOW', a blueprint-less zone with no actions)
    /// on both copies, for 30 s. A walk back to where the walk began can only leave the zone when that point is outside it: a
    /// zone the party already stands in (a large one around the party, like a fog-of-war zone) proves nothing on the way in
    /// and cannot be left on the way back. So zone-pick passes over a zone a party member stands in, zone-walk refuses a
    /// member who stands inside already, and zone-walk back refuses a start point inside the zone, each saying why, so a
    /// set-up like this one FAILs at once with its cause instead of after the walk.
    /// </summary>
    public static class Zonewalk
    {
        /// <summary>Why a zone is not fit for the walk test, or null: <paramref name="membersInside"/> party members stand in it now.</summary>
        public static string PickWhy(int membersInside)
        {
            return membersInside > 0 ? membersInside + " party member(s) stand inside it already (a walk in would prove nothing and a walk back could not leave it)" : null;
        }

        /// <summary>Why "zone-walk" must not start, or null: the member already stands inside the picked zone.</summary>
        public static string WalkWhy(string member, bool standsInside, string zone)
        {
            return standsInside ? "fail: " + member + " already stands inside " + zone + " before the walk, so the walk proves nothing (zone-pick passes over zones the party stands in; pick again)" : null;
        }

        /// <summary>The note "zone-inside" adds after a walk: how far the member stands from where the walk began, and whether that point is in the zone.</summary>
        public static string FromLine(double metresFromStart, bool startInside)
        {
            return "; " + metresFromStart.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m from where the walk began (that point is " + (startInside ? "inside" : "outside") + " the zone)";
        }

        /// <summary>
        /// PC job 2026-12-16-r15-rerun (zone-edge): after "zone-walk back" Linzi stood 14.4 m from a start point outside the zone,
        /// so she had not moved at all; the next scenario's first "H unpause" let her walk out. A walk does not move while the game
        /// is paused (an auto-pause during the walk in, guessed), so "zone-inside" says so and what the member is doing.
        /// </summary>
        public static string StateNote(bool paused, string command)
        {
            return (paused ? "; the game is paused here (a walk does not move until 'H unpause')" : "") + "; doing " + (string.IsNullOrEmpty(command) ? "nothing" : command);
        }

        /// <summary>Why "zone-walk back" cannot leave the zone, or null: the point the walk began at is inside it.</summary>
        public static string BackWhy(string member, bool startInside, string zone)
        {
            return startInside ? "fail: the point " + member + " walked from is inside " + zone + " too, so walking back cannot leave it (a zone around the party: pick another)" : null;
        }
    }
}
