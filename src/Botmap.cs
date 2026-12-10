using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Game-free rules for the test bot's world-map and camping shortcuts (#354 section B): from the early save the bot
    /// leaves the area for the world map, opens a road to a location when none is known, picks an area where camping is
    /// allowed, and says which camp job each character has. The game part is src/Game/GameBridge.BotMap.cs.
    /// </summary>
    public static class BotMap
    {
        /// <summary>
        /// The road the bot opens on the world map when the party knows none (the game's own RevealReachableLocations
        /// cheat walks the same graph, but opens every reachable location; this opens one). Breadth first from
        /// <paramref name="start"/> over the given edges (locked ones already left out by the caller); a location is
        /// passed through only when it may be revealed. The target is the first location reached that is named like
        /// <paramref name="wanted"/> (any when empty or "any"). Returns the locations on the way, the start left
        /// out and the target last, and in <paramref name="edgePath"/> the indices of the edges used; null with
        /// <paramref name="why"/> when nothing can be reached.
        /// "far" (q886 ch2-map-travel: the one road opened from the chapter-2 capital was 3 map units long, the journey
        /// was over before the client's own click, so "clicks refused here 1" could not happen): the location the most
        /// roads away, at most <see cref="FarHops"/>, so the journey lasts long enough to watch; the first such one found.
        /// </summary>
        public static List<int> RoadTo(int count, IList<KeyValuePair<int, int>> edges, IList<bool> revealable, IList<string> names,
            int start, string wanted, out List<int> edgePath, out string why)
        {
            edgePath = null; why = null;
            if (start < 0 || start >= count) { why = "the party is not at a location"; return null; }
            bool far = wanted == "far";
            bool any = string.IsNullOrEmpty(wanted) || wanted == "any";
            var depth = new int[count];
            int deepest = -1;
            string[] alts = any ? new string[0] : wanted.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
            var from = new int[count]; var via = new int[count];
            for (int i = 0; i < count; i++) { from[i] = -2; via[i] = -1; }
            from[start] = -1;
            var queue = new Queue<int>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                int at = queue.Dequeue();
                for (int e = 0; e < edges.Count; e++)
                {
                    int next;
                    if (edges[e].Key == at) next = edges[e].Value;
                    else if (edges[e].Value == at) next = edges[e].Key;
                    else continue;
                    if (next < 0 || next >= count || from[next] != -2 || !revealable[next]) continue;
                    from[next] = at; via[next] = e; depth[next] = depth[at] + 1;
                    string name = names[next] ?? "";
                    if (far)
                    {
                        if (deepest < 0 || depth[next] > depth[deepest]) deepest = next;
                        if (depth[next] < FarHops) queue.Enqueue(next);
                        continue;
                    }
                    if (any || alts.Any(a => name.IndexOf(a, StringComparison.OrdinalIgnoreCase) >= 0)) return Path(start, next, from, via, out edgePath);
                    queue.Enqueue(next);
                }
            }
            if (far && deepest >= 0) return Path(start, deepest, from, via, out edgePath);
            why = any || far ? "no location can be reached from " + (names[start] ?? "the party's location") + " by an open road"
                      : "no location named like '" + wanted + "' can be reached from " + (names[start] ?? "the party's location") + " by an open road";
            return null;
        }

        /// <summary>"far": the most roads the bot opens in one go (a longer journey also rolls more encounters).</summary>
        public const int FarHops = 3;

        /// <summary>One end of one road for the bot to mark explored: the edge's index, the game's direction (+1 from the
        /// edge's Location1, -1 from its Location2) and whether the whole road (Full) or only the game's own first stretch
        /// (GlobalMapRoot.ExploreDistance over the road's length) is explored.</summary>
        public struct Explore
        {
            public int Edge; public int Dir; public bool Full;
            public Explore(int edge, int dir, bool full) { Edge = edge; Dir = dir; Full = full; }
        }

        /// <summary>
        /// The game's stop rule on the world map (GlobalMapLocation.OpenOutgoingEdges, read in the IL 2026-12-10): when the
        /// party reaches location <paramref name="at"/> on a journey, the roads leaving it that are not explored from its end
        /// (MapEdgeData.IsExplored: Explored1 for the edge's Location1 end, Explored2 for the other, against the road's
        /// ExploreDistance fraction) are counted; with more than one, or with no next location (<paramref name="next"/> -1),
        /// the game explores them and, with StopWhenRevealingNewEdges on (its default), ends the journey there
        /// (TravelData = null). Edges are (Location1, Location2). This model counts every road (the game skips a road of
        /// Priority 1 whose far end is hidden), so it says "stops" at least as often as the game.
        /// </summary>
        public static bool StopsAt(int at, int next, IList<KeyValuePair<int, int>> edges, IList<float> explored1, IList<float> explored2, IList<float> need)
        {
            if (next < 0) return true;
            int open = 0;
            for (int e = 0; e < edges.Count; e++)
            {
                if (edges[e].Key != at && edges[e].Value != at) continue;
                float have = edges[e].Key == at ? explored1[e] : explored2[e];
                if (have < need[e]) open++;
            }
            return open > 1;
        }

        /// <summary>
        /// Run 906b (ch2-map-travel): the "far" road the bot opened (3 roads) ended after the first one. The bot marked the
        /// roads it used explored from their Location1 end only, so at the first waypoint the road on (explored from the other
        /// end) and the side roads were new to the game, which stopped the party there (StopsAt) before the joined copy's
        /// click could be refused. What to explore so that no location before <paramref name="path"/>'s last stops the
        /// journey: every used road from both ends, whole; and at the start and each waypoint every other road from that
        /// location's end, the game's own first stretch (what OpenOutgoingEdges would explore on arrival there).
        /// <paramref name="path"/> is RoadTo's answer (start left out), <paramref name="used"/> its edgePath.
        /// </summary>
        public static List<Explore> RoadExplore(int start, IList<int> path, IList<int> used, IList<KeyValuePair<int, int>> edges)
        {
            var list = new List<Explore>();
            var seen = new HashSet<long>();
            Action<int, int, bool> add = (e, dir, full) => { if (seen.Add(e * 4L + (dir > 0 ? 1 : 2))) list.Add(new Explore(e, dir, full)); };
            foreach (int e in used) { add(e, 1, true); add(e, -1, true); }
            var through = new List<int> { start };
            for (int i = 0; i + 1 < path.Count; i++) through.Add(path[i]);
            foreach (int at in through)
                for (int e = 0; e < edges.Count; e++)
                {
                    if (edges[e].Key == at) add(e, 1, false);
                    else if (edges[e].Value == at) add(e, -1, false);
                }
            return list;
        }

        static List<int> Path(int start, int target, int[] from, int[] via, out List<int> edgePath)
        {
            var path = new List<int>(); var used = new List<int>();
            for (int n = target; n != start; n = from[n]) { path.Insert(0, n); used.Insert(0, via[n]); }
            edgePath = used;
            return path;
        }

        /// <summary>An area the bot might camp in, as the game's data describes it.</summary>
        public struct CampArea
        {
            public string Name; public bool Allowed; public bool Dungeon; public bool Tags; public bool Revealed;
            public CampArea(string name, bool allowed, bool dungeon, bool tags, bool revealed) { Name = name; Allowed = allowed; Dungeon = dungeon; Tags = tags; Revealed = revealed; }
        }

        /// <summary>Camping is allowed and it is not a dungeon (the camp screen hunts there); for an ambush the area's
        /// data must also name camp encounters (RandomEncounterSettings.Tags).</summary>
        public static bool Fits(CampArea a, bool ambush) { return a.Allowed && !a.Dungeon && (!ambush || a.Tags); }

        /// <summary>Which area to go to: a fitting one whose world-map location is revealed first (the story has shown
        /// it), then by name, so every run takes the same. -1 with <paramref name="why"/> when none fits.</summary>
        public static int PickCampArea(IList<CampArea> areas, bool ambush, string here, out string why)
        {
            why = null;
            int best = -1;
            for (int i = 0; i < areas.Count; i++)
            {
                if (!Fits(areas[i], ambush) || areas[i].Name == here) continue;
                if (best < 0 || (areas[i].Revealed && !areas[best].Revealed)
                    || (areas[i].Revealed == areas[best].Revealed && string.CompareOrdinal(areas[i].Name, areas[best].Name) < 0)) best = i;
            }
            if (best < 0) why = "no world-map location leads to an area where camping is allowed" + (ambush ? " and camp encounters are set" : "") + " (" + areas.Count + " locations with an area looked at)";
            return best;
        }

        /// <summary>What a staged shortcut does next (each "retry" try does one stage): "here" the goal is reached,
        /// "wait" a load it started is still under way, "combat" it cannot leave, "to-map" leave the area for the world map,
        /// "enter" enter the chosen location from the world map, "stopped" the party is travelling on the map.</summary>
        public static string Stage(bool hereFits, bool onMap, bool travelling, bool inCombat, bool waiting)
        {
            if (waiting) return "wait";
            if (hereFits && !onMap) return "here";
            if (onMap) return travelling ? "stopped" : "enter";
            return inCombat ? "combat" : "to-map";
        }

        /// <summary>One character's camp jobs as a line, e.g. "Linzi (Bob): hunts, guard watch 2, 5 spell slots".</summary>
        public static string JobLine(string name, string owner, bool hunts, bool cooks, bool builds, bool special, int watch, int slots)
        {
            var jobs = new List<string>();
            if (hunts) jobs.Add("hunts");
            if (cooks) jobs.Add("cooks");
            if (builds) jobs.Add("builds");
            if (special) jobs.Add("special");
            if (watch > 0) jobs.Add("guard watch " + watch);
            if (jobs.Count == 0) jobs.Add("no job");
            return (name ?? "?") + (string.IsNullOrEmpty(owner) ? "" : " (" + owner + ")") + ": " + string.Join(", ", jobs.ToArray()) + (slots >= 0 ? ", " + slots + " spell slots" : "");
        }

        /// <summary>
        /// The rest the bot's "camp-continue" asks for after the Camp phase (q886 rerun, 2026-12-10). The game's
        /// RestController.StartSleepPhase skips the night's encounter roll (TryRollRandomEncounter) and the rest itself
        /// (RestStatus.ApplyRest = false: no healing, no rations spent) when the rest asked for is shorter than
        /// CampingState.GetMinimumRestTime(true) (IL, 2.1.7b): 8 h plus the camp jobs' extra time plus preparation, and more
        /// when the last camp was under 24 h ago. The camp window's timeline reads that same minimum
        /// (RestCampTimeline.MinimumRestTime). "camp-continue 8" was always below it, so the night never rolled
        /// (camp-watch, rest-encounter, rng-gens: "host camping no" with no attack, the night over in 0.3 s).
        /// Returns the hours to ask for: <paramref name="askedHours"/> (the minimum when 0 or less), raised to the minimum
        /// unless <paramref name="allowShort"/>; <paramref name="note"/> says what was done and whether the night rolls.
        /// </summary>
        public static double RestHours(double askedHours, double minimumHours, bool allowShort, out string note)
        {
            if (minimumHours < 0) minimumHours = 0;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string min = minimumHours.ToString("0.##", inv);
            if (askedHours <= 0) { note = "the game's minimum " + min + " h; the night's roll and the rest follow"; return minimumHours; }
            string asked = askedHours.ToString("0.##", inv);
            if (askedHours >= minimumHours) { note = asked + " h, at least the game's minimum " + min + " h; the night's roll and the rest follow"; return askedHours; }
            if (allowShort) { note = asked + " h, below the game's minimum " + min + " h (short): the game skips the night's roll and the rest"; return askedHours; }
            note = asked + " h asked is below the game's minimum " + min + " h, which skips the night's roll and the rest; asked for " + min + " h instead (add 'short' to keep " + asked + " h)";
            return minimumHours;
        }

        /// <summary>A short fingerprint of job lines (for "expect-same jobs"): the same on every copy with the same camp
        /// state, whatever order the lines came in. Give it lines made without owner and slots (JobLine(name, null, ..., -1)).</summary>
        public static string JobPrint(IEnumerable<string> lines)
        {
            uint h = 2166136261;
            foreach (string line in lines.Where(x => x != null).OrderBy(x => x, StringComparer.Ordinal))
            {
                foreach (char c in line) { h ^= c; h *= 16777619; }
                h ^= '\n'; h *= 16777619;
            }
            return h.ToString("x8");
        }
    }
}
