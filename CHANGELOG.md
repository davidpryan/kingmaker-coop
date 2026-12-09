# Changelog

Newest first. Each release lists what merged into `main` since the one before. A release is cut (tagged and published) only after
the game run named in its notes passes on the owner's Mac; until then the version in `Info.json` is the one in the pull request.

## 0.9.6 (cut 2026-12-09)

65 pull requests merged after the 0.9.5 build (#808 to #873). Summary and known issues: `docs/release-notes-0.9.6.md`.

## 0.9.5 (prepared 2026-12-07, not yet cut)

Everything below merged into `main` after 0.9.4 (commit `55b5ca1`), up to #577 (`c1d93ec`). Nothing in this list has been seen working in the game
unless the release notes say so. Fake-game tests pass for all of it; game parts were not compiled in the cloud.

### Sync and game behaviour

- Player 2's solo progress is backed up before the host's save replaces it (#550, #551). New switch `solobackup`, on by default.
- Opt-in switches are really on by default. Earlier, a copy with no `switches.txt` ran with every opt-in off (#523, fixed in #552).
- Enchantments beyond the blueprint's are shared (#546 via #553; switch `itemenchant`).
- An open journal redraws once after quest repair (#547 via #553; switch `journalrefresh`).
- The companion influence figure is logged on a check, not repaired (#548 via #553; switch `influencecheck`, report only).
- Standing units face the host's way (#324 item 5, switch `facing`; #539).
- Game over reaches player 2: the host decides, the joined copy ends its game too (#532 via #540).
- Conversation rewards are not taken twice from the host's loot (#538 via #543; switch `rewardhost`).
- Spell random picks leave buffs to the host; health triggers use the host's decision channel (#370, #387, #433 via #527).
- When the host's save does not load on player 2's copy and the two checks differ, the mod window says so (#330 item 8, #549).
- Steam Cloud is skipped (#351), the lobby search has a switch (#327), and the loading-limit hang is tested (#397), all via #536.
- Party-ask and savebuff fixed after game run B (#545).
- State hash ignores a dead unit's prone time and fatigue clock (#567); run C scenarios: ch2 map travel, camp rest, kingdom events, rng-gens (#577).
- Joined copy never rolls item identification itself (#559).
- Player 2's game-over screen stays open; quest-deadline avoids doom counters (#560).
- Run C scenario fixes: buffparams and roundsave at a spawned enemy, spawn steps for four skipped scenarios (#561).
- State hash: a new default-off opt-in, every 5 minutes when on (#564).

### Frame cost

- The host encodes a whole snapshot only on keyframes when `snapdelta` is on (#544).
- The host's item watcher no longer allocates every second (#525); the item digest rebuilds only when the item signature changes (#533).
- A save is hashed once, not twice, on the host (#554), and once instead of three times on the joined copy (#556).
- Save pieces are read in place on receive, without a 256 KB copy per chunk (#565).
- Design for a lighter mod (`docs/design/efficiency.md`) and its stage 1: one planner for periodic steps (#563).

### Tests, bot and tools

- Bot drives and asserts the party-ask screen from state (#526).
- `tools/gamerun.sh`: one-screen summary of a two-copy game run (#522).
- Scenarios for untested defaults, part 1, and suites for Visiblehold and Pausedeath (#541).
- Tests for link loss mid-fight and mid-dialogue, and for three or four joined players (#542).
- Chapter fixtures: save tags, a chapter check and the first chapter-2 scenario, `ch2-kingdom-day` (#557).
- Run A failures fixed in the bot and scenarios (#524).
- Loop scripts no longer use `mapfile`, so they run on macOS's bash 3.2 (#534).

### Build fixes

- Dotnet build on macOS (#521).
- `Journalrefresh` qualifies `UnityEngine.Time`; the real build had failed on `main` after #553 (#555).

### Docs

- `docs/research/speed.md`: ranked findings on frame cost (#556).
- `docs/research/chapter-coverage.md` and `docs/research/installer-nonwindows.md` (#557, #553).
