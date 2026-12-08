## 2026-12-08 — second review pass over PRs 654–687 (five fixes, eleven open findings)

An independent read of the pull requests opened on 2026-12-07/08 (dice, host-decided world state, session and
network, backups and the sync panel), with four players and the switches taken together. Findings ranked in
`docs/reviews/2026-12-08-second-pass.md`. Fixed here, on top of #660, #670, #671 and #675: the host's zone condition
check sees the zone's units as the game's own check does (H1); backups and restore are limited to the campaign in play
(H2); srhost counts every check on both sides (`Spellres.NoRoll`, M1); scenesets is `.MustMatch()` (M2); restore is
refused when automatic saves are off and says so when no handoff could start (M3). Whole suite 6688 ok, 0 failed;
built against the 2.1.7b libraries (`tools/build-mcs.sh`, coretypes ok). Not run in the game.
