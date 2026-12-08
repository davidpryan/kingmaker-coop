# Second review pass: PRs 654–687 (2026-12-08)

An independent bug review of the pull requests opened on 2026-12-07/08, read before they merged, with up to four
players in mind and the new switches taken together. It does not repeat `2026-12-08-game-hooks.md` (#664) or
`2026-12-08-sync-core.md` (#671). Everything here comes from reading code (and, for the save and zone types, the
2.1.7b `Assembly-CSharp.dll` by reflection). Nothing was run in the game.

**Fixed** marks a finding fixed in the pull request that carries this file. Line numbers are on each PR's branch.

## High

| # | PR | Finding | Status |
|---|---|---|---|
| H1 | 671 zonehost | `ZoneConditionsHold` runs in the `AddUnit`/`RemoveUnit` prefix, before the game adds the unit to (or removes it from) `m_Inside`; the game checks `TriggerConditions` after. A condition that reads the zone's units ("the party is in this zone", `ContainsUnit`) gets the wrong answer on the host, so with 2+ players the host holds back its **own** enter actions and tells every copy to skip them (exits the other way round). Solo play hides it (`Players.Count > 1`). | **Fixed**: the unit is put in (enter) or taken out (exit) of `m_Inside` for the check and put back after. |
| H2 | 660 autobackup | The game keeps every campaign's saves in one folder (`SaveInfo.GameId` exists for that). `AutoBackups` lists every "Coop auto backup" save regardless of campaign, so restore can load another campaign's newest backup for everyone, and tidying deletes another campaign's backups. | **Fixed**: only saves whose `GameId` is `Player.GameId` count. |
| H3 | 675 scenesets | A story step's `ReloadMechanic` (107 in the game data; runs on joined copies too) reloads the area on each copy on its own schedule. A joined copy that reloads before the host's new scene list arrives is forced to the host's **old** list, then the new version arrives long after the 15 s settle and `ShouldAsk` asks for the host's save: up to three save transfers per story step with 4 players. | **Fixed**: prefixes on `Game.ReloadAreaMechanic(bool)` and `ReloadMechanic.RunAction` restart the settle clock and, when the host's list is for this area and did not change in the last 5 s, mark it stale (`Scenesets.LocalReload`): the copy keeps its own picks and does not compare or ask until a newer version comes (at most 60 s). Test: `ScenesetsTest.ReloadRace`. |

## Medium

| # | PR | Finding | Status |
|---|---|---|---|
| M1 | 670 srhost | The joined copy's `Ask` in the prefix uses an occurrence for every check; when there is no spell resistance the postfix then `Pass`es (a second one), while the host counts nothing. Each cast at a target without SR puts that copy 2 ahead for caster>target>spell; after the target gains SR (a buff) every host result for it is dropped as late. | **Fixed**: the host decides every check (`Spellres.NoRoll` when there is no roll) and the joined copy no longer passes. Test: `SpellresTest.Counts`. |
| M2 | 675 scenesets | Switch is "both" but not `.MustMatch()`: a joined copy with it off loads DLC scenes the host left out, the very bug it fixes. | **Fixed**. |
| M3 | 660 autobackup | `RestoreLastBackup` with "send my save automatically" off: `RequestHandoff` does nothing, the host rolls back alone and the window says every player is being sent it. | **Fixed**: refused up front; if no handoff starts after the load (turn end), the notice says so. |
| M4 | 654 d20chance | Host decides on every `ModifyD20` d20 of the unit; joined copies never make many of those rolls (perception, round saves under `roundsavehost`, and with #678 poison/disease saves, lock/trap/knowledge). The joined copy's unit\|buff count falls behind and it applies the host's answer to the wrong roll; being behind never looks late, so nothing notices. | **Fixed**: only the d20 of an attack roll or a non-area SR check (read from `Rulebook.CurrentContext.PreviousEvent`, as `ModifyD20` does) is decided and asked, counted per kind (`kind|unit|buff`); maneuvers left out (a joined copy skips them under "prone"). Test: `D20chanceTest.Kinds`. |
| M5 | 656 attackwait | `DriftThreshold` is never set in `src/` (0 = drift rule off, counted only). One swing the host never ran (order cancelled there) leaves the joined copy one ahead for that attacker>target: every later swing waits the full 1.5 s, rolls its own, and the host's dice are dropped as late. The other way round (an AoO only the host made) uses stale dice with no wait. The 1.5 s limit also ignores `LagAllowance`. | **Fixed** (the one-ahead case): per-domain drift rule `DecisionStore.SetDrift`, on for "attack" only, in a waiting form: after 3 late results in a row that differ, the swing waiting now takes the late one (the plain rule changes nothing there and would shift swings that ran ahead in time); the wait is `LagAllowance(1.5, 2, 4)`. Tests: `AttackwaitTest.Extra`, `Lag`. Still open: the AoO-only-on-host (behind) case. |
| M6 | 667 area rounds | Round counts are keyed by the area's name, which can change during its life (round 0 runs before the areafollow pairing exists; the pairing is dropped when the host's list is >4 s old; host-id mapping can arrive late). The count restarts at 0 under the new name: a permanent off-by-one, every pick uses the host's previous round. | **Fixed**: a joined copy counts per local `UniqueId` (`AreaRoundCounter`), seeded from the store's count (after a load: the host's table) and raised when a new name is counted further by the store. Test: `ArearoundTest.Rename`. |
| M7 | 668 rejoinhold | Over Steam a silent drop is seen by the joined copy after 30 s and by the host after 45 s. The reconnect carries `RejoinOf`, so the host removes the old connection through `DropStaleCopyOf` → `DropPlayer(lost=false)` and never takes the fight pause: the fight runs on 30–45 s without that player. Tests use PartyHub, where both sides see the drop at once. | **Fixed**: in a fight the host starts the drop wait after `LagAllowance(5, 2, 12)` s of silence from an in-game player, without dropping them (`DropSilenceCheck`; their word again ends it, and the later 45 s drop takes no second wait); a named rejoin that replaces a connection silent that long, not already covered, notes the wait too. Tests: `RejoinholdTest.Silent`, `RejoinFirst` (3 joined players). |
| M8 | 661 triggerhold | The 3 s hold counts from the joined copy's own load, but the host sends only after its own `OnAreaLoaded`; a host >3 s slower brings the old bug back. It also releases when any one name is ready, but trader areas have 4 RandomActions. | **Fixed**: game-free rule `src/Triggerhold.cs`: a held script runs when every name is picked, or the host has been in this area for 2 s (`LagAllowance(2, 2, 6)`), or after `LagAllowance(15, 2, 24)` s. Test: `TriggerholdTest`. |
| M9 | 664 clickhost walk-up | HoldTriggers / HostOrder rely on the host's copy of the relayed order arriving. If it is cut short on the host (fight starts, path blocked, unit down), the triggers run nowhere and the lever does nothing, with no log line. | **Fixed**: the host sends `clickhost.arrived` when its copy of a joined player's walk-up order uses the object; the joined copy watches (`Clickhost.ArrivalWatch`) and, if neither that nor a state change comes within `LagAllowance(6, 2, 15)` s, sends `local.interact` (whole use, or the chest's triggers) marked `fallback`, with a log line; the host skips the second of a fallback and its own late arrival within 30 s. Test: `ClickhostTest.Fallback`. |
| M10 | 660 autobackup | `RestoreOffer()` lists every save (`UpdateSaveListIfNeeded`, `GetFullPath`, `File.Exists`) on every GUI event while the mod window is open. | **Fixed**: the line is kept for `OfferRefreshSeconds` (5 s of the session clock) and listed afresh after a backup (and its tidy-up), a restore's start and its end. Test: `AutobackupTest.Restoring` (50 calls, no listing). |
| M11 | 669 syncpanel | Rows are keyed by player id and every join gets a new id, so a rejoining player shows twice ("disconnected" and "connected") for 120 s. | **Fixed**: `Syncpanel.Tracker` keys rows by who the player is (host: `MemoryKey` of `_playerKeys`, by id for a shared key-less name; joined copy: the name), so a rejoin replaces its own disconnected row; the tracker is also cleared on `StopFor` and on a mode change (L5 of the 669 review). Test: `SyncpanelTest.Rejoin` (host + 3). |

## Uncertain (check in the IL or the game)

- **661** `GameBridge.Triggerhold.cs:56`: the hook returns early when `!InGame`, which is false during `LoadingProcess`.
  If `ActivateTrigger.OnFactActivate` runs from `Game.OnAreaLoaded` inside the load, the hold never engages. Line 78
  also drops a held trigger whenever `InGame` goes false (reload, save) without running it.
  **Fixed** (call path still unread): the hook and the tick test a loaded area and player, not `InGame`; a held
  trigger is dropped only when the area changed, and (L1) when the host leaves during a hold it runs here in the same area.
- **668**: each reconnect attempt during a hold is cut at 6 s; a Steam lobby join + handshake on a bad link may take longer.
- **673**: after a step back, `Buff.NextTickTime` and `UnitPartWeariness.LastStackTime` keep the old time, so per-round
  buff ticks may stop on the joined copy for up to ~50 min after a 3000 s step.
- **660**: `DlcsaveWrittenPath` falls back to the newest same-name save when the new file is missing, so a dropped
  backup could be logged as made, pointing at the previous one.

## Low

- 674 dispelhost only blocks removal; it never forces the host's success onto a copy whose own roll failed. Left open: forcing would mean calling `Buff.Remove()`/`ForceEnd()` from the postfix; the host's buff list corrects it meanwhile.
- 654 `comp.WithChance = false` on a shared blueprint component is put back only in the postfix (skipped if the original throws). **Fixed**: also kept in a field and put back at the bridge's next tick (not the next prefix: a d20 rolled inside the method could put it back too early).
- 681 dlgactor records the last speaker drawn during an answer, not the first. **Fixed**: `Dlgactor.KeepDrawn` keeps the first.
- 682 dialogcue's cue goes out on the decision flush while `dialog.answered` is sent at once; on a backed-up channel the 1 s wait can lapse.
- 668: once anyone unpauses during a drop wait, a second player dropping gets no pause; the host unpauses at the end even if a player paused on purpose meanwhile. **Fixed**: a new identity in the wait clears the unpause mark; a player's `Pause(true)` during the wait gives up the mod's pause. Test: `RejoinholdTest.PauseWish`.
- 671: zone/trigger events are still sent as skips when the store is full or a value is too long (named in the earlier review, not fixed).
- 671: the fallen-character refusal also covers "triggers" mode, where the joined copy already opened the loot window.
- 665: `exit.answer` with loot=1 now goes only to the asker; its comment still says it tells the others.
- 655: with `summonowner` off, a joined player's summon can no longer be assigned to them.
- 660: `autobackups-made.txt` never drops deleted files; any exception during a restore clears `_abRestoreName` silently; the restore handoff fires 3 s after the load starts even if the game never left the game screen. Two **fixed**: the handoff waits until the game was seen out of the game screen (up to `RestoreWaitSeconds`; test: late load in `AutobackupTest.Restoring`); an exception while a restore waits is logged with the restore's name and the window says to use Sync to Host (no test: no fake path throws there). The ledger is left as it is.
- 669: the tracker is only updated while the light is shown, and `DrawRows` builds GUIContent per row each event. Partly **fixed**: the tracker is cleared when the session stops and on a mode change, so a new session starts with nobody gone; `DrawRows` left as it is (at most 5 rows).
- 671 committed `tools/hook-inventory/inventory.txt`, which is gitignored on main (drop it in the merge).
- Tests: `SpellresTest`, `DispelresTest`, `DialogcueTest` test only helpers; `D20chanceTest` assumes both copies make the same rolls; `AttackwaitTest` never has a swing the host does not run; `ArearoundTest` never renames an area; 661 has no game-free test; 668's drops are all instant PartyHub disconnects.

## Merge notes

- 668 conflicts with main only beside `AutoBackup` (#660) and `SyncPanel` (#669) in the switch constants and list: keep all three entries. Merge 665 before 668 (668's quick reconnect relies on 665's `Arrivals` resend).
- 678 (disease saves under `roundsavehost`) widens M4: more d20 rolls the joined copy never makes.
