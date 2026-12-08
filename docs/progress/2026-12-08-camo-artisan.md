## 2026-12-08 — Camp camouflage and artisan tier: read-only bot words and two scenarios

Two COVERAGE.md gaps (entry 3 camouflage / first-battle bonuses, entry C artisan tier) got a read-only bot word each and a
scenario. No open pull request touched these files (checked #634-#680 by file list).

- `camp-camo` (`src/Game/GameBridge.Botcamo.cs`): the camp's builders (the camouflage role; the console UI's
  RestRoleCamouflageVm names StatType 42 = SkillStealth) with each Stealth value, `RestController.Status` building check
  (stat, DC, roll, passed), concealment bonus, SpecialBlendIntoTheNight, and each special-role member's
  CampingSpecialAbility. Scenario `tests/scenarios/camp-camouflage.txt` (builds on camp-jobs).
- `artisan-tier` (`src/Game/GameBridge.Botartisan.cs`): per artisan the unlocked tiers (TiersUnlocked vs the blueprint's
  Tiers), top tier, production, plus every kingdom stat as value:rank. Scenario `tests/scenarios/artisan-tier.txt`
  (builds on kingdom-artisan).
- Dispatch: two one-line additions in `src/Game/GameBridge.cs` before the `BotKingdomAction` line.

Ran: `tools/test-quiet.sh Bot Partybot` (only failure: `ambush-wave:27` spawn-check without unpause, not from this change),
and `tools/build-mcs.sh` with the game libraries ended `coretypes: ok`. Nothing ran in the game.

Guessed: that `RestController.Status` still holds the last camp's `RestStatus` after the camp (it may be null on both copies,
and a joined copy does not roll); that a tier unlock (a ConditionsChecker per tier on the blueprint) reads a stat's value or
rank (the bot only prints both, it does not run the condition); the Amiri/Valerie bonuses are only reached through
CampingSpecialAbility.Get(unit blueprint), the first-battle bonus itself is not read.
