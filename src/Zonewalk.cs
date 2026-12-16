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

        /// <summary>
        /// PC job 2026-12-16-r16-rerun (zone-edge, zone-fight on fixture varnhold-lot-road): the area is the start of a scripted
        /// encounter. Its once-only, players-only zone 'Gunderson_StartCutscene' (blueprint Dlc2_GundersonStartCutscene) was still
        /// armed in the fixture and lies between the party and both quiet zones. Linzi's walk in crossed it, its cutscene
        /// (DLC2_GundersonSEStart, CommandMoveParty to the 'Player' locators, all inside 'FOW (1)') moved the whole party into the
        /// picked zone and the fight began, so the walk back never left it. A zone is a story zone when entering it can run
        /// something: once only, or with a blueprint (its actions or a trigger listening for it). Inactive zones are not counted.
        /// </summary>
        public static bool IsStory(bool active, bool onceOnly, bool hasBlueprint)
        {
            return active && (onceOnly || hasBlueprint);
        }

        /// <summary>Points on the straight way from a to b (x, y, z each), one every <paramref name="step"/> metres, both ends included.</summary>
        public static System.Collections.Generic.List<double[]> PathPoints(double ax, double ay, double az, double bx, double by, double bz, double step)
        {
            var list = new System.Collections.Generic.List<double[]>();
            double len = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay) + (bz - az) * (bz - az));
            int n = step > 0 ? Math.Max(1, (int)Math.Ceiling(len / step)) : 1;
            for (int i = 0; i <= n; i++)
            {
                double t = (double)i / n;
                list.Add(new[] { ax + (bx - ax) * t, ay + (by - ay) * t, az + (bz - az) * t });
            }
            return list;
        }

        /// <summary>Why a walk must not start, or null: its straight way crosses the story zone <paramref name="storyZone"/> (null: none).</summary>
        public static string CrossWhy(string member, string target, string storyZone, string storyId)
        {
            if (storyZone == null) return null;
            string idWord = string.IsNullOrEmpty(storyId) ? "<id>" : (storyId.Length > 8 ? storyId.Substring(0, 8) : storyId);
            return "fail: the way from " + member + " to " + target + " crosses the story zone " + storyZone + " " + storyId
                + ": entering it would run its event (a cutscene that moves the party, as in PC job 2026-12-16-r16-rerun); switch it off on every copy first ('H zone-active " + idWord + " off' and 'C zone-active " + idWord + " off') or pick another zone";
        }

        /// <summary>The part of zone-pick's skip answer for zones passed over because the way to them crosses a story zone.</summary>
        public static string CrossedNote(int passedOver)
        {
            return passedOver > 0 ? "; " + passedOver + " passed over because the way to them crosses a story zone (switch it off with zone-active on every copy)" : "";
        }
    }
}
