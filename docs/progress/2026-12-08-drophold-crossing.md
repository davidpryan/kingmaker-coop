# 2026-12-08 Main red: DropholdTest after #774 crossed #831

- DropholdTest (from #831) failed on main from #774 (per-recipient save cursor) on; bisected to 0ffc6fe.
- Test-only: with #774 Ann and Cy are no longer paced by Bo's busy lane, so (1) "the save is under way" may only
  require Bo's (Dee's in joinpair) copy to be unfinished, and (2) Ann and Cy can have loaded before Bo's cut, so the
  wait after it returned at once and Bo got no frame to see the cut. The checks now ask for the held recipient only,
  and the rig steps 1 s after the cut. The session code is unchanged.
- Whole suite as 7 parallel shards: all passed, no FAIL.
