## 2026-12-10 — Research: the real game in cloud containers (fast-verification item G)

- `docs/research/cloud-game.md`: route (Steam's native Linux depot 640826, changed in the 2.1.7b update per SteamDB;
  GOG's Linux build is stuck at 2.1.5d), start without a Steam client (IL of `SteamManager.Awake`: `SteamAPI.Init`
  failing only logs; `steam_appid.txt` stops the restart), DLC off without Steam (`AddPremiumReward.IsDlcEnabled`),
  Xvfb and Mesa llvmpipe (both present in the cloud container), size 30-40 GB, EULA terms, per-copy resources,
  a `--shard k/n` design, six owner decisions and a phased plan.
- Nothing downloaded, uploaded or run in the game; speed and memory under software rendering are unmeasured.
- Docs only. Whole suite (offset 3000) on main a99bf21: `test-quiet: 9330 ok, 0 failed, exit 0, 687 s`.
- On hold (owner, 2026-12-10): no cloud game copies for now; nothing in section 8 is started.
- PR 905.
