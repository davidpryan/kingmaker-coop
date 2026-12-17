## 2026-12-17 — 2-copy memory soak after the autonomy-log fix (#1115): the leak is still there

PC job `2026-12-17-soak-2c-autonomy-leak` (ref 60f934fc = PR 1133, 2 copies, 90 min, `loadprobe handoff=4 hostload=1`):
1196 steps ok, 0 failed, 1124 state checks with 0 differing. Load probe (settled heap inside each load window):

| copy | loads | in-load growth | per load |
|---|---|---|---|
| host (its own saves) | 86 | +8.0 MB | +0.09 MB |
| joined | 42 | +55.0 MB | +1.31 MB |

Before the fix (4 copies, 6 h): joined +0.86-1.00 MB per load. So the autonomy-log fix (PR 1133) was not the cause, or
not the main one; it stays (it does stop the log holding old areas). The joined copy's settled heap went 298 -> 425 MB
in 90 minutes. The bring-back did not show whether the autonomy log was on (its "log on" line is filtered out).

Still known: the growth is on the join path only, inside the load window (from handing the host's save to the game to
8 s after it is back in the game), and the session (game-free) keeps nothing (LoadheapTest). Not known: what keeps it.
Next, cloud only: a per-load census on joined copies of game-global holders (EventBus.UnitSubscribers and
GlobalSubscribers counts, units in those whose entity is not in the current state, RulebookEventBus) and of the game
layer's nested caches, so one run names the holder. The owner asked for no further PC tests after this one.
