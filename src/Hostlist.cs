using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "hostlist" (issue #388, switch "hostlists", opt-in), free of game types. Map objects that roll dice are
    /// used on the host only (skill-check objects, hidden caches, locks, traps); a joined copy takes over their state but
    /// never runs the action lists behind them (InteractionSkillCheck.CheckPassedActions / CheckFailedActions and the
    /// blueprint's SkillCheckInteractionTrigger OnSuccess / OnFailure; a trap's BlueprintTrap.TrapActions and
    /// DisableActions). What such a list changes in items, gold, experience, flags, quests, hit points, buffs, doors and
    /// devices reaches player 2 through the usual corrections. Two things did not:
    /// - a map object a list hid or showed (HideMapObject -> MapObjectView.SetInGame): its in-game state is now part of
    ///   "local.objects" (state <see cref="HiddenState"/>), and a joined copy hides or shows the object to match;
    /// - units, cutscenes and teleports a list makes (Spawn, Summon, PlayCutscene, TeleportParty, ...): nothing puts these
    ///   right but the host's save. The host names the list's action types in "local.hostlist"; a joined copy logs them
    ///   and, when one of them is in <see cref="SaveTypes"/>, asks for the host's save at its next quiet moment.
    /// The list is NOT run on the joined copy: what it does that is already corrected would happen twice (an item, a
    /// quest step that makes the story check load a save anyway), and its context (the user, the object) and its dice
    /// are the host's. The host's save is the one way that brings exactly the host's result.
    /// </summary>
    public static class Hostlist
    {
        public const string Topic = "local.hostlist";
        /// <summary>"local.objects" state of a map object that is not in the game on the host (hidden).</summary>
        public const string HiddenState = "!";
        public const int MaxTypes = 40;
        /// <summary>A quiet moment is waited for at most this long; after that the ask is dropped (logged).</summary>
        public const double AskWithinSeconds = 600;

        /// <summary>Action types whose effect nothing but the host's save brings to a joined copy (2.1.7b names).</summary>
        public static readonly HashSet<string> SaveTypes = new HashSet<string>
        {
            "Spawn", "Summon", "SummonUnitCopy", "SummonPoolUnits", "ShowExCompanion", "RecruitInactive", "HideUnit", "Destroy",
            "ContextActionSpawnUnlinkedMonster", "PlayCutscene", "TeleportParty", "TranslocateUnit", "ContextActionTranslocate", "EnterKingdomArea",
        };

        /// <summary>Scene scan row 2 (switch "listteleport"): types the mod already follows without a save. TeleportParty
        /// to an enter point of the host's own area ends in Game.Teleport, which the "parts" part follows on every copy
        /// ("parts.enter"); to another area it is story travel, which the "scripttravel" part and the arrival save follow.
        /// So a failed climb or jump (a skill-check list that teleports and hurts the party; 47 TeleportParty and 37
        /// DamageParty in such lists, many repeatable) no longer reloads the host's save on every joined copy.</summary>
        public static readonly HashSet<string> FollowedTypes = new HashSet<string> { "TeleportParty" };

        /// <summary>The types of a list that matter (sorted, without repeats, at most <see cref="MaxTypes"/>).</summary>
        public static List<string> Clean(IEnumerable<string> types)
        {
            if (types == null) return new List<string>();
            return types.Where(t => !string.IsNullOrEmpty(t) && t.IndexOf(',') < 0).Distinct().OrderBy(t => t, System.StringComparer.Ordinal).Take(MaxTypes).ToList();
        }

        /// <summary>True when one of the types needs the host's save.</summary>
        public static bool NeedsSave(IEnumerable<string> types) { return NeedsSave(types, false); }

        /// <summary>True when one of the types needs the host's save; with followTeleports, the <see cref="FollowedTypes"/> do not.</summary>
        public static bool NeedsSave(IEnumerable<string> types, bool followTeleports)
        {
            if (types == null) return false;
#if COOP_MUT
            if (Mut.On("hostlist_never_save")) return false;
#endif
            return types.Any(t => t != null && SaveTypes.Contains(t) && !(followTeleports && FollowedTypes.Contains(t)));
        }

        /// <summary>True when the list moved the party in a way the mod follows without a save (for the log).</summary>
        public static bool Followed(IEnumerable<string> types, bool followTeleports)
        {
            return followTeleports && types != null && types.Any(t => t != null && FollowedTypes.Contains(t));
        }

        public static Dictionary<string, string> Encode(string objectId, string what, IEnumerable<string> types)
        {
            List<string> clean = Clean(types);
            return new Dictionary<string, string> { { "obj", objectId ?? "" }, { "what", what ?? "" }, { "types", string.Join(",", clean.ToArray()) }, { "save", NeedsSave(clean) ? "1" : "0" } };
        }

        public static bool Decode(Dictionary<string, string> v, out string objectId, out string what, out List<string> types, out bool save)
        {
            return Decode(v, false, out objectId, out what, out types, out save);
        }

        public static bool Decode(Dictionary<string, string> v, bool followTeleports, out string objectId, out string what, out List<string> types, out bool save)
        {
            objectId = null; what = null; types = null; save = false;
            if (v == null) return false;
            string o, w, t;
            if (!v.TryGetValue("obj", out o) || string.IsNullOrEmpty(o)) return false;
            if (!v.TryGetValue("types", out t) || t == null) return false;
            v.TryGetValue("what", out w);
            objectId = o; what = w ?? "";
            types = Clean(t.Split(','));
            save = NeedsSave(types, followTeleports);   // decided here from the types, not trusted from the sender's flag
            return true;
        }

        /// <summary>Joined copy: what to do with a map object's in-game state from the host. +1 show, -1 hide, 0 nothing.</summary>
        public static int InGameChange(string hostState, bool inGameHere)
        {
            if (hostState == null) return 0;
            bool hiddenThere = hostState == HiddenState;
            if (hiddenThere && inGameHere) return -1;
            if (!hiddenThere && !inGameHere) return 1;
            return 0;
        }
    }

    /// <summary>Joined copy: one pending ask for the host's save, sent at the first quiet moment.</summary>
    public sealed class QuietAsk
    {
        double _since = -1;
        public string Why { get; private set; }
        public int Asked, Dropped;

        public bool Pending { get { return _since >= 0; } }

        public void Want(string why, double now)
        {
            if (_since < 0) _since = now;   // the first reason keeps its time: a stream of lists cannot push the ask back
            Why = why;
        }

        /// <summary>True once when the ask is to be sent now (quiet); false while waiting or after it was dropped.</summary>
        public bool Due(bool quiet, double now)
        {
            if (_since < 0) return false;
            if (now < _since) _since = now;
            if (quiet)
            {
                _since = -1; Asked++;
                return true;
            }
            if (now - _since > Hostlist.AskWithinSeconds) { _since = -1; Dropped++; }
            return false;
        }

        public void Forget() { _since = -1; Why = null; }
    }
}
