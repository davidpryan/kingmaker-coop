## 2026-12-08 — Audit P7: AreaId kept per area

`GameBridge.AreaId` read `Game.Instance.CurrentlyLoadedArea.name` on every call, a native call that makes a new
string each time, and it is read many times a frame (game track, the joined copy's phase after every message, twice
per player per snapshot in `SnapshotHold`, so more with more players). The name is now kept per area object (field
typed `object`, so the coretypes rule holds) and read again only when the area object changes. Outside an area it
throws as before. Compiled with `tools/build-mcs.sh` against the 2.1.7b libraries, `coretypes: ok`. Not measured;
nothing here has run in the game.
