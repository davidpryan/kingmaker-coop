# 2026-12-08 fixture-day-before-kingdom

PC run of build-irovetti with PR 778: the host's unrest stayed Crumbling, but the joined copy's own daily updates ended its game
first, and the host followed. Rather than reach the other copy's settings, the day jump now comes before the kingdom exists in all
24 `build-*` recipes that jump (kingdom-found after it, then `fixture-set kingdom-day N` instead of `kingdom-sync-day`), so no daily
update runs over the jumped days on either copy. Not run in the game.
