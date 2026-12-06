# Game run B (rerun of run A's failures) on 0.9.4 + #524 + #525, 2026-12-06

Built from main at a6a737e with `tools/build-mcs.sh` (COOP_SKIP_REGEN=1: regen needs bash 4, macOS has 3.2), `coretypes: ok`.
Two test copies, one Mac, 127.0.0.1, bot-driven, no clicks. PR 526 was not merged: party-ask-save / party-ask-out not run.

- `results/`: result files per run.txt line (223311 repair-party, repair-levels, party-ask; 223644 savebuff, attack-agree, pit;
  224004 fizzle, area-follow, crowd-delta, motion, click-feel; 224625 mercenary-ask, dialog-check-decide, quest-deadline,
  story-box), the 15-minute soak and its progress file.
- `logs/`: excerpts of each copy's log, home folder replaced with `~`.
- `gamerun-summary.txt`: summaries; in the soak report, "before" = this run B and the unlabelled block = run A (argument order).
