using System.Collections.Generic;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The pit hooks (src/Game/GameBridge.Pit.cs) belong to the switch "pithost" (see OwnerPart).</summary>
        static readonly OwnerPart PitwireOwners = new OwnerPart(FeatureSwitches.PitHost, "src/Pitwire.cs")
            .Patches("PitTickPrefix", "PitTickPostfix", "PitReflexPrefix", "PitClimbPrefix");
    }

    /// <summary>
    /// Thread "pit" (issue #262, switch "pithost"), free of game types. A pit spell's creatures are run by the game's
    /// UnitInPitController on every copy (UnitPartInPit.State, 2.1.7b: ReadyToEvade 0, Evading 1, ReadyToStepOnEdge 2,
    /// OnEdge 3, ReadyToFallInto 4, FallingInto 5, ReadyToFallOnFloor 6, OnFloor 7, ReadyToClimbOut 8, ClimbingOut 9).
    /// Two steps roll dice: in ReadyToEvade the Reflex save (ReflexCheck; passed -> Evading, failed -> ReadyToFallInto),
    /// and once a round in OnFloor the climb (TryClimbOut; done -> ReadyToClimbOut). The host's game alone decides both:
    /// the host sends each of these steps on the host decision channel (#433 step 5: domain "pit", subject
    /// <see cref="Subject"/>, value "1"/"0", one occurrence per Reflex save of the unit and per climb out); a joined copy
    /// holds a creature in ReadyToEvade until the host's result for that save comes (at most <see cref="WaitSeconds"/>,
    /// then it rolls its own and says so), answers its own ReflexCheck with it, and climbs out only when the host's
    /// creature did (climbs are sent only when made, and taken only when there).
    /// The random edge and landing points stay each copy's own; positions are corrected by the host.
    /// </summary>
    public static class Pitwire
    {
        /// <summary>The topic before #433 step 5 (a host of an older build still sends it; ignored).</summary>
        public const string Topic = "pit.roll";
        public const string Evade = "evade", Climb = "climb";
        /// <summary>
        /// How long a joined copy holds a creature at the pit's edge (ReadyToEvade) for the host's Reflex result. Was 3 s:
        /// the game run of #450 saw the host's results come later than that, so the joined copy rolled its own and put a
        /// character in the pit the host did not. Only after this long does the joined copy roll its own (logged as a
        /// warning, counted); a result that comes after that is compared and dropped, never used for the next save.
        /// </summary>
        public const double WaitSeconds = 30;

        public const int ReadyToEvade = 0, Evading = 1, ReadyToFallInto = 4, OnFloor = 7, ReadyToClimbOut = 8, ClimbingOut = 9;

        /// <summary>The subject on the host decision channel (domain "pit"): the host's unit id and the kind.</summary>
        public static string Subject(string hostUnitId, string kind) { return (hostUnitId ?? "") + "|" + (kind ?? ""); }

        /// <summary>
        /// Host: the step one tick of the controller took, from the state before to the state after, as the result to
        /// send (kind, ok), or false when no roll was made. Several states can pass in one tick; only where it started
        /// and where it ended count.
        /// </summary>
        public static bool HostResult(int before, int after, out string kind, out bool ok)
        {
            kind = null; ok = false;
            if (before == ReadyToEvade && after != ReadyToEvade)
            {
                kind = Evade;
                ok = after >= Evading && after < ReadyToFallInto;   // saved: on the edge; failed: falls in
#if COOP_MUT
                if (Mut.On("pitwire_fall_counts_saved")) ok = after >= Evading;
#endif
                return true;
            }
            if (before == OnFloor && (after == ReadyToClimbOut || after == ClimbingOut))
            {
                kind = Climb; ok = true;
                return true;
            }
            return false;
        }
    }
}
