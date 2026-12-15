using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Issue #365 (switch "roundsavehost", opt-in until a game run), game-free. Buffs with a new saving throw every round
    /// (BuffStatusCondition with SaveEachRound, e.g. Hold Person; BuffSaveOrDieEachRound) roll that save on every copy. On
    /// a joined copy the outcome is already carried by the host's corrections: a buff the host's save removed is removed
    /// by MatchBuffs, a death the host's save caused comes with the snapshot's Dead. And a buff MatchBuffs copied has an
    /// empty context (DC 11), so the joined copy's own round save nearly always passes and frees the unit every round.
    /// Here: which round saves a joined copy leaves to the host, and which units the host's corrections cover.
    /// </summary>
    public sealed class Roundsave
    {
        /// <summary>The components (the third is BuffPoisonStatDamage, a poison or disease that saves every round) whose round save may be left to the host.</summary>
        public enum Kind { StatusCondition, SaveOrDie, PoisonStat }

        /// <summary>A unit counts as covered for this long after the last correction that named it.</summary>
        public const double CoveredSeconds = 2.0;
        /// <summary>Entries kept at most; older ones are dropped first (no table that climbs for a whole session, #272).</summary>
        public const int MaxUnits = 512;

        readonly Dictionary<string, double> _seen = new Dictionary<string, double>(StringComparer.Ordinal);
        readonly Dictionary<string, double> _buffs = new Dictionary<string, double>(StringComparer.Ordinal);

        /// <summary>Round saves left to the host so far (by kind), for the log and the bot.</summary>
        public int SkippedStatus, SkippedDie, SkippedPoison;

        /// <summary>Round saves this copy was asked about (the hook ran) and did not leave to the host, with the reason of the latest
        /// one; for the bot's "roundsave-state", so a run says whether the hook never ran or ran and found the unit uncovered.</summary>
        public int Asked, KeptHere;
        public string LastKept = "";

        /// <summary>Why a round save stays here: "" when it is left to the host.</summary>
        public static string WhyKept(bool client, bool hostDecides, bool switchOn, Kind kind, bool saveEachRound, bool buffsCovered, bool seen)
        {
            if (LeaveToHost(client, hostDecides, switchOn, kind, saveEachRound, buffsCovered, seen)) return "";
            if (!client) return "this copy is not a joined copy";
            if (!hostDecides) return "the host does not decide outcomes";
            if (!switchOn) return "switch roundsavehost is off";
            if (kind == Kind.StatusCondition || kind == Kind.PoisonStat) return !saveEachRound ? "the condition does not save each round" : "the host's corrections did not carry this unit's buffs in the last " + CoveredSeconds + " s";
            return "the host's corrections did not name this unit in the last " + CoveredSeconds + " s";
        }

        /// <summary>Client: a correction named this unit (local id) at <paramref name="now"/>; withBuffs: it carried its buffs.</summary>
        public void Note(string unitId, double now, bool withBuffs)
        {
            if (string.IsNullOrEmpty(unitId)) return;
            if (_seen.Count >= MaxUnits && !_seen.ContainsKey(unitId)) Trim(now);
            _seen[unitId] = now;
            if (withBuffs) _buffs[unitId] = now;
            else _buffs.Remove(unitId);
        }

        /// <summary>The host's corrections carry this unit's life state (it was in a correction in the last <see cref="CoveredSeconds"/>).</summary>
        public bool Seen(string unitId, double now) { return Fresh(_seen, unitId, now); }

        /// <summary>The host's corrections carry this unit's buffs.</summary>
        public bool BuffsCovered(string unitId, double now) { return Fresh(_buffs, unitId, now); }

        public int Count { get { return _seen.Count; } }

        public void Reset() { _seen.Clear(); _buffs.Clear(); SkippedStatus = SkippedDie = SkippedPoison = 0; Asked = KeptHere = 0; LastKept = ""; }

        static bool Fresh(Dictionary<string, double> d, string id, double now)
        {
            double at;
            return id != null && d.TryGetValue(id, out at) && now >= at && now - at <= CoveredSeconds;
        }

        void Trim(double now)
        {
            var old = new List<string>();
            foreach (var kv in _seen) if (!(now >= kv.Value && now - kv.Value <= CoveredSeconds)) old.Add(kv.Key);
            foreach (string id in old) { _seen.Remove(id); _buffs.Remove(id); }
            if (_seen.Count < MaxUnits) return;
            // All fresh (a huge fight): drop the oldest half.
            var all = new List<KeyValuePair<string, double>>(_seen);
            all.Sort((a, b) => a.Value != b.Value ? a.Value.CompareTo(b.Value) : string.CompareOrdinal(a.Key, b.Key));
            for (int i = 0; i < all.Count / 2; i++) { _seen.Remove(all[i].Key); _buffs.Remove(all[i].Key); }
        }

        /// <summary>One buff that saves each round, as this copy has it (for the bot's "roundsave-state"; PC rerun 2026-12-15).</summary>
        public static string BuffLine(string buff, string unit, int round, double nextTickSeconds, bool active, bool suppressed)
        {
            return buff + " on " + unit + " (round " + round + (double.IsNaN(nextTickSeconds) ? "" : ", next round in " + nextTickSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s")
                + (active ? "" : ", not active") + (suppressed ? ", suppressed" : "") + ")";
        }

        /// <summary>
        /// What this copy looks like when no round save was asked: PC rerun 2026-12-15 (job rerun-round5, q94663c491001) roundsave
        /// failed with "asked 0 time(s)" after Hold Person landed on the host, and the line could not tell a condition that never
        /// reached this copy from a game that stood still here or a hook that never ran. The verdict names the first of these.
        /// <paramref name="buffs"/>: <see cref="BuffLine"/> of every buff here that saves each round; <paramref name="anyRoundPassed"/>:
        /// one of them counted a round here.
        /// </summary>
        public static string HereLine(bool paused, string mode, bool inCombat, IList<string> buffs, bool anyRoundPassed, int asked)
        {
            int n = buffs == null ? 0 : buffs.Count;
            string verdict;
            if (n == 0) verdict = "no buff that saves each round is on any unit here: the condition never reached this copy (the host's buffs come with its corrections)";
            else if (paused) verdict = "the game is paused here: no round passes, so no round save is due";
            else if (!anyRoundPassed) verdict = "no round has passed here yet for these buffs";
            else if (asked == 0) verdict = "rounds passed here but the hook was never asked (is it installed? see the log's hook lines)";
            else verdict = "rounds passed and the hook was asked; each time the save stayed here (see 'kept here')";
            var shown = new List<string>();
            for (int i = 0; i < n && i < 4; i++) shown.Add(buffs[i]);
            return "here: game " + (paused ? "paused" : "running") + ", mode " + mode + ", " + (inCombat ? "in combat" : "out of combat")
                + "; buffs that save each round here: " + (n == 0 ? "none" : n + " (" + string.Join("; ", shown.ToArray()) + (n > 4 ? "; ..." : "") + ")")
                + "; " + verdict;
        }

        /// <summary>
        /// Whether this copy leaves a round save to the host. Only a joined copy whose host decides outcomes, with the
        /// switch on. A status condition only when it saves each round and the unit's buffs are carried (else the save here
        /// is the only way the buff ends); a save-or-die when the unit's life state is carried.
        /// </summary>
        public static bool LeaveToHost(bool client, bool hostDecides, bool switchOn, Kind kind, bool saveEachRound, bool buffsCovered, bool seen)
        {
            if (!client || !hostDecides || !switchOn) return false;
            if (kind == Kind.StatusCondition || kind == Kind.PoisonStat) return saveEachRound && buffsCovered;   // a poison's save ends or counts down the buff the host's list carries
            return seen;
        }
    }
}
