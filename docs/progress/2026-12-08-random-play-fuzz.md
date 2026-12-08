## 2026-12-08 — Random play on the late-chapter fixtures (soak options `fuzz` and `fixtures`, desync reports)

Goal: find what scripted scenarios miss by letting the bot play at random on 2 to 4 copies from the bot-built
fixtures (chapter 3 to the epilogue, DLC), with the state check comparing the copies all along.

Done (on top of the soak engine, `src/Soak.cs`; docs/soak.md, "Random play"):
- Soak option `fuzz`: five new random kinds, each a short scenario file run with the soak's seeded picks filled in
  (`$who`, `$unit`, ...): `fuzz-fight` (2-6 test enemies, a random copy's character attacks), `fuzz-talk` (the nearest
  real conversation, three random answers), `fuzz-travel` (a random area exit, never the world map, and back; new bot
  action `H soak-exit <n>`), `fuzz-levelup` (experience for a level), `fuzz-kingdom` (1-3 kingdom days and a rolled
  event). Weights 3/3/2/1/1, changed like the other kinds; 0 without `fuzz`, so older soak lines pick exactly as before.
- Soak option `fixtures a,b,c` (`fixture-every <min>`): the soak starts from `Coop fixture a` (`soak-load fixture`) and
  the host loads the next fixture in turn; fixture saves count as allowed soak saves.
- Desync reports for every soak: a failed comparing step writes `autotest/desync-<id>-<n>.txt` with what differed, the
  plan, seed and fixture, and the last 40 steps (`FuzzPlay`).
- Nightly: `tools/overnight/overnight.ps1` runs random play after the soak when the config has `fuzzMinutes`
  (`fuzzOptions`), copies the desync reports beside the summary and turns the night RED on any.

Tests: SoakTest's new fuzz checks (options, picks per copy and seed, fixture change, every `$name` of the five files
filled, the report) and a bot soak on two fake games running `fuzz-talk` with its picks. Real build with the game's dlls
in the cloud: `coretypes: ok`. Whole suite: see the PR. **Never run in the game.**
