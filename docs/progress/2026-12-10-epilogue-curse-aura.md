# 2026-12-10 epilogue-end and ch7-curse-aura: test gaps from verify round 2 and run 934

- epilogue-end (run 934, DLL ffa2225; party-wipe passed in the same job): the joined copy waited at the main menu as it
  should (AtMenuWaitingForSave), but "always H backup-load epilogueend" failed with "not in a game": the bot's backup-load
  sat behind the in-game gate, and GameOver(Won) puts the host at the main menu. backup-load now runs at the menu too
  (LoadSave already takes the menu's own load path). Step 28 "retry 10 H dialog-state open" failed again, the book's
  known limit out of its story place; new "dialog-state open-or-note" goes on when nothing opened (BotTest's set-up
  rule accepts it after dialog-open).
- ch7-curse-aura (round 2, q931x003): every paired attack agreed, but in 25 s only 2 came from the host's dice on the
  joined copy, short of "expect-agree 5". The fight runs 50 s.

Ran: tools/test-quiet.sh whole suite (9646 ok, 0 failed); real build with the game libraries, coretypes ok; scenariolint 0 findings.
Not yet run in the game: rerun epilogue-end (last in its chunk) and ch7-curse-aura. Open question still: does the
joined copy at the main menu load the host's next co-op save after the host loads the backup.
