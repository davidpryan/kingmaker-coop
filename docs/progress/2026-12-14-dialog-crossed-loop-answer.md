## 2026-12-14 — Rerun round 3: dialog-crossed's "answer 0" was Oleg's trade answer

Failure (PC rerun round 3, main aa6b95ba, qa31ee7f21017; failing since 12-08 except one hollow pass): `C answer 0 -> fail: no
conversation is open here` (step label 18 = the second of the client's two clicks); the first click of the pair passed.

Cause (scenario fault; blueprint dump, not seen in a log): `answer 0` is the first answer offered. In OlegDialog_OTPnormal every first
cue offers the hub list AnswersList_0005, whose first entry Answer_0023 needs an earlier answer and is most likely hidden, and whose
second, Answer_0006, is the trade answer: its cues' OnStop is StartTrade, which ends the conversation. So the host's "answer 0" went to
a trade cue, the client's first click of the pair continued it, the trade window opened and the conversation ended before the
client's second click. The header already said "an answer can open the trade window". GUESSED: which answer was offered first on the
PC's save (the chunk log keeps only the FAIL line).

Changes: every click names Answer_0026 (no conditions; its cue Cue_0027 offers the hub list again), so the conversation stays open
whichever click runs; the host reaches the hub with `retry 30 H answer Answer_0026 walk` (as ch1-end-chapter-switch does in this
conversation). A client click on a line the host has left is still the crossed click under test; a client on a line without that
answer answers skip, not fail.
Check: none added. Triage already labels this failure `no-conversation` (setup); a static rule would need the game's order of
offered answers on the fixture's save (answer conditions the dump cannot evaluate), so datacheck cannot tell which answer "0" is.

Checked: datacheck (answer names exist and are reachable) 0 findings; scenariolint 0; preflight --static --changed and full preflight
(gamelibs), 0 findings; whole suite (see the PR). Not run in the game. Rerun on the PC: dialog-crossed. If it fails again, bring back
the host's and the client's "chose '" lines and the dialog-state lines of the scenario.
