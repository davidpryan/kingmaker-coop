using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Story keys the joined copy corrects in place from the host's detail, beyond chapter, flags, hours, kingdom and
    /// quests (GameBridge.Repair.cs): who is in the party (story.party), who is in the roster (story.roster) and
    /// character levels (story.levels). Each behind its own opt-in switch. Game-free: the detail's encoding, the
    /// plans (what to change, or why it cannot be done in place) and the counters. GameBridge.Repair.cs reads and
    /// writes the game.
    /// <para>The detail values (all strings, in the repair.data message):</para>
    /// <list type="bullet">
    /// <item>"party" = the host's party (Player.PartyCharacters), unit ids in order, comma-separated; "partyN" = how many.</item>
    /// <item>"r:&lt;unit id&gt;" = "&lt;blueprint guid&gt;|&lt;1 in the party, 0 not&gt;" for each unit of Player.AllCharacters; "roster" = "1".</item>
    /// <item>"lv:&lt;unit id&gt;" = character level for each unit of Player.ControllableCharacters; "levels" = "1".</item>
    /// <item>"lp:&lt;unit id&gt;:&lt;level&gt;" = "&lt;dropPlans 1|0&gt;|&lt;plan json&gt;": a level plan the host applied in this session (PlanBook).</item>
    /// </list>
    /// </summary>
    public static class Storyfix
    {
        public const string PartyKey = "story.party", LevelsKey = "story.levels", RosterKey = "story.roster";

        /// <summary>At most this many companions recruited in place at once; more: the host's save.</summary>
        public const int MaxRecruits = 3;
        /// <summary>At most this many levels replayed in place at once (all characters together); more: the host's save.</summary>
        public const int MaxLevels = 4;

        /// <summary>The opt-in switch for a key, or null when the key has none here.</summary>
        public static string SwitchFor(string key)
        {
            switch (key)
            {
                case PartyKey: return FeatureSwitches.RepairParty;
                case LevelsKey: return FeatureSwitches.RepairLevels;
                case RosterKey: return FeatureSwitches.RepairRoster;
                default: return null;
            }
        }

        /// <summary>The keys of this file whose switches are on (not blocked).</summary>
        public static List<string> KeysOn()
        {
            return new[] { PartyKey, LevelsKey, RosterKey }.Where(k => FeatureSwitches.On(SwitchFor(k))).ToList();
        }

        /// <summary>The order to apply story keys in: the roster first (a recruit must exist before the party can name
        /// it), then the party (the level sum counts the party), then levels, then the rest as given.</summary>
        public static List<string> ApplyOrder(IEnumerable<string> keys)
        {
            var list = (keys ?? Enumerable.Empty<string>()).Distinct().ToList();
            Func<string, int> rank = k => k == RosterKey ? 0 : k == PartyKey ? 1 : k == LevelsKey ? 2 : 3;
            return list.Select((k, i) => new { k, i }).OrderBy(x => rank(x.k)).ThenBy(x => x.i).Select(x => x.k).ToList();
        }

        static readonly char[] Comma = { ',' };

        public static List<string> SplitIds(string text)
        {
            return (text ?? "").Split(Comma, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
        }

        // ---------------------------------------------------------------- party

        /// <summary>The host's party: "party" and "partyN" (so an empty list is told from a missing one).</summary>
        public static void PutParty(Dictionary<string, string> d, IEnumerable<string> ids)
        {
            var list = (ids ?? Enumerable.Empty<string>()).ToList();
            d["party"] = string.Join(",", list.ToArray());
            d["partyN"] = list.Count.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>The host's party from the detail, or null (why) when it is missing or does not read.</summary>
        public static List<string> ReadParty(Dictionary<string, string> v, out string why)
        {
            why = null;
            string text, n; int count;
            if (v == null || !v.TryGetValue("party", out text) || !v.TryGetValue("partyN", out n) || !int.TryParse(n, NumberStyles.Integer, CultureInfo.InvariantCulture, out count))
            { why = "no party in the host's detail"; return null; }
            List<string> ids = SplitIds(text);
            if (ids.Count != count) { why = "the host's party list does not read (" + ids.Count + " of " + count + ")"; return null; }
            if (ids.Count == 0 || ids.Count > 6) { why = "the host's party has " + ids.Count + " characters"; return null; }
            return ids;
        }

        // ---------------------------------------------------------------- roster

        public struct RosterEntry { public string Id, Blueprint; public bool InParty; }

        public static void PutRoster(Dictionary<string, string> d, IEnumerable<RosterEntry> units)
        {
            d["roster"] = "1";
            foreach (RosterEntry u in units ?? Enumerable.Empty<RosterEntry>())
                if (!string.IsNullOrEmpty(u.Id)) d["r:" + u.Id] = (u.Blueprint ?? "") + "|" + (u.InParty ? "1" : "0");
        }

        public static List<RosterEntry> ReadRoster(Dictionary<string, string> v, out string why)
        {
            why = null;
            if (v == null || !v.ContainsKey("roster")) { why = "no roster in the host's detail"; return null; }
            var list = new List<RosterEntry>();
            foreach (var kv in v)
            {
                if (!kv.Key.StartsWith("r:", StringComparison.Ordinal)) continue;
                string[] p = (kv.Value ?? "").Split('|');
                if (p.Length != 2 || p[0].Length == 0) { why = "a roster entry does not read (" + kv.Key + ")"; return null; }
                list.Add(new RosterEntry { Id = kv.Key.Substring(2), Blueprint = p[0], InParty = p[1] == "1" });
            }
            return list.OrderBy(e => e.Id, StringComparer.Ordinal).ToList();
        }

        /// <summary>Where a unit with a given id is on this copy, as far as the roster repair cares.</summary>
        public enum Where { Missing, Roster, Lost }

        public sealed class RosterPlan
        {
            /// <summary>Null when the plan can be applied (possibly with nothing to do); else why not.</summary>
            public string Why;
            /// <summary>Units to recruit, by id (each is on this copy's lost list, ExCompanions, with the host's blueprint).</summary>
            public List<RosterEntry> Recruit = new List<RosterEntry>();
        }

        /// <param name="host">The host's roster.</param>
        /// <param name="here">This copy's roster (Player.AllCharacters), ids.</param>
        /// <param name="lostBlueprint">The blueprint guid of the unit with this id on this copy's lost list (ExCompanions), or null.</param>
        /// <param name="lostOfBlueprint">How many units of this blueprint are on this copy's lost list (the game's recruit takes
        /// the single one; with two it throws).</param>
        public static RosterPlan PlanRoster(List<RosterEntry> host, ICollection<string> here, Func<string, string> lostBlueprint, Func<string, int> lostOfBlueprint)
        {
            var plan = new RosterPlan();
            if (host == null) { plan.Why = "no roster from the host"; return plan; }
            var hostIds = new HashSet<string>(host.Select(e => e.Id), StringComparer.Ordinal);
            List<string> extra = (here ?? new List<string>()).Where(id => !hostIds.Contains(id)).OrderBy(id => id, StringComparer.Ordinal).ToList();
#if COOP_MUT
            if (Mut.On("storyfix_extra_companion_ok")) extra.Clear();
#endif
            if (extra.Count > 0)
            {
                // A companion that left on the host but is still here: the game's way out (Unrecruit, a death, a story
                // removal) runs story actions this copy cannot repeat safely. The host's save brings it.
                plan.Why = extra.Count + " companion(s) here that the host's roster does not have (" + string.Join(",", extra.Take(3).ToArray()) + ")";
                return plan;
            }
            var hereSet = new HashSet<string>(here ?? new List<string>(), StringComparer.Ordinal);
            foreach (RosterEntry e in host)
            {
                if (hereSet.Contains(e.Id)) continue;
                string bp = lostBlueprint(e.Id);
                if (bp == null)
                {
                    // Not made here, or made with another id (the game's recruit of an NPC who is not on the lost list
                    // makes a new unit with a new random id, EntityCreationController.ChangeUnitBlueprint).
                    plan.Why = "the host's companion " + e.Id + " is not on this copy's lost list (not made here, or made with another id)";
                    return plan;
                }
                if (bp != e.Blueprint) { plan.Why = "the companion " + e.Id + " has another blueprint here (" + bp + ") than on the host (" + e.Blueprint + ")"; return plan; }
#if COOP_MUT
                if (!Mut.On("storyfix_lost_twice_ok"))
#endif
                if (lostOfBlueprint(bp) != 1) { plan.Why = "this copy's lost list has " + lostOfBlueprint(bp) + " companions of blueprint " + bp + " (the game's recruit takes exactly one)"; return plan; }
                plan.Recruit.Add(e);
            }
            if (plan.Recruit.Count > MaxRecruits) { plan.Why = plan.Recruit.Count + " companions to recruit (more than " + MaxRecruits + ")"; plan.Recruit.Clear(); }
            return plan;
        }

        // ---------------------------------------------------------------- levels

        public static void PutLevels(Dictionary<string, string> d, IEnumerable<KeyValuePair<string, int>> levels)
        {
            d["levels"] = "1";
            foreach (var kv in levels ?? Enumerable.Empty<KeyValuePair<string, int>>())
                if (!string.IsNullOrEmpty(kv.Key)) d["lv:" + kv.Key] = kv.Value.ToString(CultureInfo.InvariantCulture);
        }

        public static Dictionary<string, int> ReadLevels(Dictionary<string, string> v, out string why)
        {
            why = null;
            if (v == null || !v.ContainsKey("levels")) { why = "no levels in the host's detail"; return null; }
            var d = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var kv in v)
            {
                if (!kv.Key.StartsWith("lv:", StringComparison.Ordinal)) continue;
                int n;
                if (!int.TryParse(kv.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) || n < 0 || n > 40) { why = "a level entry does not read (" + kv.Key + ")"; return null; }
                d[kv.Key.Substring(3)] = n;
            }
            return d;
        }

        public static string PlanKey(string unitId, int level) { return "lp:" + unitId + ":" + level.ToString(CultureInfo.InvariantCulture); }

        /// <summary>A plan from the detail: json and dropPlans, or null when the host sent none for this unit and level.</summary>
        public static string ReadPlan(Dictionary<string, string> v, string unitId, int level, out bool dropPlans)
        {
            dropPlans = false;
            string text;
            if (v == null || !v.TryGetValue(PlanKey(unitId, level), out text) || text == null || text.Length < 3 || text[1] != '|') return null;
            dropPlans = text[0] == '1';
            return text.Substring(2);
        }

        public struct LevelStep { public string Id; public int From, To; }

        public sealed class LevelsPlan
        {
            public string Why;
            public List<LevelStep> Steps = new List<LevelStep>();
        }

        /// <param name="host">The host's levels of its controllable characters.</param>
        /// <param name="levelHere">This copy's level of the unit with that id, or -1 when it is not on this copy.</param>
        /// <param name="hasPlan">Whether the host's detail carries the plan for that unit and level.</param>
        /// <param name="awaitingHost">Level-ups made here that the host has not answered yet.</param>
        public static LevelsPlan PlanLevels(Dictionary<string, int> host, Func<string, int> levelHere, Func<string, int, bool> hasPlan, int awaitingHost)
        {
            var plan = new LevelsPlan();
            if (host == null) { plan.Why = "no levels from the host"; return plan; }
#if COOP_MUT
            if (!Mut.On("storyfix_levels_while_awaiting"))
#endif
            if (awaitingHost > 0) { plan.Why = awaitingHost + " level-up(s) made here still wait for the host's answer"; return plan; }
            int total = 0;
            foreach (var kv in host.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                int here = levelHere(kv.Key);
                if (here < 0) continue;   // not on this copy: the roster repair (or the host's save) brings it
                if (here == kv.Value) continue;
#if COOP_MUT
                if (!Mut.On("storyfix_level_down"))
#endif
                if (here > kv.Value) { plan.Why = "a character is level " + here + " here but " + kv.Value + " on the host (a level cannot be taken back in place)"; plan.Steps.Clear(); return plan; }
#if COOP_MUT
                if (Mut.On("storyfix_plan_last_level_only")) { if (!hasPlan(kv.Key, kv.Value)) { plan.Why = "no plan"; plan.Steps.Clear(); return plan; } plan.Steps.Add(new LevelStep { Id = kv.Key, From = here, To = kv.Value }); total += kv.Value - here; continue; }
#endif
                for (int l = here + 1; l <= kv.Value; l++)
                    if (!hasPlan(kv.Key, l)) { plan.Why = "the host has no record of the level-up of " + kv.Key + " to " + l + " (made before this session, or not by the level-up window)"; plan.Steps.Clear(); return plan; }
                plan.Steps.Add(new LevelStep { Id = kv.Key, From = here, To = kv.Value });
                total += kv.Value - here;
            }
            if (total > MaxLevels) { plan.Why = total + " levels apart (more than " + MaxLevels + ")"; plan.Steps.Clear(); }
            return plan;
        }

        /// <summary>
        /// Host: the level plans it applied in this session (its own level-ups and the ones it took from joined
        /// players), kept so a joined copy that missed one can replay it. A few per character, newest kept.
        /// </summary>
        public sealed class PlanBook
        {
            public const int PerUnit = 4, MaxUnits = 24;
            readonly Dictionary<string, SortedDictionary<int, string>> _plans = new Dictionary<string, SortedDictionary<int, string>>(StringComparer.Ordinal);
            readonly List<string> _order = new List<string>();

            public int Count { get { return _plans.Values.Sum(p => p.Count); } }

            public void Record(string unitId, int level, bool dropPlans, string json)
            {
                if (string.IsNullOrEmpty(unitId) || string.IsNullOrEmpty(json) || level < 1) return;
                SortedDictionary<int, string> p;
                if (!_plans.TryGetValue(unitId, out p))
                {
                    if (_plans.Count >= MaxUnits) { _plans.Remove(_order[0]); _order.RemoveAt(0); }
                    p = new SortedDictionary<int, string>(); _plans[unitId] = p; _order.Add(unitId);
                }
                foreach (int higher in p.Keys.Where(l => l >= level).ToList()) p.Remove(higher);   // a level taken again (a reload): the new one counts
                p[level] = (dropPlans ? "1" : "0") + "|" + json;
                while (p.Count > PerUnit) p.Remove(p.Keys.First());
            }

            /// <summary>Puts the plans of these units into the detail.</summary>
            public void PutPlans(Dictionary<string, string> d, IEnumerable<string> unitIds)
            {
                foreach (string id in unitIds ?? Enumerable.Empty<string>())
                {
                    SortedDictionary<int, string> p;
                    if (id == null || !_plans.TryGetValue(id, out p)) continue;
                    foreach (var kv in p) d[PlanKey(id, kv.Key)] = kv.Value;
                }
            }

            public void Clear() { _plans.Clear(); _order.Clear(); }
        }

        // ---------------------------------------------------------------- counters

        /// <summary>
        /// Client: per story key, how often a correction in place was asked for (tried), applied (done), and how often
        /// the key ended in asking for the host's whole save (fell back). Every story key is counted, so the counts
        /// also show which keys still cost saves.
        /// </summary>
        public sealed class Counts
        {
            readonly Dictionary<string, int[]> _n = new Dictionary<string, int[]>(StringComparer.Ordinal);

            int[] Of(string key) { int[] a; if (!_n.TryGetValue(key, out a)) { a = new int[3]; _n[key] = a; } return a; }

            public void Tried(IEnumerable<string> keys) { foreach (string k in keys ?? Enumerable.Empty<string>()) Of(k)[0]++; }
            public void Done(IEnumerable<string> keys) { foreach (string k in keys ?? Enumerable.Empty<string>()) Of(k)[1]++; }
            public void FellBack(IEnumerable<string> keys) { foreach (string k in keys ?? Enumerable.Empty<string>()) Of(k)[2]++; }

            public int TriedOf(string key) { int[] a; return _n.TryGetValue(key, out a) ? a[0] : 0; }
            public int DoneOf(string key) { int[] a; return _n.TryGetValue(key, out a) ? a[1] : 0; }
            public int FellBackOf(string key) { int[] a; return _n.TryGetValue(key, out a) ? a[2] : 0; }

            public void Clear() { _n.Clear(); }

            /// <summary>"storyfix.&lt;key without story.&gt;.tried|done|fallback" for the bot's METRICS.</summary>
            public Dictionary<string, double> Metrics()
            {
                var m = new Dictionary<string, double>(StringComparer.Ordinal);
                foreach (var kv in _n)
                {
                    string k = "storyfix." + (kv.Key.StartsWith("story.", StringComparison.Ordinal) ? kv.Key.Substring(6) : kv.Key);
                    m[k + ".tried"] = kv.Value[0]; m[k + ".done"] = kv.Value[1]; m[k + ".fallback"] = kv.Value[2];
                }
                return m;
            }

            /// <summary>One line for the log: "story.party 2/2/0, ..." (tried/done/fell back).</summary>
            public string Line()
            {
                if (_n.Count == 0) return "none";
                return string.Join(", ", _n.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + " " + kv.Value[0] + "/" + kv.Value[1] + "/" + kv.Value[2]).ToArray());
            }
        }
    }
}
