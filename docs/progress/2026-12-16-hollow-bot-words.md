## 2026-12-16 — hollow passes from bot words that skipped for no missing thing: eight scenarios

PC job 2026-12-16-hollow68 (main d968183c, pairs) passed these with skipped steps; each first skip ended its scenario. Label:
**SETUP-ERROR** (the test bot), no mod change. Game members: [IL 2.1.7b] read from the libraries in /mnt/project-files/gamelibs
(reflection and ikdasm); [dump] blueprint dump bpdump-out2; [tour] scene-tour.jsonl.gz.

| Scenario | Skip seen | Cause | Fix |
|---|---|---|---|
| coronation-stats, throne-queue | `kingdom-assign KTC41-Coronation -> needs no advisor` | the event has no advisor task (every solution CanBeSolved false [dump]); nothing is missing | `Kingdomsteps.NoAdvisor`: "ok: ... needs no advisor" (test) |
| copy-scroll | `recruit Octavia\|Regongar scribe -> ... none no-spells` | a companion's class levels sit on its AddFacts feature list (OctaviaFeatureList: AddClassLevels WizardClass [dump]); the bot read the unit blueprint only | `BotPartyLib.Candidates` reads `BlueprintUnit.AddFacts` [IL]; scenario gives ScrollOfGrease (not in Octavia's plan [dump]) and names it |
| quest-fails-event | `objective-start Amiri_Q1_TimeFail -> no objective blueprint with a deadline` | AutoFailDays 0 [dump]: its fail is a kingdom event's | `Questclock.PickToStart` takes a whole name without a deadline (test); Obj4_Heal started for the deadline part; datacheck `objective-start-none` |
| timeskip-object | `click {mine} water_clock 300 -> no Direct map object` | the clock is an Approach skill check [tour]; click searched Direct only | click walks the member to a named Approach object (UnitInteractWithObject, as walkup go) |
| kingdom-artisan | `kingdom-artisan-gift -> the game made no gift ... ends0` | `Artisan.ScheduleProoduction` makes nothing while no tier is unlocked; HasGift needs the production day [IL] | the ask unlocks tier 0 and answers ok with the ready day (`Kingdomrisk.GiftAnswer`, test); `kingdom-artisan-gift collect` after the kingdom days |
| rest-drift | `restdrift-break camp -> no banter played and no recipe known` | the early save has neither | the break adds a recipe (stories: unlocks one) on the joined copy |
| dlcitems | `dlc-item-add host -> no item with a DLC restriction in the game's data` | 2.1.7b has none (the PC's own scan) | the bot lends the first item a fresh ItemDlcRestriction for the call; `GetComponent` walks ComponentsArray uncached [IL] |

Guessed, not seen in a game: that the lent restriction behaves as a data one; that the artisan's gift is ready within 120 days and
its CanCollectGift passes on a bare kingdom; that a recipe/story added only on the joined copy is repaired like the others.
Cloud: whole suite (offset 9000, --par 4) 10602 ok, 0 failed (FieldtripTest now expects copy-scroll's Grease give); real build with the game dlls (coretypes ok), preflight on the eight scenarios 154 game steps 0 findings, datacheck
selftest 95/0 and 0 findings, scenariolint 0 findings. Not run in the game.
