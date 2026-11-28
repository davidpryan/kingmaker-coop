# Playing Kingmaker Co-op with friends

A short guide for the people playing. How the mod is built and tested is in `README.md` and `PROGRESS.md`.

## What it is

Several players share one party in one campaign of Pathfinder: Kingmaker. Everyone owns the game and runs it on
their own computer (Mac or Windows; the two can play together). One player is the **host**. The host's game is the
truth: when the copies disagree, everyone else's copy is corrected to match the host's.

Everything below has only been tried with two copies of the game on one Mac. See "Known limits".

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
- Combat: the host decides hits, damage, deaths and conditions; the others take the host's results.
- Loot, the party inventory, gold and experience.
- What each player puts on their own characters.
- Conversations, line by line: everyone sees the same lines and answers.
- Skill checks inside conversations: the host rolls, everyone gets the host's result.
- Vendor deals: a deal made by any player is made on the host too.
- Rests.
- Pausing.

## When the others load a save

A loading screen for the other players happens when:
- the party travels to another area;
- someone joins (unless they are already in the host's area);
- a level-up, or a story change a conversation could not carry, leaves someone's game different from the host's.
  Their game then asks the host for a save by itself.

If your game seems out of step, press "Out of step? Ask the host for a fresh save". Do not load your own saves
while you are joined.

## Known limits

- **Not yet tested:** Steam invites, and playing on two different computers. So far only two copies on one Mac
  have been run.
- Not yet seen: a conversation that starts a fight, and a vendor window opened by a conversation.
- A level-up made on a client's game may be undone by the next save from the host.
- The world map is host-only, and an area exit clicked by a client is not passed on: the host moves the party.
- If the host leaves, the session ends.
