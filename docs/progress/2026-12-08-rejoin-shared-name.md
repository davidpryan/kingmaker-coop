## 2026-12-08 — rejoinhold: a fight pause for one of two key-less players with the same name

Last open finding of the second review pass (L3 of #668). Two players without a key (no Steam: GOG, LAN) who share a
name are one identity to the host (#390), so when one dropped in a fight the other, still in, ended the wait at once.
The wait is now kept by player id for such a name, and only a reconnect naming that id (`RejoinOf`) ends it. #722's
per-copy keys are for bot tables only and do not cover this. New check `RejoinholdTest.SharedName` (fails without the
fix). Whole suite and `tools/build-mcs.sh` (coretypes) in the PR. Not run in the game.
