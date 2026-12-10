# 2026-12-10 Fixture manifest: wrong test saves are caught before they cascade

**Why.** q886: all 21 host loads of `ch1-olegs` landed in the prologue throne room (`build-ch1-olegs` saved the PC's
early save as it was, and that save is in `JamandisMansionThroneroom` at chapter 0), and `varnhold-lot` held the main
campaign. Nothing compared a fixture with what it was meant to be, so each wrong save failed every scenario on it.

**Audit (cloud copies in /mnt/project-files/fixtures, built 2026-12-08, read from the save files):** 41 fixtures, 39 as
intended, 2 wrong: `ch1-olegs` (rebuilt on the PC on 2026-12-09 20:13: Oleg's, chapter 11) and `varnhold-lot` (rebuild
queued on the PC). The PC listing of 2026-12-10 agrees. Chapter-0 ch1 fixtures (stag fort, stag lord, thornford,
tuskgutter) are in their right areas and pass as chapter 1 (PR 910). The throne-room synth fixtures are intended (their
recipes do not move the party). Missing on both machines: ch1-envoy (no recipe), ch4-rage, ch7-house, dlc3-endless,
dungeon-stage, prologue-hall, wildcards-taldor (scenarios on them skip). Watch: ch3-capital, ch6-cursed-king,
ch6-dreamscape, ravaged-synth and epilogue hold a party of 1 (the capital square and the Dreamscape); scenarios that
give a member to a joined player need 2. varnhold-lostlarn is campaign None: the game's own preset says so.

**What changed.**
- `src/FixtureManifest.cs`: chapter, whole area name, campaign, key facts, recipe and purpose of all 49 fixtures.
- Bot: a `# fixture:` header now ends with `H fixture-verify <tag>`; a wrong fixture fails that step (what it should be,
  what it has, which recipe to rerun), the rest of the scenario is skipped, and later loads of it in the run fail at once.
  `H fixture-save <tag>` refuses to write when the game is not the manifest's point. `fixture-check area =Name` matches
  the whole name.
- `fullsuite.py`: audits `local/fixtures/built` before a run (scenarios on a wrong fixture are left out and recorded as
  FAIL for `--rerun-failed`) and verifies each chunk's fixture after loading it.
- `tools/fixtures/audit.py` (save files, no game; CI self-test) and step 5 of `tools/cloud-check.sh`.
- `build-ch1-olegs` now sets chapter 1 and goes to Oleg's, with a fixture-check before the save. Prologue headers say chapter 0.

**Tests.** See the commit. Not run in the game.
