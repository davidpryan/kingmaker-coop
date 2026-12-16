## 2026-12-16 — "answer n if-open" after this copy's answer ended the conversation is met (hollow68)

PC run 2026-12-16 (job hollow68, main d968183c): six scenarios were HOLLOW on `H|C answer 0 if-open -> skip: no conversation is
open here (an earlier answer ended it ...)`: ch6-house-companions (mine to fix), and ch1-stag-lord-choice, ch1-stag-lord-choice-4,
dialog-cue, day-triggered-talk, spawn-dialog (same words). A scenario that does not know how long a conversation is writes a few
`answer 0 if-open`; when an earlier one already ended it, the next found nothing and counted as a skipped step, although every
answer the conversation had was given. Test-side cause.

`src/Answerended.cs` (game-free): when this copy chose an answer within 120 s and the bot started no conversation since
(dialog-open, start-dialog, talk, scene-talk, spawn-talk, a new scenario), `if-open` with nothing open answers `ok: nothing left to
answer: '<dialog>' ended after this copy's answer N s ago`. A conversation that never opened still skips. Game part: three lines
in `GameBridge.cs` (the answer step and BotAction's first line). Check: `tests/AnswerendedTest.cs`. Real build + coretypes ok.
Not run in the game. PC rerun: ch6-house-companions (and the five others above, which may have further causes).
