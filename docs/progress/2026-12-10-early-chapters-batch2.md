## 2026-12-10 — Early chapters, 4 players: PC batch 2 results and fixes

PC batch 2 (BIG-DIPPER, main 970bd21; run by the "Sort overnight failures" thread): build-ch1-end ok (fixture holds its checks);
choice-curse-branch-4 PASS 71/0/0, choice-faction-4 PASS 95/0/0, dlc2-lostlarn-traps-4 PASS 99/0/0 (first 3-4 player runs of
chapter 2 kingdom events, the chapter 3 faction quest and Varnhold portal travel: all four copies agreed). Fixed here:

- **ch1-end-chapter-switch (2 and 4 copies): FAIL at "answer Answer_0020 walk"** - Oleg's first line Cue_0045 offers the game's
  continue answer as one answer ("1 offered"), not an empty list, so walk never continued. walk now takes a lone Continue answer
  and names the offered answers when it waits. The new fixture loaded and verified on all four copies; Oleg's conversation opened
  and every copy showed the same cue.
- **ch1-oleg-defence-4: FAIL living host 6, every joined copy 12** - set-up, not sync: the game's auto-pause at combat start
  paused the host after wave 1; wave 2 was made while paused ("NOT in the area yet") and stayed out of the host's area, while the
  joined copies already showed it; clear-enemies then waited on the pause too. Both oleg-defence files unpause after the waves
  and after clear-enemies. (Joined copies show a crowd before a paused host adds it: a transient difference, noted, not changed.)
- **ch1-stag-lord-choice-4: PASS-SKIPS** - three joined clicks in a row did not cross: C1's answer was taken, C2's then took the
  next line's only answer (DefaultExit). Now one joined click crosses the host's at a time (C2, then C3). Like the original, it
  talks to the nearest talker (the gate bandit, Dialogue_MainGate), not the Stag Lord's choice.
- Whole suite: `test-quiet: 9717 ok, 0 failed, exit 0, 691 s`; scenariolint, preflight --static and the game-dll preflight on the 3 changed scenarios: 0 findings. Not rerun in the game yet.
