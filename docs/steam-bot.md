# The test bot over real Steam

The test bot (`src/TestBot.cs`) normally runs two copies of the game on one machine that meet over TCP on
127.0.0.1. Its Steam mode (`src/Botsteam.cs`) runs the same scripts over real Steam between two Steam accounts:
the host bot opens a Steam lobby through the mod's own Steam host (`SteamGlue.Host`, the window's "Host through
Steam"), and the client bot joins through the mod's own Steam join (`SteamGlue.Join`, with its reconnects).
Nothing here has run on Steam yet.

## Switching it on

Write `autotest/steam.txt` with one word:

- `friends`: a friends-only lobby. The two accounts must be Steam friends (a friends-only lobby lets in only
  friends and invited players; the bot cannot accept an invite).
- `public`: a public lobby. The host is asked before each new player (#278); at the start of a run the host bot
  lets in only its own client, which joins as `Client bot`. The accounts need not be friends.

Without the file a run uses TCP as before, and scenarios with `# needs: steam` are skipped. With it, a copy that is
in a session of the other kind (TCP, or the other lobby kind) leaves it when the run starts, and the roles are
decided again (`<run>.hostlock`, with the head start for the copy named in `host.txt`).

The host bot writes `autotest/steam-lobby.txt` once its lobby is open, and again whenever it hosts another lobby:

```
run <run id>
lobby <lobby id>
host <the host's Steam id>
kind friends|public
written <UTC time>
```

The client bot joins only a lobby written for the run it is in. This file holds a Steam id: it stays in the
autotest folder and is never quoted on GitHub (the bot's result files and logs replace Steam ids already).

## Two macOS users: one shared autotest folder

The roles, the run file and the lobby file only work when both copies see the same autotest folder. With two macOS
users (one Steam account each), use a folder both can write, and point each copy's autotest folder at it:

```
mkdir /Users/Shared/kc-autotest
chmod 777 /Users/Shared/kc-autotest            # read, write and enter for everyone; no sticky bit
# for each copy, as the user who owns that copy (move an existing autotest folder's files over first):
ln -s /Users/Shared/kc-autotest "<that copy's game folder>/Mods/KingmakerCoop/autotest"
```

What the folder needs, and why:

- **Write for both users** (777, or a group both users are in with group write): each bot creates its own files
  there (`<run>.hostlock`, `done-<run>-<process>.txt`, `result-<run>.txt`).
- **No sticky bit** (`/Users/Shared` itself has one, a folder made inside it does not; `ls -ld` must show
  `drwxrwxrwx`, not `drwxrwxrwt`). Files the bots write are `rw-r--r--`: the other user can read them but not write
  over them. The two files both copies rewrite, `host.txt` and `steam-lobby.txt`, are therefore replaced (a new file,
  then a rename over the old one), which needs only write permission on the folder, and is refused in a sticky folder.
  In a sticky folder the run still starts, but `host.txt` may keep naming the other copy (the roles can swap from run
  to run) and the log says "could not write steam-lobby.txt ... (can both macOS users write the autotest folder?)".
- **Read for both** on `run.txt`, `enable.txt`, `steam.txt` and `autotest/scenarios` (the default `rw-r--r--` is enough).

Not supported: a separate autotest folder per copy with a pointer to the other (`peer-folder.txt`). The host lock
must be taken in one place, or both copies could host.

Note: the macOS installer switches the bot off by renaming `autotest/enable.txt`; through the link that switches it
off for both copies.

## Runs

Both copies need the bot on (`autotest/enable.txt`) and Steam signed in (the mod window shows "Host through Steam").

| `steam.txt` | `run.txt` |
|---|---|
| `friends` | `scenarios: steam-join, steam-markers` |
| `public` | `scenarios: steam-markers, steam-public-approval, steam-lobby-recreate` |

`steam-lobby-recreate` goes last: the host leaves its lobby and the client may come back only through the bot.

- `steam-join` (#288): the join, a character for player 2, the state check, a save handoff, and the save timing lines
  on both copies (read the KB, seconds and KB/s in them).
- `steam-markers` (#292): a rejoin through Steam, the clock lines on both copies, a marker pressed on each copy
  found under the same name in the other copy's log.
- `steam-public-approval` (#278, #306): refuse, refused again from memory under the same and under a new name
  without the host being asked, then let in.
- `steam-lobby-recreate` (#293, #327): the host leaves its own lobby at Steam; its transport must open a new lobby,
  and the client's own reconnect must find it. If it has not in 180 s the client bot joins from `steam-lobby.txt` and
  `steam-came-back` FAILs: with accounts that are not Steam friends that is #327's answer "no". Since #327's
  fallback the reconnect also searches for a public lobby carrying the host's Steam id (lobby data `hostid`) when the
  host's presence names no other lobby; `steam-search-host` says whether that search finds the host's lobby. In a
  public run with two accounts that are not friends: `steam-find-host` FAIL with `steam-search-host` PASS and
  `steam-came-back` "by itself" means the search brought player 2 back.

## Bot actions of the Steam mode

| Action | Copy | Answer |
|---|---|---|
| `steam-state` | either | lobby (code and id), its owner and members as self / the host / another account, own Steam id, the `connect` presence |
| `steam-drop-lobby [s]` | host | leaves its own lobby at Steam only (the transport is not told); the client may be away up to 2 x s + 120 s |
| `steam-relobbied` | host | ok once it hosts a new lobby, and whether its presence names it |
| `steam-back` | host | ok once the client is in the session again and nothing is loading (after a drop: only in the new lobby) |
| `steam-expect-drop [s]` | client | waits s seconds for the mod's own reconnect, then joins from `steam-lobby.txt` |
| `steam-came-back` | client | ok "by itself" or "let in as ..."; fail "only through the bot's steam-lobby.txt" |
| `steam-find-host` | client | what a reconnect would look up from the host's presence, against the host's lobby |
| `steam-search-host` | client | whether a lobby search by the host's id finds the host's lobby (#327; "ok: not searched" in a friends-only run; the first call starts the search: use `retry`) |
| `steam-ask-again [s] [name2]` | client | leaves, asks to join again; after a refusal once more under its name, then as name2, every 10 s |
| `set-name <name or default>` | client | the name its next joins use |
| `joinask list / let-in / refuse [name]` | host | the public lobby's waiting players; `list` fails while nobody waits (use `retry`) |
| `joinask remembered <n>` | host | ok when n attempts were refused from memory since the last refuse and the host was not asked again |
| `joinask forget` | host | forgets the refusals (instead of waiting ten minutes) |
| `mark` | either | presses "Mark this moment"; answers the marker's name |
| `marker-seen <n>` | either | the newest of at least n marker lines in this copy's log since the scenario began |
| `log-seen <text>` / `log-seen-run <text>` | either | a line of this copy's log with the text, since the scenario / the run began |

A scenario names its need as `# needs: steam`, `# needs: steam friends` or `# needs: steam public`.
