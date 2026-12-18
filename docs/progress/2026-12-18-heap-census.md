## 2026-12-18 — Heap census per load (#1115): name what a joined copy keeps

After the autonomy-log fix the 2-copy soak still showed the joined copy +1.31 MB per load of the host's save, the host
+0.09 MB per own load (`2026-12-17-soak-2c-autonomy-verify.md`). The owner approved one more 2-copy run to find it.

With switch `loadprobe`, after each probed load the game layer now counts (`GameBridge.Census.cs`, game-free diff in
`src/Heapcensus.cs`): the game's EventBus (global subscribers, unit subscribers, and how many of those units are not
in the game now), every static collection of RulebookEventBus, every static collection field of the mod, every
collection one level inside the objects GameBridge and the session hold, and Unity objects alive by type. The log line
`Co-op: heap after a collection, census after load N (...)` names what grew since the last load and since the first
(the soak's bring-back keeps lines with "heap after a collection").

Tests: HeapcensusTest (new), whole suite before the PR. Real build with the game dlls: `coretypes: ok`. Not run in
the game. Next: one 2-copy soak with `loadprobe handoff=4 hostload=1`; read the joined copy's census lines.
