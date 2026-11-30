using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "flagsig" part (issue #20). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // The story-flag trace ("Story flag set/changed/gone" lines) ran every frame on every copy, solo too: a new
    // name-keyed dictionary of every unlocked flag and one engine name read (a new string) per flag, per frame. The
    // state check's "story.flags" key sorted and joined every flag again once a second. Both now first take
    // Flagsig.Of (src/Flagsig.cs) over the game's own dictionary (Player.UnlockableFlags.UnlockedFlags, the live
    // Dictionary<BlueprintUnlockableFlag,int>): no allocation, no engine call. Only when it differs from last time is
    // the old work done (names are read only for the lines actually logged). The log lines and the digest value are
    // the same as before. The trace takes the signature when the flag count changes, else twice a second (a changed
    // value is logged up to 0.5 s later than before); the digest takes it on each state check (once a second).
    public partial class GameBridge
    {
        FlagsigWatch _flagsigTrace;
        object _flagsSeenBox;   // typed object: a feature-only game type stays out of GameBridge's own fields (#5, #93, tools/coretypes)
        Dictionary<BlueprintUnlockableFlag, int> _flagsSeen
        {
            get
            {
                var seen = _flagsSeenBox as Dictionary<BlueprintUnlockableFlag, int>;
                if (seen == null) _flagsSeenBox = seen = new Dictionary<BlueprintUnlockableFlag, int>();
                return seen;
            }
        }
        bool _flagsSeenFilled;
        int _flagsigCount = -1;
        float _flagsigAt;
        const float FlagsigTraceSeconds = 0.5f;

        /// <summary>Logs every story flag that appears or changes, by name, so two copies' logs can be compared.
        /// Called every frame; allocates nothing while the flags are unchanged. A changed value is logged within half a
        /// second, a flag set or gone in the same frame.</summary>
        void TraceFlags()
        {
            Dictionary<BlueprintUnlockableFlag, int> now = Game.Instance.Player.UnlockableFlags.UnlockedFlags;
            if (now == null) return;
            // Walking the dictionary costs ~12-30 ns per flag on Mono (measured off the game), so the full signature is
            // taken twice a second, or at once when the number of flags changed (a set or gone flag: free to see).
            float at = Time.realtimeSinceStartup;
            if (now.Count == _flagsigCount && at - _flagsigAt < FlagsigTraceSeconds && at >= _flagsigAt) return;
            _flagsigCount = now.Count;
            _flagsigAt = at;
            if (!_flagsigTrace.Changed(Flagsig.Of(now))) return;
            if (_flagsSeenFilled)
            {
                foreach (var kv in now)
                {
                    if (kv.Key == null) continue;
                    int old;
                    if (!_flagsSeen.TryGetValue(kv.Key, out old)) Log("Story flag set: " + FlagsigName(kv.Key) + "=" + kv.Value);
                    else if (old != kv.Value) Log("Story flag changed: " + FlagsigName(kv.Key) + " " + old + " -> " + kv.Value);
                }
                foreach (var kv in _flagsSeen) if (!now.ContainsKey(kv.Key)) Log("Story flag gone: " + FlagsigName(kv.Key));
            }
            _flagsSeen.Clear();
            foreach (var kv in now) if (kv.Key != null) _flagsSeen[kv.Key] = kv.Value;
            _flagsSeenFilled = true;
        }

        static string FlagsigName(BlueprintUnlockableFlag flag)
        {
            try { return flag.name; } catch (Exception) { return flag.AssetGuid; }
        }

        // ---- issue #155: the other once-a-second rebuilds, behind signatures in the same way
        //
        // Each value below is byte for byte what GetDigest/GetFlags built before; only the rebuilding is skipped
        // while a signature of its inputs is unchanged, so two copies on different builds still agree.

        int _flagsigApplies;

        /// <summary>IGame: changes whenever GetFlags would return something else: the unlocked flags' signature, and a
        /// count of ApplyFlags calls (the only place the client's missing-blueprint additions change). 0: not known.</summary>
        public long FlagsSignature
        {
            get
            {
                try
                {
                    Dictionary<BlueprintUnlockableFlag, int> unlocked = Game.Instance.Player.UnlockableFlags.UnlockedFlags;
                    if (unlocked == null) return 0;
                    long sig = Flagsig.Of(unlocked) ^ (long)Flagsig.Mix((ulong)_flagsigApplies + 1);
                    return sig == 0 ? 1 : sig;
                }
                catch (Exception) { return 0; }
            }
        }

        long _quietItemsSig; string _quietItemsPrint;

        /// <summary>The state check's "items.print" (the fingerprint of every "guid:count", sorted).</summary>
        string QuietItemsPrint(Dictionary<string, int> items)
        {
            long sig = Flagsig.OfCounts(items);
            if (_quietItemsPrint == null || sig != _quietItemsSig)
            {
                _quietItemsPrint = Fingerprint(items.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + ":" + kv.Value));
                _quietItemsSig = sig;
            }
            return _quietItemsPrint;
        }

        long _quietQuestsSig; string _quietQuestsPrint;

        /// <summary>The state check's "story.quests" (count and fingerprint of every quest's and objective's
        /// "guid=state", sorted). The signature folds each one's blueprint (by identity: blueprints live as long as
        /// the game runs) with its state as a number, and tells quests from objectives.</summary>
        string QuietQuestsPrint(Kingmaker.AreaLogic.QuestSystem.QuestBook book)
        {
            var sum = new Sigsum();
            foreach (var quest in book.Quests)
            {
                sum.Add(((ulong)(uint)System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(quest.Blueprint) << 1) | 1, (ulong)(uint)(int)quest.State);
                foreach (var objective in quest.Objectives)
                    sum.Add((ulong)(uint)System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(objective.Blueprint) << 1, (ulong)(uint)(int)objective.State);
            }
            long sig = sum.Value;
            if (_quietQuestsPrint == null || sig != _quietQuestsSig)
            {
                var quests = new List<string>();
                foreach (var quest in book.Quests)
                {
                    quests.Add(quest.Blueprint.AssetGuid + "=" + quest.State);
                    foreach (var objective in quest.Objectives) quests.Add(objective.Blueprint.AssetGuid + "=" + objective.State);
                }
                quests.Sort(StringComparer.Ordinal);
                _quietQuestsPrint = quests.Count + ":" + Fingerprint(quests);
                _quietQuestsSig = sig;
            }
            return _quietQuestsPrint;
        }

        FlagsigWatch _flagsigDigest;
        List<string> _flagsigSorted;   // "guid=value" of every unlocked flag, sorted (ordinal): valid while the signature holds
        string _flagsigPrint;          // count + ":" + Fingerprint of _flagsigSorted

        /// <summary>The state check's "story.flags" value. Rebuilt only when the flags' signature changed; the client's
        /// DLC/missing-blueprint additions (DlcsaveDigestFlags) are applied to a copy each time, as they depend on
        /// what the host sent, not on this copy's flags.</summary>
        string FlagsigDigest(Dictionary<BlueprintUnlockableFlag, int> unlocked)
        {
            if (unlocked == null) unlocked = new Dictionary<BlueprintUnlockableFlag, int>();
            if (_flagsigDigest.Changed(Flagsig.Of(unlocked)) || _flagsigSorted == null)
            {
                _flagsigSorted = unlocked.Where(new Func<KeyValuePair<BlueprintUnlockableFlag, int>, bool>(CtFlagNotNull)).Select(new Func<KeyValuePair<BlueprintUnlockableFlag, int>, string>(CtFlagPrint)).OrderBy(x => x, StringComparer.Ordinal).ToList();
                _flagsigPrint = _flagsigSorted.Count + ":" + Fingerprint(_flagsigSorted);
            }
            if (_dlcsaveMissingFlags.Count == 0) return _flagsigPrint;
            var flags = new List<string>(_flagsigSorted);
            DlcsaveDigestFlags(flags);
            return flags.Count + ":" + Fingerprint(flags);
        }
    }
}
