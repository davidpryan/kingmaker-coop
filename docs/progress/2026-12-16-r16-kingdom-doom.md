# 2026-12-16 r16: dlc-event-guest ran into the chapter 2 troll deadline (TEST-FAULT)

PC job 2026-12-16-r15-rerun (main c53d859e), qf14a14191001, dlc-event-guest step 390: `expect-instep` "story.hours host=7200.05
here=4800.05; story.kingdom ... host turn=28 unrest=Crumbling", then step 391 `H kingdom-stat Community 80 or-ok -> fail: not now
(...; mode GameOver)`. So the host was at GameOver again, after PR 1099's keep lines; the joined copy is not missing a time skip of
its own: it takes kingdom days from the host's save after each run, and a host at GameOver sends none (it stood after the first
100 days, which compared equal).

Cause: ch2-kingdom is kingdom day 100 (build-ch2-kingdom: `fixture-set kingdom-age 100`; host 7200 h = game day 300 after 205
days). The kingdom timeline (BlueprintKingdomEventTimeline 32138d56..., bpdump kingdom.jsonl) starts TrollDestroyedYourKingdom on
kingdom day 278, and that event's action is GameOver(KingdomIsDestroyed), whatever the stats [IL 2.1.7b:
KingdomTimelineManager.CheckTimeline compares Entry.Day with KingdomState.CurrentDay]. Keeping unrest up cannot stop it. (The
other kingdom game over, UpdateTimelineOneDay with unrest below Crumbling and no Eternal Kingdom, is what the keep lines are for.)

Fix: `H fixture-set kingdom-day 50` (after the backup-save, then expect-instep) so the 205 days end on day 255.
Check: scenariolint `kingdom-doom` (kingdom days that pass a timeline doom day of the fixture's chapter, counted from the fixture
recipe's kingdom day; three selftest cases; it flags only dlc-event-guest on main).
Guessed: that the timeline entries between day 50 and 100, which the fixture already passed, do no harm when they come again
(both copies follow the host's save); that the doom entries belong to the chapter in their names. Not run in the game.
PC rerun: dlc-event-guest. Bring back: `kingdom-days|kingdom-stats|GameOver|fixture-set` lines of both copies.
