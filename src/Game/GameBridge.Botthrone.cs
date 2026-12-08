using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Kingdom;
using Kingmaker.Kingdom.Tasks;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botthrone" part (docs/risks/COVERAGE.md, "Story events scheduled by kingdom day, throne
    // room: witnessed-flag case"). Test bot only, READ-ONLY: nothing here changes the game, sends a message or installs a
    // hook. Written 2026-12-08 in a cloud container against the 2.1.7b IL; NEVER RUN IN THE GAME.
    //
    //   throne-state [part|part]   THIS copy: one line of single words for `expect-same`:
    //        "ok: day <n> raven <last raven visit day> planned <n> throneevents <a,b> pending <n> flags <name=v,...>"
    //        - day: KingdomState.CurrentDay (-1 without a kingdom); raven: KingdomState.LastRavenVisitDay (the day the
    //          throne-room raven was last visited); throneevents: the active, unfinished events whose blueprint has
    //          NeedToVisitTheThroneRoom and that are not planned (the ones the raven screen lists as waiting for the
    //          throne room), "name@startedOn"; pending: all active unfinished events; planned: the planned ones.
    //        - flags: the unlocked story flags whose name holds Throne, Coronation or Witness (or one of the parts
    //          given, separated by |), sorted, as flags-print prints them.
    //        "Witnessed" has no member of its own in the game: this prints what the game keeps (the raven day, the
    //        throne-room event list, the flags), and a run decides whether a copy that did not stand in the throne room
    //        differs. Both copies must agree after the host's window.
    //
    // Game members used (2.1.7b, read in the IL): KingdomState.Founded/Instance/CurrentDay/LastRavenVisitDay/ActiveEvents,
    // KingdomEvent.EventBlueprint/IsPlanned/IsFinished/StartedOn, BlueprintKingdomEventBase.NeedToVisitTheThroneRoom
    // (the raven views test exactly IsPlanned == false && NeedToVisitTheThroneRoom), Player.UnlockableFlags.UnlockedFlags.
    // GUESSED: that this is all the "witnessed" state there is (no field of that name exists in the IL).
    public partial class GameBridge
    {
#if !COOP_STUBS
        string BotThroneAction(string[] w)
        {
            if (w.Length == 0 || w[0] != "throne-state") return null;
            try { return BotThroneState(w); }
            catch (Exception ex)
            {
                Log("Co-op: test bot: throne-state threw " + ex);
                return "fail: throne-state threw " + ex.GetType().Name + ": " + ex.Message;
            }
        }

        string BotThroneState(string[] w)
        {
            var inv = CultureInfo.InvariantCulture;
            string[] parts = w.Length > 1 ? string.Join(" ", w.Skip(1).ToArray()).Split('|').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray()
                                          : new[] { "Throne", "Coronation", "Witness" };
            var flags = new List<string>();
            foreach (var kv in Game.Instance.Player.UnlockableFlags.UnlockedFlags)
            {
                if (kv.Key == null) continue;
                bool hit = false;
                foreach (string p in parts) if (kv.Key.name.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0) hit = true;
                if (hit) flags.Add(kv.Key.name.Replace(' ', '_') + "=" + kv.Value.ToString(inv));
            }
            flags.Sort(StringComparer.Ordinal);
            int day = -1, raven = -1, pending = 0, planned = 0;
            var throne = new List<string>();
            if (KingdomState.Founded)
            {
                KingdomState k = KingdomState.Instance;
                day = k.CurrentDay; raven = k.LastRavenVisitDay;
                foreach (KingdomEvent e in k.ActiveEvents)
                {
                    if (e == null || e.IsFinished) continue;
                    pending++;
                    if (e.IsPlanned) { planned++; continue; }
                    if (e.EventBlueprint != null && e.EventBlueprint.NeedToVisitTheThroneRoom)
                        throne.Add(e.EventBlueprint.name.Replace(' ', '_') + "@" + e.StartedOn.ToString(inv));
                }
                throne.Sort(StringComparer.Ordinal);
            }
            return "ok: day " + day.ToString(inv) + " raven " + raven.ToString(inv) + " planned " + planned + " throneevents " + (throne.Count == 0 ? "none" : string.Join(",", throne.ToArray()))
                + " pending " + pending + " flags " + (flags.Count == 0 ? "none" : string.Join(",", flags.Take(40).ToArray()));
        }
#else
        string BotThroneAction(string[] w) { return null; }
#endif
    }
}
