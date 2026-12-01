using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "pit" (issue #262, switch "pithost"), free of game types. A pit spell's creatures are run by the game's
    /// UnitInPitController on every copy (UnitPartInPit.State, 2.1.7b: ReadyToEvade 0, Evading 1, ReadyToStepOnEdge 2,
    /// OnEdge 3, ReadyToFallInto 4, FallingInto 5, ReadyToFallOnFloor 6, OnFloor 7, ReadyToClimbOut 8, ClimbingOut 9).
    /// Two steps roll dice: in ReadyToEvade the Reflex save (ReflexCheck; passed -> Evading, failed -> ReadyToFallInto),
    /// and once a round in OnFloor the climb (TryClimbOut; done -> ReadyToClimbOut). The host's game alone decides both:
    /// the host sends "pit.roll" {unit, kind evade|climb, ok 0/1} when its state machine took one of these steps; a joined
    /// copy holds a creature in ReadyToEvade until the host's answer comes (at most <see cref="WaitSeconds"/>, then it
    /// rolls its own and says so), answers its own ReflexCheck with it, and climbs out only when the host's creature did.
    /// The random edge and landing points stay each copy's own; positions are corrected by the host.
    /// </summary>
    public static class Pitwire
    {
        public const string Topic = "pit.roll";
        public const string Evade = "evade", Climb = "climb";
        public const double WaitSeconds = 3;
        public const double KeepSeconds = 10;

        public const int ReadyToEvade = 0, Evading = 1, ReadyToFallInto = 4, OnFloor = 7, ReadyToClimbOut = 8, ClimbingOut = 9;

        public static Dictionary<string, string> Encode(string unitId, string kind, bool ok)
        {
            return new Dictionary<string, string> { { "unit", unitId ?? "" }, { "kind", kind ?? "" }, { "ok", ok ? "1" : "0" } };
        }

        public static bool Decode(Dictionary<string, string> v, out string unitId, out string kind, out bool ok)
        {
            unitId = null; kind = null; ok = false;
            if (v == null) return false;
            string u, k, o;
            if (!v.TryGetValue("unit", out u) || string.IsNullOrEmpty(u)) return false;
            if (!v.TryGetValue("kind", out k) || (k != Evade && k != Climb)) return false;
            if (!v.TryGetValue("ok", out o) || (o != "0" && o != "1")) return false;
            unitId = u; kind = k; ok = o == "1";
            return true;
        }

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

    /// <summary>Joined copy: the host's pit results per unit and kind, and how long a creature has waited for one.</summary>
    public sealed class PitResults
    {
        sealed class Result { public bool Ok; public double At; }
        readonly Dictionary<string, Result> _results = new Dictionary<string, Result>();
        readonly Dictionary<string, double> _waitingSince = new Dictionary<string, double>();
        public int Received, Used, Expired, TimedOut;

        static string Key(string unitId, string kind) { return kind + "|" + unitId; }

        public void Put(string unitId, string kind, bool ok, double now)
        {
            if (string.IsNullOrEmpty(unitId) || string.IsNullOrEmpty(kind)) return;
            if (_results.Count > 512) _results.Clear();
            _results[Key(unitId, kind)] = new Result { Ok = ok, At = now };
            Received++;
        }

        /// <summary>A result of this kind for this unit is waiting (and not older than <see cref="Pitwire.KeepSeconds"/>).</summary>
        public bool Has(string unitId, string kind, double now)
        {
            Result r;
            if (!_results.TryGetValue(Key(unitId, kind), out r)) return false;
            if (now - r.At > Pitwire.KeepSeconds || now < r.At) { _results.Remove(Key(unitId, kind)); Expired++; return false; }
            return true;
        }

        /// <summary>The host's result, taken (used once); null when none is waiting.</summary>
        public bool? Take(string unitId, string kind, double now)
        {
            if (!Has(unitId, kind, now)) return null;
            string key = Key(unitId, kind);
            bool ok = _results[key].Ok;
            _results.Remove(key);
            Used++;
            return ok;
        }

        /// <summary>
        /// Joined copy, each tick of a creature in ReadyToEvade: true to hold it this frame (no host result yet and it has
        /// waited less than <see cref="Pitwire.WaitSeconds"/>). After the wait it is let go once (this copy rolls) and counted.
        /// </summary>
        public bool HoldEvade(string unitId, double now)
        {
            if (string.IsNullOrEmpty(unitId)) return false;
            if (Has(unitId, Pitwire.Evade, now)) { _waitingSince.Remove(unitId); return false; }
            double since;
            if (!_waitingSince.TryGetValue(unitId, out since) || now < since) { if (_waitingSince.Count > 512) _waitingSince.Clear(); _waitingSince[unitId] = now; return true; }
#if COOP_MUT
            if (Mut.On("pitresults_hold_forever")) return true;
#endif
            if (now - since < Pitwire.WaitSeconds) return true;
            _waitingSince.Remove(unitId);
            TimedOut++;
            return false;
        }

        public void Forget() { _results.Clear(); _waitingSince.Clear(); }
    }
}
