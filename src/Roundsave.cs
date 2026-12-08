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
