## 2026-12-14 — ch6-house-mirrors: 'expect-same flags' after get-flag only; scenariolint expect-same-word

PC rerun round 4 (job 2026-12-14-rerun-round4, main 40acee6f, q31f34fd21001): `expect-same flags -> host '(no 'flags')',
client '(no 'flags')'` at step label 52 (file line 92), after PRs 1015 and 1027. Scenario fault, not sync.

Cause: PR 1027 rewrote the "whole chain" block (first mirror used again) as `H get-flag` / `C get-flag` / `expect-same flags`.
`expect-same <word>` reads the word in the newest H and C answers (TestBot, WordsAfter); get-flag answers "story flag MirrorOrder
= 1 here", which has no word "flags" — only choice-print prints it. Neither side could ever match. The earlier blocks of the
scenario print with choice-print first; this one now does too.

Checks added: scenariolint `expect-same-word` (an `expect-same flags|quests|events|roster|align` whose newest H or C step is not
one of the verbs that print that word; the verb list is every use on main; 3 selftest cases; it finds exactly this line on the
old file); triage label `expect-same-no-word` (setup) for "host '(no 'X')', client '(no 'X')'" with the same word on both sides
(the `cue` case stays `no-conversation`).

Ran: scenariolint 0 findings + selftest; triage selftest; whole suite `COOP_TEST_PORT_OFFSET=3000 tools/test-quiet.sh --par 4`:
10263 ok, 0 failed. Not run in the game.
Rerun on the PC: ch6-house-mirrors (fixture ch7-house).
