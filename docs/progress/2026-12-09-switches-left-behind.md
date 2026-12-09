## 2026-12-09 — switches a scenario changed survive a stopped game; closers for every switch turned off

PC full suite (9b326b9): from 08:23 two test copies had every switch off in switches.txt. The "switches" scenario turned
safe mode on and its plain closing "feature all on" lines were skipped after a failed step; the bot's own put-back
(`RestoreSwitches`, 2026-12-08 review) lives in memory and was lost when the game stopped, so ~85 later scenarios ran with
every switch off. The full-suite triage is provisional until the PC's rerun with correct switches.
- The bot writes the switches a scenario changed, as they were before, to `switches.txt.before` and deletes it once it put
  them back; `FeatureSwitches.Load` at the next game start puts them back first and says so in its log line.
- `switches`, `combat-check`, `scenetalk-late` end with `always` closers; `motion` ended with `always ... feature motion off`
  (left motion off) and now turns it on. New BotTest check: a switch turned off (or safe mode) has an `always` closer for
  the same copy.
- Test: BotswitchesTest `SwitchesLeftBehind`. Not run in the game. The PC runner should still start a full run from a
  default switches.txt (or the owner's chosen one) on every copy; that script is local to the PC.
