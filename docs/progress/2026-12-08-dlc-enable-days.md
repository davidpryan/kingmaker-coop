## 2026-12-08 — DLC enable days (risk #25): names found, days not

Checked the game's blueprint-name list: the DLC content is switched on by kingdom events and flags (`DLC1-KT-TieflingTwins_*`,
`DLC2-KT-MaegarVarn`, `DLC3-*DepthUnlock`), listed in `docs/risks/deadline-calendar.md`. The enable days are not in the game's
code or in the name list (they are inside the asset bundles), so no day table was made. Docs only; no tests run (no code changed).
