# 2026-12-08 fixture-dialog-close

PC runs with PR 796: irovetti and soul-jars saved; nyrissa and ravaged-capital did not: after the area change a conversation opens
(game mode Dialog), no state check arrives and `fixture-save` is refused. New host line `fixture-dialog-close` ends it with the
game's own `DialogController.StopDialog()`; every `build-*` recipe with a goto-area now calls it twice (8 s and 12 s after the
copies are in step). Not run in the game.
