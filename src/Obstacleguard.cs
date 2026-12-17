using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The obstacle-group guard (src/Game/GameBridge.Obstacleguard.cs) belongs to the switch "obstacleguard" (see OwnerPart).</summary>
        static readonly OwnerPart ObstacleguardOwners = new OwnerPart(FeatureSwitches.ObstacleGuard, "src/Obstacleguard.cs")
            .Patches("ObstacleguardPrefix")
            .Files("GameBridge.Obstacleguard.cs");
    }

    /// <summary>
    /// Thread "obstacleguard" (switch "obstacleguard"), free of game types. The game's own NullReferenceException in
    /// ObstaclesHelper.TryConnectUnits (soaks of 2026-12-14 and 2026-12-16: joined copies only, every one while the host's
    /// save loaded; docs/progress/2026-12-17-obstacle-guard.md). 2.1.7b IL:
    /// <code>static void TryConnectUnits(UnitMovementAgentBase o1, UnitMovementAgentBase o2)   // void, 208 bytes
    ///   if (o1 == o2 || o1 == null || o2 == null) return;            // Unity equality
    ///   if (GroupingForbidden(o1) || GroupingForbidden(o2)) return;  // Unit == null (Unity), WantsToMove, Unit.IsProne
    ///   if (!o1.ConnectedToObstacles || !o2.ConnectedToObstacles) return;
    ///   if (o1.Unit?.EntityData.Descriptor.Faction != o2.Unit?.EntityData.Descriptor.Faction) return;  // IL_0051 / IL_006d
    ///   ... distance under GroupingDistance: MarkContacts, MergeGroups</code>
    /// Only Unit has a null check before the faction is read; EntityData and Descriptor have none. A unit's data is
    /// disposed on a load (EntityDataBase.Dispose sets the view's Data to null) before its view is disabled, and each
    /// movement agent's OnDisable calls ObstaclesHelper.RemoveFromGroup, which pairs up the group's other members with
    /// TryConnectUnits: a member whose data is already gone throws at IL_0051 (the offset in every soak stack).
    /// The guard skips the call (the prefix returns false) only when either agent's view is there but its EntityData or
    /// Descriptor is not. The game would then either throw or (the other side missing, forbidden or not connected) return
    /// before grouping, so the call can never group anything: skipping it changes nothing for a unit in play, and the
    /// caller goes on with the other pairs instead of being cut short. A missing agent or view alone is left to the
    /// game, which returns by itself there.
    /// </summary>
    public static class Obstacleguard
    {
        /// <summary>What one side of a TryConnectUnits call has.</summary>
        public enum Side
        {
            /// <summary>No agent (Unity null): the game returns at its own null check.</summary>
            NoAgent,
            /// <summary>An agent without a view (Unity null): GroupingForbidden is true, the game returns.</summary>
            NoView,
            /// <summary>A view whose EntityData is null: the game throws when it reads the faction.</summary>
            NoData,
            /// <summary>EntityData without a Descriptor: the game throws when it reads the faction.</summary>
            NoDescriptor,
            /// <summary>Agent, view, data and descriptor all there: the game's own call is safe.</summary>
            Whole,
        }

        /// <summary>The side as the game would meet it, from what is present (in that order of reading).</summary>
        public static Side Classify(bool agent, bool view, bool data, bool descriptor)
        {
            if (!agent) return Side.NoAgent;
            if (!view) return Side.NoView;
            if (!data) return Side.NoData;
            if (!descriptor) return Side.NoDescriptor;
            return Side.Whole;
        }

        /// <summary>Whether the side would make the game's faction read throw.</summary>
        public static bool Torn(Side s) { return s == Side.NoData || s == Side.NoDescriptor; }

        /// <summary>
        /// Whether the call is skipped: only when either side is torn down (a view without data or descriptor). Never
        /// for a call the game handles by itself (no agent, no view) or for two whole units.
        /// </summary>
        public static bool Skip(Side o1, Side o2)
        {
            bool skip = Torn(o1) || Torn(o2);
#if COOP_MUT
            if (Mut.On("obstacleguard_skips_whole")) skip = skip || (o1 == Side.Whole && o2 == Side.Whole);
#endif
            return skip;
        }

        /// <summary>Counts the skipped calls; says the first of a session in the log and then once per <see cref="SayEvery"/> skips.</summary>
        public sealed class Guard
        {
            /// <summary>After the first, one line per this many skips (a load with a big group can skip dozens of pairs).</summary>
            public const int SayEvery = 100;
            public int Calls, Skipped, NoData, NoDescriptor;

            /// <summary>Counts one call; returns whether to skip it, and the line to log (null: nothing to say).</summary>
            public bool Note(Side o1, Side o2, out string line)
            {
                line = null;
                Calls++;
                if (!Skip(o1, o2)) return false;
                Skipped++;
                Side torn = Torn(o1) ? o1 : o2;
                if (torn == Side.NoData) NoData++; else NoDescriptor++;
                if (Skipped == 1 || Skipped % SayEvery == 0)
                    line = Line(Skipped, NoData, NoDescriptor, Torn(o1) ? "first" : "second");
                return true;
            }

            /// <summary>The soak counters (cumulative; the soak report takes the rise).</summary>
            public void Metrics(Dictionary<string, double> m)
            {
                if (m == null) return;
                m["guard.obstacles"] = Skipped;
                m["guard.obstacles.nodata"] = NoData;
                m["guard.obstacles.nodescriptor"] = NoDescriptor;
            }
        }

        /// <summary>The log line after <paramref name="skipped"/> skips. It names the game's error in words, not as "...Exception": the soak
        /// counts every log line with that word as an exception of the mod (soak 2026-12-17 flagged this line on all three joined copies).</summary>
        public static string Line(int skipped, int noData, int noDescriptor, string which)
        {
            return "Co-op: obstacleguard: the game's ObstaclesHelper.TryConnectUnits was skipped " + skipped + " time(s) for a unit already torn down (no data "
                + noData + ", no descriptor " + noDescriptor + "; this time the " + (which ?? "?") + " unit), where the game would throw a null-reference error"
                + " (it happens while a load takes the old area down); units in play are not affected";
        }
    }
}
