# Similar co-op and multiplayer mods to learn from

Research note, 2026-12-07. Question: which co-op or multiplayer mods, on this game or others, have bug trackers or designs worth learning from for the Kingmaker co-op mod?

Sources marked **[read]** were read in this session. **[search]** means only a search snippet was seen. **[unverified]** means the claim could not be checked here.

## Findings

No co-op mod for Owlcat's own games (Pathfinder: Kingmaker, Wrath of the Righteous, Rogue Trader) turned up in search. The candidates below come from other engines.

### 1. Seamless Co-op (Dark Souls III, Elden Ring, Nightreign) via me3 / ModEngine2 — recommended to study

- Why it matters: it retrofits continuous co-op onto a single-player game. Closest to this mod's job.
- Nexus page for Dark Souls III mod 1895 **[read]**:
  - Sessions are matched through Steam. One player hosts, others join with a shared password.
  - Death respawns at the last bonfire and the session carries on.
  - NPC dialogue and talk events are synchronized **[read]**.
  - Resting resets world state for everyone. A player who rests while others are in boss rooms is pulled out of them **[read]**.
  - Boss deaths and invasions send players to a spectator "limbo" until the party is wiped or someone rests **[read]**.
  - Requires the same mod and game version for all players. Mod compatibility is untested **[read]**.
  - Labelled alpha. The page links a Patreon and a Discord but gives no GitHub tracker URL. It mentions a "GitHub mirror" without a link **[read]**.
- Tracker: me3 discussion #118, "Support for Seamless Coop (and other modengine2 based mods)" **[read]**. The thread shows a load-order problem on Linux with Nightreign. Its last activity was June 9, 2025, so the thread is stale.
- Lessons for us: session-join friction, same-version enforcement, and the "limbo" design for players who die in a fight that others are still in.

### 2. SMAPI (Stardew Valley) — recommended to study

- Why it matters: a mature mod loader with a long multiplayer-related issue history. Most of its problems come from mods that break when players do not match.
- Tracker: GitHub issues for Pathoschild/SMAPI **[read]**. 32 open issues at the time of fetch (stored copy, 2026-10-28). The newest issue was opened October 21, 2026. The page showed no closed-issue count.
- Caveat: Stardew's own multiplayer is host-authoritative, and SMAPI does not own the sync. I did not read the sync design in SMAPI's docs **[unverified]**.
- Lessons for us: how a loader handles version and mod-set mismatch between players, and how its issue tracker separates framework bugs from mod bugs.

### 3. OwlcatModdingWiki (WittleWolfie) — study for engine knowledge, not co-op

- Why it matters: the community reference for Owlcat's Unity engine (Kingmaker, Wrath, Rogue Trader). Useful for finding how the game's systems fit together.
- Search **[search]** showed pages for Beginner Guide, Debugging, Pins, custom UI, and Rogue Trader C# scripts in the mod template.
- The repo page itself could not be read because the fetch was rate-limited. Last update and whether it covers networking are **[unverified]**.

### 4. Baldur's Gate 3 "Versus Mode" — optional

- Turn-based multiplayer mod. Only a news article was read **[search]**. Its tracker was not checked **[unverified]**.
- Could inform turn ownership and shared-state design, if the mod's approach holds up.

### 5. Seamless Co-op on Dark Souls Remastered (Nexus 899) — reference only

- Same author, same design family as #1 **[search]**. Not read further.

### Not pursued

- Unity Netcode / Mirror samples and Valheim co-op: generic netcode references, not mods. Not studied in this pass.
- Tilted Phoques (Skyrim/Fallout multiplayer): C++ engine, not Unity. Not studied.

## Limits of this pass

- Tracker activity was checked for SMAPI and me3 only. The Owlcat wiki fetch was rate-limited and the Versus Mode tracker was not checked.
- No source code from any candidate was read. Findings come from project pages, a discussion thread, and search snippets.
- Owners' own GitHub repos were not accessed through the API. Scope limits in this session allow only the Kingmaker repo.

## Suggested next steps

1. Read the Seamless Co-op author's public documentation for session and sync design, if one exists.
2. Read SMAPI's multiplayer-related issues, sorted by closed, for the mismatch and sync failures.
3. Fetch OwlcatModdingWiki once the rate limit clears, and check whether it has networking or multiplayer pages.
