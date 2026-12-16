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
    /// <item>"r:&lt;unit id&gt;" = "&lt;blueprint guid&gt;|&lt;1 in the party, 0 not&gt;|&lt;1 on the lost list, 0 not&gt;|&lt;1 a pet, 0 not&gt;" for each
    /// unit of Player.AllCharacters (which keeps the lost ones, ExCompanions); "roster" = "1". (Two fields: read as not lost, no pet.)</item>
    /// <item>"ctl" = the host's Player.ControllableCharacters (the list story.party is made from), unit ids, comma-separated;
    /// "ctlN" = how many. Sent with story.party and story.levels so the joined copy can check its result.</item>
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

        /// <summary>
        /// One unit's part of story.roster: its id, marked when it is on the lost list (ExCompanions, or a pet whose
        /// master is). Player.AllCharacters keeps lost companions (2.1.7b IL, Player.AddCharacterToLists adds every
        /// unit to m_AllCharacters and only leaves the lost ones out of m_ControllableCharacters), so a roster made of
        /// ids alone did not change when a companion left the story's way (game run 2026-12-02, repair-roster).
        /// </summary>
        public static string RosterToken(string id, bool lost) { return lost ? id + "~lost" : id; }

        public struct RosterEntry { public string Id, Blueprint; public bool InParty, Lost, Pet; }

        public static void PutRoster(Dictionary<string, string> d, IEnumerable<RosterEntry> units)
        {
            d["roster"] = "1";
            foreach (RosterEntry u in units ?? Enumerable.Empty<RosterEntry>())
                if (!string.IsNullOrEmpty(u.Id)) d["r:" + u.Id] = (u.Blueprint ?? "") + "|" + (u.InParty ? "1" : "0") + "|" + (u.Lost ? "1" : "0") + "|" + (u.Pet ? "1" : "0");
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
                if ((p.Length != 2 && p.Length != 4) || p[0].Length == 0) { why = "a roster entry does not read (" + kv.Key + ")"; return null; }
                list.Add(new RosterEntry { Id = kv.Key.Substring(2), Blueprint = p[0], InParty = p[1] == "1", Lost = p.Length == 4 && p[2] == "1", Pet = p.Length == 4 && p[3] == "1" });
            }
            return list.OrderBy(e => e.Id, StringComparer.Ordinal).ToList();
        }

        public sealed class RosterPlan
        {
            /// <summary>Null when the plan can be applied (possibly with nothing to do); else why not.</summary>
            public string Why;
            /// <summary>Units to recruit, by id (each is on this copy's lost list, ExCompanions, with the host's blueprint).</summary>
            public List<RosterEntry> Recruit = new List<RosterEntry>();
            /// <summary>Units to put back on this copy's lost list, by id: in the host's party and lost there, which its save
            /// cannot carry (src/Lostmark.cs).</summary>
            public List<string> Mark = new List<string>();
        }

        /// <param name="host">The host's roster (Player.AllCharacters, lost ones marked).</param>
        /// <param name="here">This copy's roster, the same way (Blueprint and Lost matter).</param>
        /// <param name="lostOfBlueprint">How many units of this blueprint are on this copy's lost list (the game's recruit takes
        /// the single one; with two it throws).</param>
        /// <remarks>Pets are left out: a pet is lost or not with its master (Player.AddCharacterToLists looks at the master).</remarks>
        public static RosterPlan PlanRoster(List<RosterEntry> host, List<RosterEntry> here, Func<string, int> lostOfBlueprint)
        {
            var plan = new RosterPlan();
            if (host == null) { plan.Why = "no roster from the host"; return plan; }
            var hostById = new Dictionary<string, RosterEntry>(StringComparer.Ordinal);
            foreach (RosterEntry e in host) hostById[e.Id] = e;
            var hereById = new Dictionary<string, RosterEntry>(StringComparer.Ordinal);
            foreach (RosterEntry e in here ?? new List<RosterEntry>()) hereById[e.Id] = e;
            // A companion that left on the host (gone from its roster, or on its lost list) but is still here: the game's
            // way out (Unrecruit, a death, a story removal) runs story actions this copy cannot repeat safely. The host's
            // save brings it.
            // Except one the host has in its party and lost: its save cannot carry the mark (Player.PostLoad), so it is put
            // back here (src/Lostmark.cs).
            plan.Mark = Lostmark.ToMark(host, here);
            var marked = new HashSet<string>(plan.Mark, StringComparer.Ordinal);
            List<string> extra = hereById.Values.Where(e => !e.Pet && !e.Lost && !marked.Contains(e.Id) && (!hostById.ContainsKey(e.Id) || hostById[e.Id].Lost))
                .Select(e => e.Id).OrderBy(id => id, StringComparer.Ordinal).ToList();
#if COOP_MUT
            if (Mut.On("storyfix_extra_companion_ok")) extra.Clear();
#endif
            if (extra.Count > 0)
            {
                plan.Why = extra.Count + " companion(s) here that the host's roster does not have or has lost (" + string.Join(",", extra.Take(3).ToArray()) + ")";
                plan.Mark.Clear();
                return plan;
            }
            foreach (RosterEntry e in host.OrderBy(x => x.Id, StringComparer.Ordinal))
            {
                if (e.Pet) continue;
                RosterEntry mine;
                bool known = hereById.TryGetValue(e.Id, out mine);
                if (e.Lost)
                {
                    if (!known) { plan.Why = "the host's lost companion " + e.Id + " was never made here"; return plan; }
                    continue;   // lost on both
                }
                if (known && !mine.Lost) continue;   // in the roster on both
                if (!known)
                {
                    // Not made here, or made with another id (the game's recruit of an NPC who is not on the lost list
                    // makes a new unit with a new random id, EntityCreationController.ChangeUnitBlueprint).
                    plan.Why = "the host's companion " + e.Id + " is not on this copy's lost list (not made here, or made with another id)";
                    return plan;
                }
                if (mine.Blueprint != e.Blueprint) { plan.Why = "the companion " + e.Id + " has another blueprint here (" + mine.Blueprint + ") than on the host (" + e.Blueprint + ")"; return plan; }
                int n = lostOfBlueprint(mine.Blueprint);
#if COOP_MUT
                if (Mut.On("storyfix_lost_twice_ok")) n = 1;
#endif
                if (n != 1) { plan.Why = "this copy's lost list has " + n + " companions of blueprint " + mine.Blueprint + " (the game's recruit takes exactly one)"; return plan; }
                plan.Recruit.Add(e);
            }
            if (plan.Recruit.Count > MaxRecruits) { plan.Why = plan.Recruit.Count + " companions to recruit (more than " + MaxRecruits + ")"; plan.Recruit.Clear(); }
            return plan;
        }

        // ---------------------------------------------------------------- what is in play (story.party)

        /// <summary>The host's Player.ControllableCharacters: "ctl" and "ctlN".</summary>
        public static void PutControllable(Dictionary<string, string> d, IEnumerable<string> ids)
        {
            var list = (ids ?? Enumerable.Empty<string>()).ToList();
            d["ctl"] = string.Join(",", list.ToArray());
            d["ctlN"] = list.Count.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>The host's controllable characters from the detail, or null when it sent none (an older host).</summary>
        public static List<string> ReadControllable(Dictionary<string, string> v)
        {
            string text, n; int count;
            if (v == null || !v.TryGetValue("ctl", out text) || !v.TryGetValue("ctlN", out n) || !int.TryParse(n, NumberStyles.Integer, CultureInfo.InvariantCulture, out count)) return null;
            List<string> ids = SplitIds(text);
            return ids.Count == count ? ids : null;
        }

        /// <summary>
        /// After a repair: null when this copy has in play (ControllableCharacters) exactly the host's characters, else
        /// what is still different, named (with <paramref name="name"/>, which may return null).
        /// </summary>
        public static string InPlayLeft(ICollection<string> host, ICollection<string> here, Func<string, string> name)
        {
            if (host == null) return null;
            var h = new HashSet<string>(host, StringComparer.Ordinal);
            var m = new HashSet<string>(here ?? new List<string>(), StringComparer.Ordinal);
            Func<string, string> nm = id => { string n = name == null ? null : name(id); return string.IsNullOrEmpty(n) ? id : n; };
            var missing = h.Where(id => !m.Contains(id)).OrderBy(id => id, StringComparer.Ordinal).Select(nm).ToList();
            var extra = m.Where(id => !h.Contains(id)).OrderBy(id => id, StringComparer.Ordinal).Select(nm).ToList();
            if (missing.Count == 0 && extra.Count == 0) return null;
            var parts = new List<string>();
            if (missing.Count > 0) parts.Add("not in play here: " + string.Join(", ", missing.ToArray()));
            if (extra.Count > 0) parts.Add("in play here only: " + string.Join(", ", extra.ToArray()));
            return string.Join("; ", parts.ToArray());
        }

        /// <summary>Why this copy cannot take the host's party list as it is, or null. <paramref name="lostHere"/>: the unit is on
        /// this copy's lost list (ExCompanions): Player.ReInitPartyCharacters would put it in PartyCharacters while the
        /// game keeps it out of play (2.1.7b IL, Player.AddCharacterToLists), so the party would look right and story.party
        /// would still differ (game run 2026-12-02). <paramref name="detachedHere"/>: the same for a detached unit.</summary>
        public static string PartyBlocked(IEnumerable<string> wanted, Func<string, bool> lostHere, Func<string, bool> detachedHere, Func<string, string> name)
        {
            foreach (string id in wanted ?? Enumerable.Empty<string>())
            {
                string n = name == null ? null : name(id);
                if (string.IsNullOrEmpty(n)) n = id;
                if (lostHere != null && lostHere(id)) return n + " is on this copy's lost list (story.roster: the roster repair or the host's save brings it back)";
                if (detachedHere != null && detachedHere(id)) return n + " is detached from the party here";
            }
            return null;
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
        /// <param name="levelHere">This copy's level of the unit with that id, or -1 when it is not in play on this copy (not one
        /// of its ControllableCharacters, the list story.levels sums).</param>
        /// <param name="hasPlan">Whether the host's detail carries the plan for that unit and level.</param>
        /// <param name="awaitingHost">Level-ups made here that the host has not answered yet.</param>
        /// <param name="isPet">Whether the unit with that id is an animal companion here (may be null). A pet is in
        /// ControllableCharacters, so story.levels counts it, but nobody levels it in the window: the game grows it from its
        /// master's level whenever the master's facts are turned on again (2.1.7b IL: AddPet.OnFactActivate -> TryUpdatePet ->
        /// TryLevelUpPet, by the difference to the table level, so never twice), which the master's replay does. The host
        /// has no plan for it, so a pet behind the host is left to its master's replay (LevelsLeft judges it afterwards)
        /// instead of refusing the whole repair.</param>
        public static LevelsPlan PlanLevels(Dictionary<string, int> host, Func<string, int> levelHere, Func<string, int, bool> hasPlan, int awaitingHost, Func<string, bool> isPet = null)
        {
            var plan = new LevelsPlan();
            if (host == null) { plan.Why = "no levels from the host"; return plan; }
#if COOP_MUT
            if (!Mut.On("storyfix_levels_while_awaiting"))
#endif
            if (awaitingHost > 0) { plan.Why = awaitingHost + " level-up(s) made here still wait for the host's answer"; return plan; }
            int total = 0;
            var notHere = new List<string>();
            foreach (var kv in host.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                int here = levelHere(kv.Key);
                if (here < 0) { notHere.Add(kv.Key); continue; }
                if (here == kv.Value) continue;
                if (here < kv.Value && isPet != null && isPet(kv.Key)) continue;   // grows with its master's replay (see isPet)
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
            if (notHere.Count > 0)
            {
                // story.levels sums the characters in play; one the host has in play and this copy has not (lost, out of
                // the game, never made) cannot be levelled here, and the sum would stay different (game run 2026-12-02:
                // "done" with nothing replayed). The party or roster repair runs first and may bring it.
                plan.Why = notHere.Count + " of the host's characters not in play here (" + string.Join(",", notHere.Take(3).ToArray()) + "); the party or roster repair, or the host's save, brings them";
                plan.Steps.Clear(); return plan;
            }
            if (total > MaxLevels) { plan.Why = total + " levels apart (more than " + MaxLevels + ")"; plan.Steps.Clear(); }
            return plan;
        }

        /// <summary>After a replay: null when every character the host has in play has the host's level here and this copy
        /// has no other character in play, else what is left.</summary>
        public static string LevelsLeft(Dictionary<string, int> host, Dictionary<string, int> here, Func<string, string> name)
        {
            if (host == null) return null;
            here = here ?? new Dictionary<string, int>();
            Func<string, string> nm = id => { string n = name == null ? null : name(id); return string.IsNullOrEmpty(n) ? id : n; };
            var left = new List<string>();
            foreach (var kv in host.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                int l;
                if (!here.TryGetValue(kv.Key, out l)) left.Add(nm(kv.Key) + " not in play here (host level " + kv.Value + ")");
                else if (l != kv.Value) left.Add(nm(kv.Key) + " level " + l + " here, " + kv.Value + " on the host");
            }
            foreach (var kv in here.Where(kv => !host.ContainsKey(kv.Key)).OrderBy(kv => kv.Key, StringComparer.Ordinal)) left.Add(nm(kv.Key) + " in play here only (level " + kv.Value + ")");
            return left.Count == 0 ? null : string.Join("; ", left.ToArray());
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
        /// Client: per story key, how often a correction in place was asked for (tried), applied by the game layer
        /// (applied), found in step afterwards (done: only a correction the state check confirmed counts), found still
        /// different afterwards (unverified), and how often the key ended in asking for the host's whole save (fell
        /// back). Every story key is counted, so the counts also show which keys still cost saves.
        /// </summary>
        public sealed class Counts
        {
            const int T = 0, D = 1, F = 2, A = 3, U = 4;
            readonly Dictionary<string, int[]> _n = new Dictionary<string, int[]>(StringComparer.Ordinal);

            int[] Of(string key) { int[] a; if (!_n.TryGetValue(key, out a)) { a = new int[5]; _n[key] = a; } return a; }
            void Add(IEnumerable<string> keys, int i) { foreach (string k in keys ?? Enumerable.Empty<string>()) Of(k)[i]++; }
            int Get(string key, int i) { int[] a; return _n.TryGetValue(key, out a) ? a[i] : 0; }

            public void Tried(IEnumerable<string> keys) { Add(keys, T); }
            /// <summary>The game layer applied the host's detail without refusing (not yet known to have worked).</summary>
            public void Applied(IEnumerable<string> keys) { Add(keys, A); }
            /// <summary>A correction the state check found in step afterwards.</summary>
            public void Done(IEnumerable<string> keys) { Add(keys, D); }
            /// <summary>A correction applied, yet the key still differed afterwards.</summary>
            public void Unverified(IEnumerable<string> keys) { Add(keys, U); }
            public void FellBack(IEnumerable<string> keys) { Add(keys, F); }

            public int TriedOf(string key) { return Get(key, T); }
            public int AppliedOf(string key) { return Get(key, A); }
            public int DoneOf(string key) { return Get(key, D); }
            public int UnverifiedOf(string key) { return Get(key, U); }
            public int FellBackOf(string key) { return Get(key, F); }

            public void Clear() { _n.Clear(); _mark = null; }

            Dictionary<string, int[]> _mark;

            /// <summary>Run A on 0.9.4: the bot's storyfix-done read counts from the whole session, so a repair made by an
            /// earlier scenario passed the next one's check at once. The bot marks the counts at each scenario's start
            /// and reads <see cref="SinceMark"/>; the totals (Metrics, Line) are unchanged.</summary>
            public void Mark() { _mark = _n.ToDictionary(kv => kv.Key, kv => (int[])kv.Value.Clone(), StringComparer.Ordinal); }

            /// <summary>The counts made since the last <see cref="Mark"/> (all of them before the first).</summary>
            public Counts SinceMark()
            {
                var c = new Counts();
                foreach (var kv in _n)
                {
                    int[] m;
                    int[] a = (int[])kv.Value.Clone();
                    if (_mark != null && _mark.TryGetValue(kv.Key, out m)) for (int i = 0; i < a.Length; i++) a[i] -= m[i];
                    if (a.Any(x => x != 0)) c._n[kv.Key] = a;
                }
                return c;
            }

            /// <summary>"storyfix.&lt;key without story.&gt;.tried|applied|done|unverified|fallback" for the bot's METRICS.</summary>
            public Dictionary<string, double> Metrics()
            {
                var m = new Dictionary<string, double>(StringComparer.Ordinal);
                foreach (var kv in _n)
                {
                    string k = "storyfix." + (kv.Key.StartsWith("story.", StringComparison.Ordinal) ? kv.Key.Substring(6) : kv.Key);
                    m[k + ".tried"] = kv.Value[T]; m[k + ".applied"] = kv.Value[A]; m[k + ".done"] = kv.Value[D];
                    m[k + ".unverified"] = kv.Value[U]; m[k + ".fallback"] = kv.Value[F];
                }
                return m;
            }

            /// <summary>One line for the log: "story.party 2/2/0, ..." (tried/done/fell back), with "(applied a, still
            /// differed u)" after a key whose applied corrections were not all confirmed.</summary>
            public string Line()
            {
                if (_n.Count == 0) return "none";
                return string.Join(", ", _n.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + " " + kv.Value[T] + "/" + kv.Value[D] + "/" + kv.Value[F]
                    + (kv.Value[U] > 0 || kv.Value[A] != kv.Value[D] ? " (applied " + kv.Value[A] + ", still differed " + kv.Value[U] + ")" : "")).ToArray());
            }
        }
    }
}
