## 2026-12-15 — the PC queue builds fixtures unattended: job kind "fixtures" (fullsuite KC_BUILD)

PC job 2026-12-15-build-fixtures (main 5437b8c4) was `--kind scenarios --scenarios build-dungeon-stage,...` and ran 0
scenarios: fullsuite's planning loop skips every name starting with `build-` (recipes stay out of normal runs). 8 scenarios stay
skipped for want of the fixtures dungeon-stage, ch4-rage, wildcards-taldor and prologue-hall (fixture audit on the PC: 44 ok, 5
in the manifest but not there). Set-up/runner gap, not a sync bug.

- pcqueue: kind `fixtures` (names required; never batched) passes its names to fullsuite as `KC_BUILD` with the full tier. A
  `scenarios` job that names a `build-*` recipe is refused with the fixtures command (the check for this mistake).
- fullsuite: `build_plan()` orders the recipes (base fixture from the `# fixture:` header, else ch1-olegs; a base another recipe
  of the job saves, or a missing one, is built first; ch1-olegs and prologue need a hand-loaded save and are left out with the
  reason). Each recipe runs alone on the first pair; when it passes, the save it wrote in the pair copies' `KcSaves-<pair>` is
  audited alone and installed into `fixtures/built` (older save of the tag to `fixtures/replaced/<run>/`, a bad one kept in
  `fixtures/incoming/<run>/`). Then `check-<tag>` and the other named scenarios run with the new fixtures. Only test copies and
  `<KC_LOCAL>/fixtures` are touched; the owner's saves never.
- Selftests: fullsuite 12 new checks (order, auto-added base, by-hand bases, unknown names, the new save picked by tag and time,
  install/refuse/replace); pcqueue 5 (refusal, fixtures job accepted and not batched, KC_BUILD and tier passed to fullsuite).
- `--plan` with KC_BUILD prints the builds in order (plan.txt of the job).

Unverified until the first PC job: which pair copy writes the host's save (both are searched), that Copy-Item keeps the
modification time of fixtures copied into a copy's save folder (a save from before the build is never taken either way, since
the newest one written during the chunk is picked), and that the recipes themselves pass.
Ran: fullsuite --selftest, pcqueue --selftest, a --plan dry run with KC_BUILD; whole suite (line in the PR). Not run in the game.
