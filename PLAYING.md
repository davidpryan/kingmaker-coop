# Playing Kingmaker Co-op with friends

A short guide for the people playing. How the mod is built and tested is in `README.md` and `PROGRESS.md`.

## What it is

Several players share one party in one campaign of Pathfinder: Kingmaker. Everyone owns the game and runs it on
their own computer (Mac or Windows; the two are meant to be able to play together, not yet tried). One player is
the **host**. The host's game is the truth: when the copies disagree, everyone else's copy is corrected to match
the host's.

Everything below has only been tried with two copies of the game on one Mac, joined directly. See "Known limits".

## What each player needs

- The same game version: **2.1.7b**.
- **Unity Mod Manager 0.33.3**, installed into the game.
- The mod: a folder `KingmakerCoop` (holding `KingmakerCoop.dll` and `Info.json`) inside the game's `Mods` folder,
  so `<game folder>/Mods/KingmakerCoop`.
  - Mac: the `Mods` folder sits next to `Kingmaker.app`, not inside it.
  - Windows: the `Mods` folder sits next to `Kingmaker.exe`.
- The same build of the mod as the host, and either the same other mods as the host or none.
- **Before playing, delete `Mods/KingmakerCoop/autotest/enable.txt` if it exists.** It switches on the test bot.

The mod window opens with Ctrl+F10 (on a Mac laptop keyboard: Fn+Ctrl+F10).

## Hosting and joining

The host loads their save first. Everyone else only joins: the host's save is sent to them and loads by itself.

**Through Steam** (no addresses, no port forwarding):
1. Host: open the mod window and press **Host through Steam (friends only)**. Then invite friends with
   "Invite friends (Steam overlay)", with the friend list in the mod window, or by giving them the lobby number.
2. Friend: accept the invite (or use "Join Game" on the host in Steam, or type the lobby number in the mod window).

**Direct** (if Steam does not work):
1. Host: press **Host a game** (port 7777). The host's router must forward port 7777 to the host's computer.
   On a Mac, allow the game to accept incoming connections when asked.
2. Host: tell the friend your public IP address.
3. Friend: type that address into "Direct: address", keep port 7777, and press **Join**.

Direct traffic is not encrypted and has no password. Only play with people you trust.

## Who controls which character

At first the host controls every party member. In the mod window the host clicks the name next to a party member
to hand it to the next player. You can only give orders to your own characters. When a player leaves, their
characters go back to the host.

## What is kept in step while you play

- Orders to party members (move, attack, spells and abilities, doors, levers, chests, looting).
- Combat: the host decides hits, damage, deaths (including dead for good), revivals and conditions; the others take
  the host's results. Experience is the host's, exactly.
- Loot, the party inventory, gold and experience.
- What each player puts on their own characters.
- Conversations, line by line: everyone sees the same lines and answers, and the conversation's results happen on
  every copy: story outcomes, characters leaving, someone turning hostile and a fight starting.
- Skill checks inside conversations: the host rolls, everyone gets the host's result.
- Story flags: a change on the host reaches the others within a few seconds, without a loading screen.
- Vendor deals: a deal made by any player is made on the host too.
- Rests.
- Level-ups: a level-up you make on your own character, in the level-up window, is sent to the host and made there.
- Area exits: when you click an exit, the host's game leads the party there. If the host's game asks something
  first (for example the window about loot left in the area), the host answers it.
- Pausing.

## Joining in the middle of a fight

You can join while the host is in a fight (seen once in a test). The host's game cannot save during a fight, so
after about ten seconds you get the host's newest existing save instead, and the mod brings you into step from there.

## When the others load a save

A loading screen for the other players happens when:
- the party travels to another area (also to the world map: the host's game saves there too);
- someone joins (unless they are already in the host's area);
- a level-up made on the host, or a story change a conversation could not carry, leaves someone's game different
  from the host's. Their game then asks the host for a save by itself.

If your game seems out of step, press "Out of step? Ask the host for a fresh save". Do not load your own saves
while you are joined.

## Known limits

- **Not yet tested:** Steam invites and lobbies, playing on two different computers, and a Mac player with a
  Windows player. So far only two copies on one Mac, joined directly, have been run.
- Not yet seen: a vendor window opened by a conversation.
- Travel on the world map is the host's. A client's exit click is passed on, but the host moves the party.
- Someone a conversation turned hostile may not count as an enemy for a player who joined after it happened.
- If the host leaves, the session ends.
