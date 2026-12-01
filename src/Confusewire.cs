using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "confuse" (issue #218 step 2, switch "confusionhost"), free of game types. The host's game alone rolls a
    /// confused character's round (UnitConfusionController.TickOnUnit: d100 -> ConfusionState 0..3). The host sends
    /// game message "confusion.round" {unit: host id, state: 0..3, at: the round's start in game seconds} for each new
    /// round, and again every <see cref="ResendSeconds"/> while the unit stays confused (a player who joins or lost a
    /// message catches up). A joined copy does not run the controller for a confused unit and sets the round's state
    /// from the message: who may give orders this round (ReleaseControl for 0 "act normally", RetainControl otherwise).
    /// The forced order itself comes as an ordinary replayed order (step 1).
    /// </summary>
    public static class Confusewire
    {
        public const string Topic = "confusion.round";
        public const int MaxState = 3;
        public const double ResendSeconds = 3;

        public static readonly string[] StateNames = { "act normally", "do nothing", "hurt itself", "attack the nearest creature" };

        public static Dictionary<string, string> Encode(string unitId, int state, double roundAt)
        {
            return new Dictionary<string, string>
            {
                { "unit", unitId ?? "" },
                { "state", state.ToString(CultureInfo.InvariantCulture) },
                { "at", roundAt.ToString("0.###", CultureInfo.InvariantCulture) }
            };
        }

        /// <summary>False for a message that names no unit or a state outside 0..3.</summary>
        public static bool Decode(Dictionary<string, string> v, out string unitId, out int state, out double roundAt)
        {
            unitId = null; state = -1; roundAt = 0;
            if (v == null) return false;
            string u, s, a;
            if (!v.TryGetValue("unit", out u) || string.IsNullOrEmpty(u)) return false;
#if COOP_MUT
            if (Mut.On("confusewire_state_unbounded") && v.TryGetValue("state", out s) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out state) && state >= 0) { if (v.TryGetValue("at", out a)) double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out roundAt); unitId = u; return true; }
#endif
            if (!v.TryGetValue("state", out s) || !int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out state) || state < 0 || state > MaxState) { state = -1; return false; }
            if (v.TryGetValue("at", out a)) double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out roundAt);
            unitId = u;
            return true;
        }

        public static string StateName(int state) { return state >= 0 && state <= MaxState ? StateNames[state] : "?"; }

        /// <summary>Joined copy: the controller is skipped for this unit (the host's rounds decide it).</summary>
        public static bool SkipTick(bool switchOn, bool hostDecidesOutcomes, bool confused)
        {
            // Without the condition the original must run: it removes UnitPartConfusion, whose OnRemove releases control.
#if COOP_MUT
            if (Mut.On("confusewire_skip_switch_off")) return hostDecidesOutcomes && confused;
#endif
            return switchOn && hostDecidesOutcomes && confused;
        }

        /// <summary>Joined copy: why a "confusion.round" is not applied, or null to apply it.</summary>
        public static string Refuse(bool switchOn, bool hostDecidesOutcomes, bool unitFound, bool confusedHere)
        {
            if (!switchOn) return "switched off";
            if (!hostDecidesOutcomes) return "not a joined copy in step";
            if (!unitFound) return "unit not here";
            if (!confusedHere) return "not confused on this copy (yet)";
            return null;
        }
    }

    /// <summary>Host: which rounds were sent. A new round of a unit is sent at once, the same round again after <see cref="Confusewire.ResendSeconds"/>.</summary>
    public sealed class ConfuseRounds
    {
        sealed class Sent { public double RoundAt; public int State; public double SentAt; }
        readonly Dictionary<string, Sent> _sent = new Dictionary<string, Sent>();
        public int Rounds, Resends;

        /// <summary>The host's controller ticked this unit: true when "confusion.round" is to be sent now.</summary>
        public bool Due(string unitId, int state, double roundAt, double now)
        {
            if (string.IsNullOrEmpty(unitId) || state < 0 || state > Confusewire.MaxState) return false;
            Sent s;
            if (!_sent.TryGetValue(unitId, out s))
            {
                if (_sent.Count > 256) _sent.Clear();
                _sent[unitId] = new Sent { RoundAt = roundAt, State = state, SentAt = now };
                Rounds++;
                return true;
            }
            if (s.RoundAt != roundAt || s.State != state) { s.RoundAt = roundAt; s.State = state; s.SentAt = now; Rounds++; return true; }
            if (now - s.SentAt >= Confusewire.ResendSeconds || now < s.SentAt) { s.SentAt = now; Resends++; return true; }
            return false;
        }

        public void Forget() { _sent.Clear(); }
    }
}
