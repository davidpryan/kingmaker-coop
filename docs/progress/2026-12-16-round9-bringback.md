## 2026-12-16 — round 9: bring-back keeps each log's last lines; dlc2-hire-4, sr-wait and twins-taldor-leave need them

PC job 2026-12-16-rerun-round9 (main 3f22df2b). Three failures read from `bring-back.txt` (job patterns `twins|Kalikke|...`,
`DESYNC|save for this copy is due|Saving for the others`, `spell resistance`, `Loading the host`). None could be decided:
the decisive lines were either cut or never matched. Times below are PC log times.

### Set-up fault, fixed here: bring-back cut the host's log before the failure
`collect` kept the first 60 matching lines of each file and 600 in all. In chunk q34eb11561012 (twins-taldor-leave, table
of 3) the host is kc-test-a (`coop-20261215-165735-38424.log`: it writes "Saving for the others", "twins-link", the
"asked for story detail" answers). Its 60 lines ran out at 17:02:06 (step 46, before the trip home); nothing after came
back. The whole file was also exactly 600 lines, so the 600 cap may have cut later copies' logs as well.
- Fix (`tools/pcqueue/pcqueue.py`): per file the first 20 and the last 200 matching lines, with a line saying how many
  were cut between; at most 4000 in all. Check: a new pcqueue selftest case (a 500-line log: the first and the last
  lines come back), which fails on the old code.

### dlc2-hire-4 (table of 4): the resend came after the save-due window; the saves did not bring the hires
- Host (kc-test-c): "Saving for the others: the test bot added Dlc2c1/2/3" at 17:15:28, 17:15:53, 17:16:19.
- Every joined copy: story corrected in place at 17:15:25 (levels 16), then back to the pre-hire party (`story.party
  here=0e9848cc`, levels 15) by 17:15:47; `party.CustomCompanion~ea7c494b.*` host-only from 17:15:53 on, through the
  two later hand-over saves; DESYNC and resend at 17:16:47 (28 s after the last save began), recovered 17:16:53.
- No joined copy logged "a save for this copy is due" (the pattern was asked for; those files have 16 lines, not
  capped). So PR 1067's hold never applied: at the resend the host's check no longer carried `info.save.due`.
- Label: SYNC-BUG (not the save-due window). Either the joined copies did not load the three hand-over saves, or they
  loaded them and the hired characters were not in the party after the load. Which one is not in the logs: no load line
  was asked for ("Loading the host" is a screen notice, never a log line).

### sr-wait (pair): the host's results never came for 2 of 3 casts
- Joined (kc-test-c): sr seen 2, held 2, timed out 2, result came 0; host delays measured: attack 34 at p90 0.02 s,
  castwait 1, sr 1. The link is fast; the joined copy got one castwait verdict and one sr result for three casts.
- Host (kc-test-d): no line about the casts matched (`spell resistance` is only printed on the joined copy).
- Label: suspected SYNC-BUG, the open item of 2026-12-09 (the host ran fewer of the joined player's casts: queued behind
  an attack, or merged by `UnitUseAbility.TryMergeInto`). Not shown; no fix.

### twins-taldor-leave (table of 3): Kalikke in play on the joined copies only
- Joined (kc-test-b, kc-test-c): after the trip home `party Amiri,Harrim,Kalikke,Linzi,Magus,Valerie`, Kanerah gone
  from the reserve; host has 5 levels less (Kalikke is level 5). Story repair refused (it never removes a companion),
  three save asks (17:02:46, 17:03:14, 17:03:40) and no load. Same as round 8.
- Label: suspected SYNC-BUG, host log still missing (cut, above). No fix.

### Bring back from the reruns (job `bring_back`, with this PR merged)
- dlc2-hire-4: `DESYNC|save for this copy is due|Saving for the others|telemetry: loading|host's save|save loaded|asking the host for its current|story corrected|party-add|party-print|owner-is`
- sr-wait: `spell resistance|host decision (sr|castwait) |castwait|Order for|from another player|queued|rolls-stats|ability-use|cast`
- twins-taldor-leave: `twins|Kalikke|Kanerah|Unrecruit|RecruitInactive|scriptunits|story.party|party-print|Saving for the others|asked for story detail|asked to resync|save ask|cannot save|will not save|telemetry: loading|DeactivateTrigger|cutscene`
  plus the three copies' `logs/state/q*-twins-taldor-leave-*` dumps.

Ran: pcqueue selftest (ok; the new case fails on the old code); whole suite (line in the PR). Nothing here runs in the game.
PC: rerun dlc2-hire-4, sr-wait, twins-taldor-leave with the patterns above.
