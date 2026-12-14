## 2026-12-14 — The soak's loot steps fill a container first; a kind that never ran is a set-up fault

The 4-hour PC soak (main 814994cd) skipped every loot step (loot.client 248, loot.host 170: "no container with anything
in it within 40 m"): the fixture's area (JamandisMansionThroneroom) has nothing left to loot, and a looted chest stays
empty through every handoff. The report counted it as "skipped", so the kind was never tested and nothing said so.

- `SoakGenerator`: a loot step is now `H fill-container near <member> cheapest 1`, the same on every joined copy
  (`C`/`C*`), then `loot-chest`, `take-all` as before (fill-container is the bot action of #142, used by the loot-chest
  scenario; it skips only when no container at all stands within 40 m).
- `SoakReport`: a kind skipped 10 times or more and never done is a red flag `SETUP-ERROR <kind> was skipped every time`.
- The host's progress file gets one `SOAK-NOTE ... first skip of <kind>: <answer>` per kind, so the reason comes back.

Tests: SoakTest (fill lines before every loot step, pair and table; the set-up flag), whole suite in the pull request.
Not run in the game. Next soak: `act.loot.*.ok` above 0, or a SETUP-ERROR line whose first-skip note says that no
container stands within 40 m (then the soak needs another fixture spot).
