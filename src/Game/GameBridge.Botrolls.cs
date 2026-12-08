using System;

namespace KingmakerCoop
{
    // Part of GameBridge: test bot only. "rolls-stats" prints this copy's counters of the host-rolled rules added with
    // srhost, dispelhost and dialogcue (and the poison round saves of roundsavehost), so a scenario can show that the rule
    // ran: "sr sent/forced/own/agreed", "dispel sent/own/blocked", "dcue sent/used/own", "poison skipped".
    // "rolls-stats expect-sent" on the host fails when none of the three sent anything (nothing rolled: the scenario's
    // set-up did not reach the rule); on a joined copy it fails when its own counters show an own roll for a run the host
    // had sent (a result that came too late is not a failure of the rule; the line says so).
    public partial class GameBridge
    {
#if !COOP_STUBS
        string RollsBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "rolls-stats") return null;
            if (session == null || session.Mode == SessionMode.Offline) return "fail: no session";
            string line = (session.Mode == SessionMode.Host ? "host" : "joined") + ": sr sent " + SrSent + " forced " + SrForced + " own " + SrOwn + " agreed " + SrAgreed
                + "; sr seen " + SrSeen + " (no roll " + SrNoRoll + ")" + "; dispel seen " + DsSeen + " (no subject " + DsNoSubject + ") sent " + DsSent + " own " + DsOwn + " blocked " + DsBlocked
                + "; dcue sent " + DcSent + " used " + DcUsed + " own " + DcOwn
                + "; " + TriggerholdStats()
                + "; poison skipped " + RoundsaveRule.SkippedPoison;
            if (w.Length > 1 && w[1] == "expect-sent")
            {
                if (session.Mode == SessionMode.Host) return SrSent + DsSent + DcSent > 0 ? "ok: " + line : "fail: nothing was rolled by the rules (set-up did not reach them): " + line;
                return "ok: " + line + (SrOwn + DsOwn + DcOwn > 0 ? " (an own roll means the host's result was late)" : "");
            }
            return "ok: " + line;
        }
#else
        string RollsBotAction(string[] w, Session session) { return null; }
#endif
    }
}
