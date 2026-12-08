## 2026-12-08 — bot action move-speed, scenarios encumbrance-speed and deadline-ladder-late (coverage audit)

`move-speed` (src/Game/GameBridge.Botspeed.cs): every party member's movement speed as the game computes it. `encumbrance-speed` compares it on both copies before and after a
heavy give. `deadline-ladder-late` passes the four later ladders of Calendar.cs on the host's kingdom day. Build against 2.1.7b compiles, coretypes ok. Not run in the game.
