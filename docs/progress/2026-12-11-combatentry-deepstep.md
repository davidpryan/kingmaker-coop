## 2026-12-11 — Cloud check of the unproven: early fight start fixed (combatentry), host's deep state hash starved under 4 fps (reports)

Cloud only; nothing here has run in the game. Owner's ask: get as much confidence as possible without the PC.

**1. A joined copy starting a fight before the host (unhooked-drift row 1): real, fixed.**
- Evidence in kept PC logs (`/mnt/project-files/`, 54 joined-copy and 46 host logs, telemetry "combat ended/started on this
  copy"): 24 end-then-start within 3 s on joined copies, 3 on hosts. One (rerun886, c-client 2026-12-09 18:03:41, StagLordFort)
  ended and restarted every ~0.5 s for 10 s, the rhythm of MatchCombat's two-correction leave at four snapshots a second.
- Cause: the old rule takes a unit out of combat when the host's snapshot has it out on two corrections in a row; a fight this
  copy's game started first (the joined player's own character walks here one trip before the host's copy) is ended
  before the host's "in combat" can arrive, and the game's next TickUnit starts it again.
- Fix (`src/Combatentry.cs`, switch `combatentry`, client, on): a unit this copy put into combat while the host still had it out
  keeps its fight for a grace (`Session.HostWait("combat", 1.5, 4)`); a unit the host had in combat and took out leaves after
  two corrections as before; a fight the host never starts still ends after the grace. One log line per held fight (first 10).
- Test first: `CombatentryTest` (host + three joined players on LAN, bad-link-like and far links): the old rule restarts the
  copy's fight 1, 1 and 2 times (4 in all), the new rule 0; never-started fight ends after the grace; host's end unchanged.
  Twin `combatentry_no_grace` caught. [guess] each restart was a party combat start for the game (turn-based set-up, initiative).

**2. A joined copy rolling its own spell failure on a replayed host-owned or AI cast (row 2): no sign, left Low.** No line in
the kept logs; every effect it can change is carried by an existing correction (`docs/research/unhooked-drift.md`). No fix.

**3. reports and attack-wait (PC run 2026-12-10-fix-threads-pairs-1, copies at 0-3 fps).**
- reports: **a real fault that only low frame rates show.** The host's deep state-hash step waited for a frame without the
  heavy 0.25 s snapshot lane (`Cadence.HeavyDue`); below 4 fps that lane is due in every frame, so the host never finished a
  deep (forced) round and no joined copy ever had a result ("player/party/area: no result yet" while the copy had hashed its
  own half). Fix: `Cadence.HoldsWork` waits at most one frame in a row and never in a long frame, as deferrable lanes do.
  `CadenceTest.SlowFrames`: at 1, 3 and 3.9 fps the old rule ran the step 0 times in 120 frames, the new one every frame;
  at 60 fps a heavy frame is still skipped once. Twin `cadence_work_starves` caught.
- attack-wait: no fault in the data. "host lines 2, here 2, agreed 2 of 2, unpaired 0": the fight made 2 attacks inside the
  check's retries at 0-3 fps, where 5 were wanted. That run also had no lag.txt (fixed since by #980). Rerun as queued.

**4. Queue preflight:** PR 986 (dlc2-centaur-check conversation, rng-gens mode check).

Checks: whole suite (`tools/test-quiet.sh --par 4`) 10077 ok, 0 failed; `tools/build-mcs.sh` with the game libraries:
`coretypes: ok`, hook list unchanged; replay corpus 8 recordings, 0 changed; twins 2 of 2 caught.
PC: `reports` (and attack-wait) as queued; any fight started by walking in shows "kept for up to" on a joined copy.
