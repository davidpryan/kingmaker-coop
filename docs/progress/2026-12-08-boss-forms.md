## 2026-12-08 — scenarios lantern-forms, nyrissa-forms, irovetti-forms (coverage audit, boss-phase rows)

The game's own blueprint names (FinalDungeon_LanternKing_1 to 5_final and add_1, C71_Nyrissa and her summons, Irovetti, IrovettiBard, Engelidis) are spawned one after another by the host's bot spawn
(30 hit points, killed), and both copies must hold each under the host's id and stay in step. This is what a hook-free scenario can test about the phases: that every form's blueprint spawns and
fights on the joined copy. The story script that swaps one form for the next and the Battle of Words stay untested. nyrissa-forms and irovetti-forms use the `nyrissa-synth` and `irovetti-synth`
fixtures of PR 642. Written, not run in the game.
