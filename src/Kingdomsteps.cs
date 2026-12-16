using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Game-free rules of the test bot's kingdom shortcuts (src/Game/GameBridge.BotKingdom.cs, issue #354 C): which
    /// region a claim takes, which active event a resolve takes, how many kingdom days a step may pass, and how the
    /// combined "kingdom-setup" answers. The game part hands in plain lists (names, flags) in the kingdom's own order.
    /// </summary>
    public static class Kingdomsteps
    {
        /// <summary>
        /// Hollow rerun 2026-12-16 (kingdom-view: "kingdom-try rename -> refused only in the kingdom screen (mode Default)"):
        /// who may run kingdom-enter / kingdom-leave. The host always (its screen runs the kingdom's timeline); a joined copy
        /// only with the word "view", which opens its own view-only kingdom screen by the same game call as the world map's
        /// kingdom button, as a player on that copy would (#269). Null: allowed; else the "fail:" line.
        /// </summary>
        public static string ScreenWho(string[] w, bool host)
        {
            if (host) return null;
            if (w != null && Array.IndexOf(w, "view", 1) > 0) return null;
            return "fail: " + (w != null && w.Length > 0 ? w[0] : "kingdom-enter") + " is for the host (only the host manages the kingdom); a joined copy opens its view-only screen with '" + (w != null && w.Length > 0 ? w[0] : "kingdom-enter") + " view'";
        }

        /// <summary>The last word that turns a kingdom shortcut's "skip:" into "ok: not done here (...)".</summary>
        public const string OrOk = "or-ok";

        /// <summary>A kingdom shortcut's answer under "or-ok": a skip passes (the rest of the scenario runs), all else unchanged.</summary>
        public static string Soften(string answer)
        {
            if (answer == null || !answer.StartsWith("skip", StringComparison.Ordinal)) return answer;
            int colon = answer.IndexOf(':');
            string why = colon >= 0 ? answer.Substring(colon + 1).Trim() : "";
            return "ok: not done here (" + (why == "" ? "nothing to act on" : why) + ")";
        }

        /// <summary>The most kingdom days one "kingdom-day" step passes (each is a game day for the whole party).</summary>
        public const int MaxDays = 7;

        /// <summary>How far a region is from being claimed, as the kingdom screen's region view tells it.</summary>
        public enum RegionKind { Claimed, CanClaim, Neighbour, Other }

        /// <summary>
        /// The region a claim takes: the first the kingdom screen itself offers to claim; else (forced) the first
        /// neighbour of a claimed region; else the first other one. Only regions with a claim project count; a region
        /// whose claim project is already running is skipped. -1 when there is none. <paramref name="forced"/>: the
        /// region is not one the screen offers (its claim conditions are not met yet).
        /// </summary>
        public static int ClaimChoice(IList<RegionKind> kinds, IList<bool> hasClaimEvent, IList<bool> claimRunning, out bool forced)
        {
            forced = false;
            foreach (RegionKind want in new[] { RegionKind.CanClaim, RegionKind.Neighbour, RegionKind.Other })
                for (int i = 0; i < kinds.Count; i++)
                {
                    if (kinds[i] != want || !hasClaimEvent[i] || claimRunning[i]) continue;
                    forced = want != RegionKind.CanClaim;
                    return i;
                }
            return -1;
        }

        /// <summary>
        /// The active event a resolve takes. With a name part: as Botpick.First (exact, else the first containing it by
        /// ordinal order; "claim" means the first claim project). Without one: the event the bot started last, else
        /// the first claim project, else the first event. Finished events never count. -1 when there is none.
        /// </summary>
        public static int ResolveChoice(IList<string> names, IList<bool> isClaim, IList<bool> finished, string startedByBot, string part, out string why)
        {
            why = null;
            var open = new List<int>();
            for (int i = 0; i < names.Count; i++) if (!finished[i] && names[i] != null) open.Add(i);
            if (open.Count == 0) { why = "no active kingdom event or project"; return -1; }
            if (!string.IsNullOrEmpty(part))
            {
                if (part == "claim")
                {
                    foreach (int i in open) if (isClaim[i]) return i;
                    why = "no claim project is active (" + open.Count + " other event(s))";
                    return -1;
                }
                string used;
                int at = Botpick.First(open.Select(i => names[i]).ToList(), part, "", out used, out why);
                return at < 0 ? -1 : open[at];
            }
            if (!string.IsNullOrEmpty(startedByBot)) foreach (int i in open) if (names[i] == startedByBot) return i;
            foreach (int i in open) if (isClaim[i]) return i;
            return open[0];
        }

        /// <summary>"kingdom-day [n]": n from the word at <paramref name="at"/> (1 when missing), 1 to MaxDays. Null when
        /// fine, else the "fail:" answer.</summary>
        public static string Days(string[] w, int at, out int days)
        {
            days = 1;
            if (w == null || w.Length <= at) return null;
            if (!int.TryParse(w[at], NumberStyles.Integer, CultureInfo.InvariantCulture, out days) || days < 1 || days > MaxDays)
            {
                days = 0;
                return "fail: kingdom-day [days]: 1 to " + MaxDays;
            }
            return null;
        }

        /// <summary>
        /// One answer for several steps ("advisors: ok: ...", ...): "fail:" when a step failed, else "ok:" when at least
        /// one step did something, else "skip:" (nothing could be done: the scenario cannot test what it is for).
        /// A step answer that is none of the three counts as a failure.
        /// </summary>
        public static string Verdict(IList<KeyValuePair<string, string>> steps)
        {
            if (steps == null || steps.Count == 0) return "skip: no step";
            bool fail = false, ok = false;
            var parts = new List<string>();
            foreach (var s in steps)
            {
                string a = s.Value ?? "";
                if (a.StartsWith("ok:", StringComparison.Ordinal)) ok = true;
                else if (!a.StartsWith("skip:", StringComparison.Ordinal)) fail = true;
                parts.Add(s.Key + " " + (a.Length == 0 ? "(no answer)" : a));
            }
            return (fail ? "fail: " : ok ? "ok: " : "skip: ") + string.Join("; ", parts.ToArray());
        }

        /// <summary>
        /// "kingdom-assign" on an event with no advisor task (KingdomEvent.AssociatedTask null: every PossibleEventSolution has
        /// CanBeSolved false, as KTC41-Coronation in the blueprint dump). Nothing is missing, so it is an "ok", not a skip: the
        /// skip ended coronation-stats and throne-queue before their resolve (PC job 2026-12-16 hollow68).
        /// </summary>
        public static string NoAdvisor(string eventName)
        {
            return "ok: " + (string.IsNullOrEmpty(eventName) ? "the event" : eventName) + " needs no advisor (no task to assign; it is resolved without one); nothing to do";
        }

        /// <summary>The advisors line: "3 of 8 seats filled (Regent Linzi, ...)"; seats without a name are empty.</summary>
        public static string Seats(IList<KeyValuePair<string, string>> seats)
        {
            var filled = seats.Where(s => !string.IsNullOrEmpty(s.Value)).Select(s => s.Key + " " + s.Value).ToList();
            return filled.Count + " of " + seats.Count + " seats filled" + (filled.Count > 0 ? " (" + string.Join(", ", filled.ToArray()) + ")" : "");
        }
    }
}
