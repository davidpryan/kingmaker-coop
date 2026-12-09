## 2026-12-08 — State check ignores the joined copy's pause with the host's window; camp-end/camp-stop close the camp as the window does

PC run of PR 716 (b9c7486): camp-camouflage 25/0, camp-jobs 21/0, camp-ask 15/1. The camp now finishes, and after the
host's save the builders agree on both copies (the camp-jobs question this thread started with is answered: no sync gap,
camp jobs reach the joined copy with the camp's save). The one failure: camp-ask's `expect-instep` after `camp-stop`,
"paused: host=False here=True".

Cause, two parts:
- `camp-stop` (and `camp-end`) called `RestController.Stop()`. IL: that is the Rest mode's controller stop and does not
  end the mode; the camp window's close (`RestCampController.HandleCloseRestCamp`) hides the window and calls
  `Game.StopMode(Rest)`. So the host stayed in Rest mode with the window open: it could not save ("the game will not save
  now"), and the joined copy kept its #251 menu pause ("the host is in the rest camp"). Both words now raise
  `IRestCampUIHandler.HandleCloseRestCamp` and stop the Rest mode directly if it is still on (`BotCloseCamp`).
- The state check counted that menu pause as a difference: the host's game is not paused while it stands in a
  full-screen window, the joined copy paused itself with it. Every check differed, asked for catch-ups and wrote difference
  reports. A real game bug for any host who stays in the inventory, a vendor, level-up or the camp window. `CompareDigest`
  now notes "paused" without counting it while this copy holds the menu pause. Test: `ActivityTest` "menu pause and state
  check"; twin `digest_menu_pause_judged` caught.

Ran: `tools/build-mcs.sh` against the game libraries ends `coretypes: ok`; `tools/mutants/run.sh --suites ActivityTest
digest_menu_pause_judged`: caught. Whole suite 8078 ok, 0 failed. Not run in the game yet.
