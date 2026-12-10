# Running the real game in cloud containers (research, 2026-12-10)

Item G of `docs/fast-verification.md` (PR 902). **On hold (owner, 2026-12-10): no cloud game copies for now.** Research only: nothing was downloaded, uploaded or run in the game, and
no account was used. Tags: **[seen]** read from a source or from the game's code (IL of the 2.1.7b dlls in the project
files), **[guess]** not checked, **[measure]** only the spike below can answer it.

## Answer in short

Reachable, but it is a different machine from the PC and needs five owner decisions (section 7) before any work.
The likely route: Steam's **native Linux depot** of 2.1.7b, started outside Steam with `steam_appid.txt` under **Xvfb
with Mesa llvmpipe**, one **pair per container**, the game install read-only and shared by both copies. The two
things nobody can answer without a one-day spike are **speed** (software rendering on 4 vCPUs) and **memory** (two
copies in 15 GB). Tables of 4 and DLC scenarios stay on the PC unless the owner chooses otherwise. A realistic gain is
"most pair scenarios off the PC", not "8 h -> 1 h": with a copy that runs 2x slower than on the PC, 8 shards bring the
pair part of the suite to about 2-4 h [guess], and the PC stays free for tables, DLC and targeted runs.

## 1. Is there a Linux build of the version the mod targets?

- Steam ships a Linux 64-bit depot (**640826**) beside Windows (640821) and macOS (640825). SteamDB's record of
  **Update 2.1.7b (27 May 2021)** lists all three depots as changed, so Steam's Linux build should be 2.1.7b **[seen]**
  (https://steamdb.info/patchnotes/6757524/). The buildid still has to be compared with the PC's (`appmanifest_640820.acf`,
  research item L9 in `docs/research/installer-nonwindows.md`).
- **GOG's Linux build is stuck at 2.1.5d**, and GOG said in November 2025 that no new builds can be made
  **[seen]** (https://www.gog.com/forum/pathfinder_kingmaker/linux_version_on_the_older_patch_215d/page1). GOG is not a
  route for this mod (hook list and save format are per version).
- Engine: Unity 2018.4.10f1, Mono backend (`gamelibs/README.md`), so the Linux player runs the same managed dlls; the
  mod dll, Harmony and Unity Mod Manager are managed code and load the same way. UMM's Doorstop script (`run.sh`, in the
  mac bundle) already has a Linux branch; UnityDoorstop publishes a `libdoorstop.so`; the Assembly method (patching
  `UnityEngine.UIModule.dll`, NOTES.md) is platform-free **[seen in repo]**. Whether the Linux `Managed/` dlls are
  byte-identical to the Windows ones is **[measure]**: regenerate `hooks/hooks-<version>.txt` from them and diff.
- Fallback: the **Windows build under Wine/Proton** in the container (same files as the PC, hook list identical by
  construction) with WineD3D on llvmpipe or DXVK on lavapipe. More moving parts and slower; only if the Linux depot
  differs from the PC build.

## 2. Does it start without a Steam client?

Read from `SteamManager.Awake` in the 2.1.7b `Assembly-CSharp.dll` **[seen, IL]**:

