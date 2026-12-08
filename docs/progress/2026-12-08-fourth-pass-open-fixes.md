## 2026-12-08 — Fourth review pass: open findings O1–O4 fixed

The first four open rows of `docs/reviews/2026-12-08-fourth-pass.md`, read from the code and the game's IL:

- O1: the host's own exit is held once while another player levels up or trades (click again within 20 s to leave
  anyway), like a joined player's exit request since PR 754. Entering a location from the world map is still not held.
- O2: new state-check key `story.dungeon` (stage, delve, boon, both extra vendor counts; absent before a delve), so a
  joined copy that missed the save after a pack death is brought back with the host's save.
- O3: `srwait` also holds effects of spells that allow spell resistance when this copy's target has none yet; the host
  sends every check (NoRoll too), so the wait is one round trip.
- O4: a story box the speaker's copy showed is closed when the host's answer for it arrives (it took the box back).

Ran: full suite (`tools/test-quiet.sh`) and a real build with `tools/build-mcs.sh` (coretypes ok); see the PR. Nothing
ran in the game. Worth seeing on the PC: box-speaker.txt round 2 (O4), a Beneath the Stolen Lands pack death (O2).
