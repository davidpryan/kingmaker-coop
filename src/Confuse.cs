using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "confuse" (issue #218 step 1), free of game types. A confused character (UnitCondition.Confusion or
    /// AttackNearest) is steered by the game's UnitConfusionController once a round: it rolls a d100 and, unless the
    /// result is "act normally", starts a forced order (do nothing, hurt itself, attack the nearest creature) after
    /// storing it in UnitPartConfusion.Cmd. That forced order is the host's call, like an attack of opportunity:
    /// the host runs and sends it, a joined copy cancels its own. Every other order for the same character (the
    /// player's own in an "act normally" round) keeps the ownership rule.
    /// </summary>
    public static class Confuse
    {
        /// <summary>Seconds between two log lines for the same character.</summary>
        public const double NoteSeconds = 60;

        /// <summary>
        /// The order is the confusion controller's own forced order for a party member: pass it to the session as a
        /// non-party order, so the host decides it. <paramref name="isControllerOrder"/>: the order is the very object
        /// in the unit's UnitPartConfusion.Cmd (the controller sets Cmd before it runs the order).
        /// </summary>
        public static bool HostDecides(bool isParty, bool confused, bool isControllerOrder)
        {
            return isParty && confused && isControllerOrder;
        }

        public static string Line(string name)
        {
            return "Co-op: " + (string.IsNullOrEmpty(name) ? "a character" : name) + " is confused: the host's game decides what they do";
        }
    }

    /// <summary>At most one log line per character every <see cref="Confuse.NoteSeconds"/>.</summary>
    public sealed class ConfuseNotes
    {
        readonly Dictionary<string, double> _last = new Dictionary<string, double>();
        public int Said, Folded;

        /// <summary>The line to log now, or null when this character's line was logged less than a minute ago.</summary>
        public string Offer(string unitId, string name, double now)
        {
            if (string.IsNullOrEmpty(unitId)) return null;
            double at;
            if (_last.TryGetValue(unitId, out at) && now - at < Confuse.NoteSeconds && now >= at) { Folded++; return null; }
            if (_last.Count > 256) _last.Clear();   // a long session: never grows without bound
            _last[unitId] = now;
            Said++;
            return Confuse.Line(name);
        }
    }
}
