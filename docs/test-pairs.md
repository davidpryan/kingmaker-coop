# Two (or more) pairs of test copies on one PC

Each pair is a host copy plus a joiner copy. Pairs must not share saves or a port. Everything else a copy writes
(its log, `autotest/run.txt`, `result-*.txt`, `done-*.txt`) already lives in that copy's own `Mods/KingmakerCoop`
folder, so it is per copy by construction. The Unity `Player.log` under LocalLow is shared by all copies and is
not used by the bot; read the mod's own log.

## What the mod does (file names are in `Mods/KingmakerCoop` of each copy)

| File | Content | Effect |
|---|---|---|
| `pair.txt` | the pair id, e.g. `1` or `2` (letters, digits, `-`, `_`) | the copy gets its own save folder `KcSaves-<id>` inside its game folder (unless `savefolder.txt` names another), is never seeded from the shared LocalLow saves, and counts as a test copy (Steam Cloud off) |
| `savefolder.txt` | optional folder, relative to the copy or absolute | overrides the default above; still per copy |
| `autotest/port.txt` | a port, 1024-65535; the same number in both copies of a pair | the bot hosts and joins on that port (default 7777) |

The host loads the newest `Coop_sync` save from its own folder only; the joiner receives the host's save over the
connection into its own folder. A fresh pair has an empty folder, so the host starts a new game (`H new-game`, PR 648).

## Set up pair 2 (kc-test-c host, kc-test-d joiner) on D:

Pair 1 stays `D:\kingmaker-coop\local\kc-test-a` / `kc-test-b`. Each game copy is about 39.5 GB: check free space on D:
first (at least 90 GB free; the two copies, plus saves).

1. Copy the working pair-1 copies, including the installed mod: `robocopy D:\kingmaker-coop\local\kc-test-a D:\kingmaker-coop\local\kc-test-c /E /NFL /NDL` and the same for `kc-test-b` to `kc-test-d`.
2. In each new copy delete its old results and saves: `Mods\KingmakerCoop\autotest\run.txt`, `result-*.txt`, `done-*.txt`, and any `KcSaves-*`/old save folder named by `savefolder.txt`.
3. In `kc-test-c` and `kc-test-d` write `Mods\KingmakerCoop\pair.txt` containing `2`. Delete `savefolder.txt` there (or point it at a folder inside the copy, never at a shared one).
4. In both pair-2 copies write `Mods\KingmakerCoop\autotest\port.txt` containing `7778`. Pair 1: write `pair.txt` = `1` and `port.txt` = `7777` in kc-test-a and kc-test-b, and make sure their `savefolder.txt` points inside their own copy.
5. Both copies keep `autotest\enable.txt`. Install the build of this branch (same DLL) into all four copies' `Mods\KingmakerCoop`.
6. Each copy needs its own Steam launch identity as pair 1 does today (same launcher setup, own window, own game folder as working directory). The mod log of each copy prints `Test pair "2": own save folder and port`, `Save folder: saves go to ...\KcSaves-2` and `Bot port: 7778`.
7. Drive each pair by its own `autotest\run.txt` (host copy writes the run; the joiner follows as today). Run both pairs at once.

## Checks after the first double run

- The four logs show four different save folders (pair 1: two folders, pair 2: two folders), none under LocalLow.
- `Bot port:` is 7777 in a/b and 7778 in c/d.
- No `Coop_sync` file appears in `LocalLow\Owlcat Games\Pathfinder Kingmaker\Saved Games` from any pair copy.
- Result files exist per copy and name the copy's own run id.

Game-free checks: `tools/test-quiet.sh Pairtag` (parsing, per-pair folders, two pairs never pick each other's newest save,
conflict detection). What it cannot show is a real double run in the game; that is the next step.
