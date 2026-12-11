## 2026-12-11 — Queue pre-flight: two set-up faults found in the last PC run (cloud only, not run in the game)

Checked every scenario named in the queued jobs (76 files; plus `fact-data-grapple` from PR 982, in a temporary copy):
full preflight with the game dlls, `--static`, scenariolint, datacheck, fixture audit. No finding in any scenario file.
Fixture audit: 4 saves in the project's fixtures folder differ from the manifest (ch1-end, ch1-olegs, ch1-tuskgutter,
varnhold-lot); ch1-end and ch1-olegs are used by queued `ch1-end-chapter-switch` and `camp-cutscene-interrupt`: those
saves may be old copies of the project folder (the PC has its own); the PC's build step must rebuild them. Not changed here.

| Scenario (last PC run) | Cause | Change |
|---|---|---|
| dlc2-centaur-check (HOLLOW, "no conversation opened") | `BlueprintCue.CanShow` (2.1.7b IL) is false for a cue whose speaker is a unit blueprint when that unit is not in the area; `DialogController.StartScheduledDialogImmediately` then finds no first cue ("could not select first cue") and ends the conversation unseen. Both first cues of `CentaursvsSettlers_DLC2_end_dialog` name a speaker (DunswardsCentaurLeader, CultistBoy) and none stands on the road. The flag set by PR 961 was necessary but not enough. `Dialogue_StrenghtCheck` (auto-check-memory) has no speaker, which is why that one worked. | `dialog-open` now wraps the start in `DialogController.MakeSpeakersNotRequired()` and gives it back when dialog-state sees the conversation end, or after 30 s. Fixes every scenario that opens a speaker dialog by name (ch6-pludok-fate, ch7-storyteller, ch7-word-battle, ...). |
| rng-gens (NOT-RUN, "host's copy was not in the mode") | Not known: the chunk log of that run was not kept (only chunk 1). It ran straight after rest-encounter, which ends with `backup-load` + `wait 45`; a copy still settling after a load (arrival cutscene, dialog) is refused by the one-shot `mode-check`. The scenario's own header has no fault (the fixture-less default start mode is right; the job `rng-gens-alone` starts after `main`). | `mode-check` is now repeated every 3 s for up to 60 s before the scenario is skipped (host and joined copies). |

Checks added (every mistake becomes a check): `DlgactorTest` wiring check (the dialog-open word must call
`MakeSpeakersNotRequired` before it starts the conversation and give it back); `BotTest` check "mode check: a copy
still settling ... is asked again" (the old persistent-refusal test runs with the settle time 0).

Tests: `tools/test-quiet.sh --par 4` (offset 3000), full mod build with coretypes ok (preflight run builds it).
Not run in the game: the dialog-open fix (IL reading only) and the mode-check repeat. If dlc2-centaur-check still shows
no conversation, the next suspect is a start refused for "first speaker busy in cutscene" (the fixture's opening cutscene).
