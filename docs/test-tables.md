# Test tables: three or four copies in one bot run

A **table** is the copies of the game that play one bot run: one host and one to three joined copies. A two-copy run is
a table of two and needs nothing new. Design: `docs/design/N-PLAYER.md` section 9. Nothing here has run in the game yet.

## Setting one up

1. Make each copy as for a pair (never the real install; on the Windows PC everything on D:). Each copy needs its own
   save folder so two copies never load each other's newest save: `savefolder.txt` in the mod folder, or PR 650's
   `pair.txt` once it is merged.
2. Give every copy of the table **one shared autotest folder**: the host lock (`<run>.hostlock`), `host.txt`, `run.txt`,
   `table.txt` and the result must be in one place. On Windows a junction
   (`mklink /J "<copy>\Mods\KingmakerCoop\autotest" D:\kc\table-a\autotest`), on the Mac a symlink (as in
   `docs/steam-bot.md`).
3. Write `table.txt` in that folder: `size 3` or `size 4` (the host included). Without it a run is a table of two.
4. Every copy needs the bot on (`enable.txt`) and the same build. Write `run.txt` as usual.
5. Give every copy the same switch settings file as the others (a copy without one runs with every switch at its
   default, which the PC's first table run showed).

In a table of three or four each joined bot joins as "Client bot <tag>", a tag made from its own mod folder (the same
every run), because the host remembers whose characters are whose by person and copies with one name count as one
person: on the PC's first four-copy run a rejoining C2 got no character back while the copies shared "Client bot". A
copy still joined under the shared name from an earlier run leaves and joins again under its own when a table run
starts. Two-copy runs keep "Client bot".

The host waits until every joined copy of the table has said it is ready (at most ten minutes), names them C1, C2,
C3 in the order they became ready, and tells each its letter. A copy keeps its letter for the run, also through a
rejoin. A copy beyond the table's size is left out of the run (one log line).

## Script lines

| Line | Runs on |
|---|---|
| `C <action>` | C1 (so every two-copy scenario means what it always did) |
| `C1`, `C2`, `C3 <action>` | that joined copy; skipped ("needs C3") when the table has no such copy |
| `C* <action>` | every joined copy; one result line per copy (`-> C2: ok: ...`) |
| `expect-instep <s>` | every joined copy answers; one line per copy when there are several |
| `expect-same <word>` | the host's newest result against every joined copy that answered the newest client step |
| `H assign <unit> C2`, `H owner-is <unit> C2`, `H pick x any owned C2` | that joined copy's player; `owned C` and `owner-is ... C` still mean "any joined player" |
| `{client}` / `{c1}`, `{c2}`, `{c3}` | the joined copies' player names |
| `{x.owner}` after `pick` | `H`, `C` (for C1) or `C2`/`C3`, so `always H assign {x} {x.owner}` gives back to the right copy |
| `# players: 3` (scenario header) | the scenario is skipped on a smaller table |

`retry` works with one copy (`retry 20 C2 spawn-check`), not with `C*`. Mode checks before a scenario and the hand-over
(`H turn-end`) go to every joined copy. The METRICS lines keep C1's counters only; a soak is still a two-copy run.

The result file has one more line on a table of three or four: `TABLE 3 copies: C1 <build>; C2 <build>`.

## Scenarios written for tables

`n-join`, `n-drop`, `n-pause` (`tests/scenarios/n-*.txt`, header `# players: 3`). Every older scenario also runs on a
bigger table: C2 and C3 only watch, and every `expect-instep` checks them too. That is the cheapest wide check of a
third copy: run the usual list on a table of three.

## Ports

One table uses one port (the default 7777, or `autotest/port.txt` from PR 650 once merged). Two tables on one computer
need two ports and two shared folders.

## Internet conditions on a table (2026-12-08)

Every copy of a table reads `autotest/lag.txt` from the shared folder, so it would put the same line under all of them.
A `lag.txt` in a copy's own mod folder (`<copy>\Mods\KingmakerCoop\lag.txt`, beside `Info.json`) is that copy's alone
and wins; the log says which file it used (`simulated network lag ON (lag.txt in the mod folder): ...`). A line is
numbers or a profile name (`good-wifi`, `bad-link`, `far-flaky`), then optionally `shared` (the host: one upload for all
players, as on a real home line) and `stall <every_s> <len_s>` (the line stops now and then). A home-internet table of
four, for example:

| Copy | Its own `lag.txt` |
|---|---|
| host | `good-wifi shared` |
| C1 | `good-wifi` |
| C2 | `bad-link` |
| C3 | `far-flaky` |

Delay is one way on the sending side, so a player's round trip is its own line plus the host's. Remove the files after
the run (they slow every later session of that copy). Nothing of this has run in the game yet.
