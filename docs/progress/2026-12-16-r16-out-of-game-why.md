# 2026-12-16 r16: build-prologue-start, the host out of the game for 300 s (SETUP-ERROR, cause not found yet)

PC fixtures job 2026-12-16-fixtures-r15 (main c53d859e), q04d273721001: build-prologue-start failed at step 12 with "the host has
been out of the game for 300 s before step 12", right after `retry 60 H fixture-preset JamandisMansionThroneroom_Enter_Preset`
(Game.LoadNewGame from the game's own start preset). build-ch1-envoy (its base), prologue-join and ch1-envoy-choice then had no
save. The bring-back has no line of that chunk's copies, and the mod logs nothing that says which part of InGame stayed false
(Game/Player, CurrentlyLoadedArea, LoadingProcess.IsLoadingInProcess). Other presets loaded the same way in earlier fixture jobs
(varnhold-lot-road, lostlarn, ch7-house), so the guess is something of the prologue's own opening (an intro, a title, a window
the loader waits on); not decided.

Change (report only): every copy logs "Co-op: out of the game for N s: <the part that is false> (game, player, area, loading,
mode)" 30 s after it leaves the game and every 30 s while it stays out (src/Outofgame.cs, OutofgameTest; GameBridge.OutofgameTick
reads only the members InGame reads). No fix of the recipe until a run says which part it is.

PC rerun: build-prologue-start (then build-ch1-envoy, prologue-join, ch1-envoy-choice). Bring back from the host copy's log:
`out of the game for|fixture-preset|new game from preset|In game:|Not in a game|Exception` and the game's own Player.log lines
with `Exception` from the minute after the preset.
