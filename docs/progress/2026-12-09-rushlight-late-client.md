# 2026-12-09 rushlight: a joined copy stuck in a cutscene after the host closed the conversation

PC run of build-ch5-rushlight (PR 861 build): the only failure was `expect-instep 90` with no state check. The joined copy never differed: it
was in game mode Cutscene for the whole run. Its log: the conversation `Dialogue_Rushlight_Irovetti_Welcome` "wanted to start here; waiting for the
host to start it" (OnDialogStart on a joined client always cancels and waits for the host's start message), cutscenes "play on by themselves: the
host made no step in it for 60 s". The host had already ended that conversation (`fixture-dialog-close`, 8 s after the copies were in step) and
finished the cutscene `Rushlight_Wellcome`.

Reading: the joined copy's scene reached its conversation command AFTER the host started and ended it, so no host start message is coming and the
cutscene waits for a conversation that will never run. This is probably not only a bot artefact: a host that skips a scene quickly while the other
copy is still loading would do the same [guess, from the logs; no code change here]. Candidate fix (netcode, needs a run to check): when the joined
copy cancels a conversation start, remember whether the host's "conversation over" for that name already arrived and, if so, let the cutscene command finish.

The recipe now waits 30 s (not 8 s) before the first close. Not run in the game.
