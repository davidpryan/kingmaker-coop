## 2026-12-08 — recipes for Ravaged Capital, Nyrissa and Irovetti fixtures (`build-ravaged-capital`, `build-nyrissa`, `build-irovetti`)

Follow-up to the built-fixtures entry: three scenarios (tags `ravaged-synth`, `nyrissa-synth`, `irovetti-synth`) that build the chapter 6, day 1100 state, set flags and
go to an enter point, using names read from the game's blueprint list (enter points `CapitalSquare_Nyrissa`, `NyrissaHide_Enter`, `IrovettiPalace_Enter`; flags
`NyrissaAlreadyAppeared`, `NyrissaAttackCounter`, `NyrissaNameKnown`, `IrovettiPalaceUnlock`). The list gave no chapter-to-day table, so chapter 6 and day 1100 stay guesses.
Not run in the game. Tests: whole suite run before this commit, see the PR.

Also `build-ch2-curse`, `build-ch3-tomb-exit`, `build-ch3-renown`, `build-ch4-rage-end` for the fixtures PR 623's `choice-*` scenarios ask for (flags `KTC21-1_TrollTroubleStart`, `KTC31_EnvoyVarnholdIntro`, `KTC41_Coronation`, objective `03_CaptureVordakaiEye`, enter point `VordakaiTombLevel1_Enter`; days are guesses; renown uses a raw kingdom day 476).
