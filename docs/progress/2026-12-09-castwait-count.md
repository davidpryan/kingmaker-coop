## 2026-12-09 — castwait: the host's "answered" count includes lost casts

- PC run of `castwait` on main aca7af15: the pair passed 33/0 and the table of 3 passed 42/0. The joined copy showed
  "casts 5 (went 4, lost 1, own after the wait 0)", but the host showed "answered 4". All five answers had arrived:
  none was taken as own after the wait. The host's counter only counted answers sent from RuleCastSpell, not the
  "lost" answer sent from a failed concentration check (`CastwaitHostLost`). The counter now counts both, and the
  bot line says "answered N (went and lost)". This is a statistics fix only; no sync behaviour changes.
- Whole suite: 9053 ok, 0 failed. `tools/build-mcs.sh`: coretypes ok.