1. `SteamAPI.RestartAppIfNecessary(0)`; if true, `Application.Quit()`. A `steam_appid.txt` (640820) in the working
   directory makes it return false (Valve's documentation; already how the PC and Mac copies start, NOTES.md).
2. If `libsteam_api.so` cannot be loaded: log and `Application.Quit()`. The file ships in the depot, so it loads.
3. `SteamAPI.Init()`; **if it fails the game logs an error and carries on** (no quit). With no Steam client this is
   the path taken.

So a copy should reach the main menu with no Steam client and no account **[guess from IL; measure]**. Effects:

- The mod's Steam side is off ("Steam invites unavailable"); the bot's copies use TCP on localhost, which does not
  need Steam **[seen in code]**.
- **DLC is off.** `AddPremiumReward.IsDlcEnabled` for the Steam store returns `SteamManager.Initialized &&
  SteamApps.BIsDlcInstalled(id)`, so with Steam down every DLC reads as not owned **[seen, IL]**. Scenarios on DLC
  fixtures (Varnhold, Beneath the Stolen Lands, the Wildcards companion, ...) would fail. Options in decision 5.
- Not recommended: installing a Steam client and signing in inside a container (account use, Steam Guard, one client
  per account), or a Steam emulator (against Steam's terms).

## 3. Rendering: Xvfb and Mesa llvmpipe

- This container already has `Xvfb` (xorg 21.1.12) and Mesa 25.2 (`libgl1-mesa-dri`, llvmpipe) installed **[seen]**.
  llvmpipe offers OpenGL 4.5 core, above what the Unity 2018.4 Linux player needs (GL core 3.2+).
- Start line to try: `Xvfb :N -screen 0 1280x720x24 &` then
  `DISPLAY=:N LIBGL_ALWAYS_SOFTWARE=1 GALLIUM_DRIVER=llvmpipe LP_NUM_THREADS=2 ./Kingmaker.x86_64 -screen-fullscreen 0
  -screen-width 960 -screen-height 540 -force-glcore`, with `autotest/testfx.txt` = `fps 30;quality 0;shadows off;audio off`
  (`KC_TESTFX`). One display per copy, or one display for both.
- No sound card: Unity falls back to no audio; Steam's Linux requirements list no sound card **[seen]**; Wwise's
  behaviour without a device is **[measure]**.
- `-batchmode -nographics` (item F) would skip rendering entirely, but the bot reads real windows; try it on the PC
  first (30 min), and only then here.
- Frame rate: **[measure]**. A guess for a 3D isometric scene at 960x540, low quality, 2 llvmpipe threads: 5-15 fps.
  Game logic waits on frames, so bot steps slow down roughly with it.

## 4. Size, storage, per-copy resources

- Install: Steam lists 30 GB for Linux and Windows **[seen]**; a PC test copy with DLCs is about 39.5 GB
  (`docs/test-pairs.md`). Plan for 30-40 GB per container, read-only.
- This container: 4 vCPU (Xeon 2.3 GHz), 15 GB RAM, no swap, about 60 GB free disk **[seen]**. One install fits; two
  copies share it.
- Per copy: the mod writes only to `Mods/KingmakerCoop/` and the save folder named by `pair.txt`/`savefolder.txt`;
  Unity writes `~/.config/unity3d/Owlcat Games/Pathfinder Kingmaker/` (set `HOME` per copy). A per-copy folder of
  symlinks to the shared install (`cp -as`) with a real `Mods/` folder gives each copy its own writable part without a
  second 40 GB **[guess; measure that Unity follows the links]**.
- Memory: Steam asks 4 GB minimum, 8 GB recommended **[seen]**; two copies plus Xvfb in 15 GB is **[measure]**. Four
  copies (a table) almost certainly do not fit; tables stay on the PC or need bigger machines.
- CPU: game logic plus llvmpipe for two copies on 4 vCPUs is the tightest resource **[guess]**.
- Getting the files in: 30-40 GB per container start. From a bucket in the same cloud, minutes; over the internet,
  10-30 min **[guess]**. The project files folder is a network mount meant for small files and its size limit is not
  known; not recommended for this.
- Fixtures (`D:\kingmaker-coop\local\fixtures`) go to the same private storage; they may hold player names, so never to
  GitHub.

## 5. Licensing

The Steam page binds the game to the MY.GAMES EULA (https://store.steampowered.com//eula/640820_eula_0) **[seen]**:
a "personal, limited, non-exclusive, non-assignable, and non-transferable licence ... solely for personal and
non-commercial use" (6.1); no copying for distribution, renting or sublicensing (6.3); it neither grants nor forbids
installing on servers you rent. Keeping your own copy in your own private storage and running it on machines only you
use is personal, non-commercial use in spirit, but nothing in the EULA says so outright. This is the owner's
judgement, not a legal opinion. Whatever the choice: the files are never public, never in GitHub, never shared.

## 6. Sharding the suite across containers

What exists: `tools/fullsuite/fullsuite.py` plans chunks (longest first from `times.tsv`) and starts each through
PowerShell (`onepair.ps1`, `tablerun.ps1`, `watchdog.ps1`), with Windows paths (`kc-test-<x>\Kingmaker.exe`).

Shape for containers:

1. **Split.** A `--shard k/n` option in `fullsuite.py`: plan as today, keep only pair chunks, give chunks to shards by
   greedy longest-first bin packing on the estimated minutes, the same split on every shard (deterministic, no
   coordination). Tables and DLC-fixture scenarios are left out (they stay on the PC run, `KC_SELECT`).
2. **Run.** A Linux runner beside the PowerShell ones: `onepair.sh` (Xvfb, two copies from the shared install, write
   `autotest/run.txt`, wait for `done-*.txt`) and the watchdog's three rules (silent log 6 min, a copy closed, joiner
   gave up) in bash or Python. Same result files as the PC.
3. **Collect.** Each shard writes `result-*.txt`, `.out` files, kept recordings (`rec/`) to
   `/mnt/project-files/cloudsuite/<run>/shard-<k>/`; one step merges them with `tools/compare-results.py` into one
   summary, and appends to the pass history like a PC run (tagged `linux` so the two platforms can be told apart).
4. **Where shards run.** (a) Claude cloud sessions, one per shard: no extra cost, but 4 vCPU / 15 GB, and a background
   job here is stopped at 2 h, so each shard's chunks are run as several jobs of under 2 h, the session waking itself
   between them. (b) Rented VMs (owner's cloud account): bigger machines (tables possible), long jobs, a cost per hour.
   Cross-container TCP (copies of one pair in two containers) is not needed and not assumed.
5. **Time.** The PC's pair part is roughly two pairs x 8 h = 16 pair-hours. If a cloud copy is s times slower than the
   PC and n shards run: about 16 x s / n hours plus 15-30 min start-up per shard. s = 2, n = 8: about 4.5 h; n = 16:
   about 2.5 h. s is the number the spike must measure.

## 7. Decisions for the owner

1. **Spike or not.** One day of cloud work after decisions 2-4 (phase 1-2 below). Recommended: yes, it is the only way
   to learn s and the memory figure.
2. **Which build.** (a) Steam's Linux depot, fetched by the owner on the PC with Steam's console
   (`download_depot 640820 640826`, plus the DLC depots), buildid compared with the PC's. Recommended: no account use
   from the cloud. (b) The PC's Windows copy under Wine: no download, heavier, slower.
3. **Private storage for 30-40 GB plus fixtures.** (a) A private bucket in the owner's own cloud account with a
   read-only key as an environment secret, and its host allowed in the environment's network policy. Recommended.
   (b) The project files folder, if its limit allows (unknown, slow mount). Nothing goes to GitHub either way.
4. **Licensing comfort** with section 5.
5. **DLC without Steam.** (a) DLC scenarios stay on the PC (recommended to start). (b) A test-only switch in the mod
   that makes `IsDlcEnabled` answer true on test copies (`pair.txt` present), never in a release; it changes what is
   being tested, so it needs its own decision.
6. **Where shards run** (section 6.4): Claude cloud sessions (start here) or rented VMs (cost, owner's account).

## 8. Plan once decided

| Phase | Where, time | Done when |
|---|---|---|
| 0 | PC, owner or a PC session, ~1 h | Linux depot (and DLC depots) downloaded, buildid noted, packed and in private storage with the fixtures |
| 1 | cloud, half a day | one copy at the main menu under Xvfb; `Managed/` hook list diffed against `hooks-2.1.7b.txt`; RAM, CPU, fps, boot and fixture-load times written down |
| 2 | cloud, half a day | a pair runs `precheck` and ~10 stable-tier scenarios; results compared with the PC's for the same DLL; s measured; go/no-go |
| 3 | cloud, 2-3 days | `--shard k/n`, `onepair.sh` and watchdog, result collection and merge, all with game-free self-tests |
| 4 | cloud, one run | 4 shards beside a PC run of the same ref; differences explained; then scale n |

Stop at phase 2 if a copy does not reach the menu, needs more than ~6 GB, or runs more than ~4x slower than the PC.
