## 2026-12-10 — final run 906b: ch3-kingdom-queue, deadline-ladder-ch3 (story.hours/kingdom behind after the Varnhold fight)

The build of run 906b did not have #915 (252 hooks, no flagecho; deadline-ladder-ch3 failed at step 19, the old line
numbers). But its logs show what #915's "clear-enemies" alone would not have fixed: with the tutorial closed (#897) the
fight on returning to VarnholdStockade starts with a player's auto-pause, which pauses the host too ("Paused by ...'s
auto-pause", mode Pause from then on). A kill made while paused applies only when the game runs, so the fight never ends,
and the host's due save ("will not save now (combat)") never comes. The host does send a due save as soon as it can
(LoopbackTest "goes ahead once it can"); the fight not ending is the test's set-up. Both scenarios now run
"H unpause", "H clear-enemies 300", "H unpause" after each return from the kingdom screens.

Not done: syncing the kingdom's events/regions/leaders without a save (a larger design; in real play the fight ends and
the save follows).

Tests: COOP_TEST_PORT_OFFSET=9000 tools/test-quiet.sh (whole suite) 9526 ok, 0 failed; preflight --changed 0 findings. Not run in the game.
Rerun on the PC with a DLL that has #915 and this: deadline-ladder-ch3, ch3-kingdom-queue.
