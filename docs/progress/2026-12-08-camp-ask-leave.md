# 2026-12-08 camp-ask leaves the camp

The PC's edge rerun (19 passed, 4 failed) showed camp-ask leaving the host in mode Rest. Its own failure (paused
host=False here=True) is PR 804's. The camp still being open then stopped cutscene, lootwin and held-switch at their
mode check.

- New host step `camp-leave`, used with retry: ok once the game is out of Rest mode. On the camp screen (phase Manage)
  it calls RestController.Stop(), as the screen's cancel does. If the screen is still open 10 s later, it does camp-go.
  In phase Camp it does camp-continue (Stop left the game in Rest mode there, PC 2026-12-08). In later phases it waits.
- camp-ask runs `always retry 60 H camp-leave` before the backup load that #845 added at its end, so the load does not start from an open camp.

Ran: whole suite, 8542 ok, 0 failed; `tools/build-mcs.sh` with `coretypes: ok`. Not run in the game yet.
