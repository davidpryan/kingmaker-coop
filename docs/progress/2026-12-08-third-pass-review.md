## 2026-12-08 — third review pass over PRs 688–729: findings and fixes for the merged ones

Five reviewers in parallel over the night's 42 pull requests (`docs/reviews/2026-12-08-third-pass.md`): 1 High (an
attack of opportunity only on the host leaves that pair one behind; needs the game), 16 Medium, merge-order warnings
for 728, 715/717, 709 and 695/714. Fixed here, all in merged code: clickhost uses counted instead of a 30 s real-time
window, and the fallback wait stands still while paused (M1); scenesets stale lists by the host's reload count, not by
age (M2); the swing hold does not count paused time (M3); partysel finishes only on the host's finish=1 when the host
says (M4); the stand-in is found by name in a later session or after a rejoin (M5); a player's report ask while the host
is busy waits instead of being dropped (M6); scene-tour needs a test save folder and restarts after a finished tour
(M15, L). Findings in open pull requests were sent to their threads. Whole suite 7414 ok, 0 failed (186 suites). `tools/build-mcs.sh`
(game dlls from the project files) builds, coretypes ok. Not run in the game.
