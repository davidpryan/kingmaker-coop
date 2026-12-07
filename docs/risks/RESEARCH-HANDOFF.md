# Research handoff: finish the walkthrough and wiki pass for 2-player co-op sync risks

Written 2026-12-07 for a Claude in a different project. That project cannot see this one's threads or files,
so this file is self-contained. Read it, then fetch the pages in section 4 and write findings in the format of
section 2. Nothing in the pages you read has been run in the game; say so in every finding.

## 1. Goal

Find the mechanics of Pathfinder: Kingmaker (Owlcat, Steam/GOG, 2.1.7b) that could make the two copies of a
2-player co-op mod (the host and the joined guest) disagree. A "risk" is a mechanic whose outcome depends on
something one copy can roll, decide or see differently: a random roll, a timer, a dialogue or check result, a
party or owner-table fact, a DLC flag, a kingdom event. The mod already has a test rig (fake game, fake Steam) and
in-game scenarios; the research says which of those to build next. It does not change mod code.

## 2. Output format (the existing docs/risks/*.md files)

Each risk is a numbered entry, ranked by (likelihood of desync in normal play) x (how hard it is to notice and
repair). Each entry has:

- **Title** with a tag: `[ch3]`, `[wiki]`, `[knowledge]` (general game knowledge, not re-checked on a page),
  `[guess]` (an inference about the mod), `[web]` (read on a web page).
- *What / where:* the mechanic and the place it happens.
- *Risk:* what can differ between the two copies, and why.
- *Covered:* one of **Covered** (a scenario or switch exists for this exact shape), **Partial** (the mechanism
  is covered, this shape is not), **Gap** (nothing found by grep), or **No** (out of scope or fixture only).
- *Suggested scenario:* a test name in the form `<name>`: the state to set up, the action, and the assertion
  (for example "host with Tiefling in party, guest without DLC; join; assert clean refusal or stand-in, not a
  desync").

Tags follow `docs/game/README.md`. Never write "works" without a run that showed it.

Where the findings go:

| Area | PR (branch) | File on that branch |
|---|---|---|
| Prologue to Chapter 2 | PR 600 (`claude/project-thread-gx7hh2`) | `docs/risks/walkthrough-early.md` (raw lists in `docs/risks/raw/`) |
| Chapters 3 and 4 | PR 598 (`claude/project-thread-kg8a0d`) | `docs/risks/walkthrough-middle.md` |
| Chapters 5 to 7 and DLCs | PR 601 (`claude/project-thread-ypylct`) | `docs/risks/walkthrough-late.md` and `docs/risks/walkthrough-late-sources/` |
| Game systems (wiki pass) | PR 599 (`claude/project-thread-dh588r`) | `docs/risks/wiki-systems.md` |

Add the section you research to the matching file (or a new file in that folder), not to this one. Keep this
file for the handoff only.

## 3. Pages already read: do not re-fetch

Read in full or nearly, from the PR files above: the Gamer Guides and Fextralife walkthroughs for Prologue to
Chapter 4, the Chapter 5 to 7 walkthrough and DLC guides (early parts), the wiki pages *Kingdom*, *Kingdom
events*, *Advisors*, *Camping*, *Condition*, *Companions* (main table), *Respec*, *Polymorph*, and the Kingmaker
part of *Bugs*. Where a page was only partly read, its section 4 entry says which part.

## 4. Missed or unread pages, grouped by area

Each entry says how the fetch failed: **R** = refused (the site or proxy said no), **F** = failed (error or empty),
**T** = truncated (text cut at about 100,000 characters, so read the rest by offset), **N** = not reached (never
tried or only found in search), **S** = stub or shell (page loaded, no content, e.g. age gate).

### 4a. Prologue to Chapter 2 (PR 600)

- **Fandom wiki, whole site** (pathfinderkingmaker.fandom.com), including *Stag Lord* and *Camping*. **F/R.** Gives
  chapter boundaries and boss and camp detail. Read it through the built-in browser (see section 5).
- **Fextralife Camping page.** **F.** Camp events and rest rules.
- **Steam discussion threads** (steamcommunity.com, Kingmaker). **S** (shells or age-gated). Wanted for real bug
  reports.
- **Reddit r/Kingmaker, Owlcat forum, Nexus mod bug pages.** **N.** Community-reported soft-locks and bugs.
- **GOG changelog** (gog.com/forum/pathfinder_kingmaker/changelog/page1). **T** at about 100,000 characters; versions
  1.0.12 to 2.1.7b unread. Shows which old fixes still apply in 2.1.7b.
- **Fextralife patch page, 2.1.7b entry** (27 May 2021). **F**: fix text empty.
- **Gamer Guides walkthrough and quest pages** (Prologue, Chapter 1, Chapter 2) and **Fextralife walkthrough**.
  **T**: endings unread. Needed for late Chapter 1 and the Chapter 2 rest.

No source found yet for: Chapter 1 hex claiming; the end-of-Chapter-1 cutscene and founding sequence; Chapter 2
camp specifics; companion banter and camp scenes; day counts for timed quests beyond the 90-day Stag Lord deadline;
what happens at day 90; the second half of Chapter 1 for Nok-Nok and Linzi. "Thousand Voices" is probably not a
Kingmaker term; check before searching for it.

### 4b. Chapters 3 and 4 (PR 598)

**Not reached:**
- **Kingdom event pages.** gamerguides `kingdom-information/...events-projects-and-regions` and ludo.guide
  `guide/pathfinder-kingmaker/kingdom-information/kingdom-development/events-projects-and-regions`. Matters for the
  event queue, expiry and recurring stat loss (ranked item 1).
- **Companion quest pages:** *Judgment of the Gods*, *Nok-Nok* (Great Mother; Trouble with Goblins), *Unbreakable
  Metal*, *The Lost Brother*, *The Lost Relic*. Matters for ranked items 18 and 32.
- **Chapter 3 minor locations** (Fextralife names them): Shallow Gulch, Precipice Trail, Collapsed Passage (a
  four-switch negative-energy trap), and the Varnhold town page. Matters for items 2 and 22.
- **gamerguides companion-quests `jaethal`** page: found in search, not fetched. Needed for the *Chase my Shadow*
  detail (item 6).
- **Reader-comment pages** (gamerguides `.../comments`): comments say Agai's dialogue differs from the guide, and a
  chest's loot changed with a patch. Mark anything found here `[web, comment]`.
- **Steam discussions** on Hour of Rage and Vordakai bugs: not searched.

**Truncated or thin:**
- **Fextralife Walkthrough**, fetched in two chunks (0 to 100,000, then 100,000 on). The Candlemere and
  Twice-Born Warlord sections were missing from the second chunk. **T.** Read the second chunk again by offset.
- **Fextralife *Chase my Shadow*:** **S/thin**, no trigger, timer or effects.
- **Hour of Rage** (early and late): the battle structure is unclear. Matters for item 5.
- Several pages were stored copies dated Sep to Oct 2026, so they may be stale. Say so when you cite them.

Two things to verify in the repo, not on the web: whether alignment is part of the state check (`src/Session.cs`),
and item 10, which rests on a grep only.

### 4c. Chapters 5 to 7 and the DLCs (PR 601)

**Refused or failed:**
- **Fandom wiki pages:** *Nyrissa*, *The Cursed King/Queen*, *How to Build a Kingdom*, and the *Varnhold's Lot*
  quests. **R/F.** Needed for the chapter 6 and 7 boss detail, the kingdom endgame and the DLC quests.
- **GameFAQs** (PC and PS4 walkthroughs) and **Neoseeker** (*Varnhold's Lot* quest by quest; army and battle
  mechanics). **R.**
- **All Steam discussion threads:** only the interstitial shell came back. **S.** Wanted for player-reported
  DLC-portal soft-locks.
- **Fextralife** *Lantern King*, *Irovetti* and *Endings* pages. **F** (errors). Needed for the final boss phases,
  endings and the secret ending.

**Truncated:**
- **Gamer Guides Royal Palace** (chapter 5). **T** at 100,000 characters: Irovetti's phases, endings and some loot
  are missing. The chapter's end state is unverified.
- **Whiterose Abbey** page. **T.**
- **Fextralife chapters 5 and 6** pages cover only Acts I to V.

**Not reached:**
- **Owlcat forum:** the dungeon DLC seed and the 2.1.7 black-map bug.
- **Reddit and video transcripts:** nothing surfaced.
- **Epilogue slides, New Game Plus, post-credits:** only shells.
- **Battle of Words:** rounds, DCs and the failure penalty.
- **Chapter 7 curse timeout** behaviour.
- **Dungeon floor modifiers and curses**, and where meta-progression is stored.
- **Irovetti kingdom effects.**
- **Systems pass, 3 of 5 target wiki pages:** bard Perform, crafting, Alchemy and the kingdom day tick found nothing.

Most valuable to retry: Steam and Reddit bug reports for these places, the Irovetti and Lantern King pages, the
dungeon DLC seed and save location, and the *Varnhold's Lot* quest walkthroughs.

### 4d. Game systems, wiki pass (PR 599)

Pages are on pathfinderkingmaker.fandom.com/wiki/. The cloud container cannot reach the site: read them with the
built-in browser on the owner's computer, using `get_page_text` with a large `max_chars`.

**Part-read (cut by a tool limit, not exhausted):**
- *Throne room events*: first ~5,000 characters (to about day 65). The rest, and the advisor rank-up tables, matter
  for day-scheduled story events and displeasure counters.
- *Artisans*: first ~6,000. The nine artisans' tier actions and gift tables matter for item randomness.
- *Kingdom projects*: first ~4,500. Exclusive, irreversible choices and timers.
- *Romance*: rules and Tristian only. Valerie, Octavia, Regongar, Nyrissa, Kalikke/Kanerah and Maegar remain (exact-value
  counters).
- *Animal Companions*: first upgrades only. *Companions*: the Varnhold's Lot, mercenary and leaving rules were cut.
- *Kingdom events*: first ~25,000. *Kingdom opportunities*, *Kingdom problems* and *Kingdom buffs* never opened
  (recurring event timing).

**Never opened** (judged low value by that thread, so unchecked):
- Per-companion and deadline quests: *A Matter of Principle*, *The Price of Curiosity*, *Honor and Duty*, *Second
  Breath*, *On the Edge*.
- Mechanics pages: Poison, Disease, Death Effect, Speed, Spellcasting, Saving throws, Initiative.
- *Patch Notes*; recipe and cooking pages; the world map, random encounters and hunting DCs; summon and mount pages.
- Item and spell pages: skipped on purpose.

**Not found:** *Weather* (404). No mechanics page for summons or mounts. The *Bugs* page's Kingmaker list was read in full.

## 5. Sites that block or cut off fetches, and workarounds

| Site | What happens | Workaround |
|---|---|---|
| pathfinderkingmaker.fandom.com (wiki) | The cloud container's proxy refuses it. | Read it with the built-in browser on the owner's computer (it has a real session and is not refused). |
| Fextralife | Some pages error; long pages cut at about 100,000 characters. | Read the rest by offset or in parts. Use the built-in browser for pages that error. |
| gamerguides.com | Long walkthrough pages cut at about 100,000 characters. Reader comments are on a separate `/comments` page. | Read by offset, then the comments page. |
| Steam community | Age gate or an empty shell. | Built-in browser, once signed in on the owner's computer. Otherwise skip and say so. |
| GameFAQs, Neoseeker | Refused. | Built-in browser. Otherwise skip and say so. |
| GOG forum | Long changelog truncated. | Read by offset. |
| Reddit, Owlcat forum, Nexus | Not reached. | Try through the built-in browser. |

A general fact: a summariser that reads a page is lossy. For any detail that matters (a DC, a timer, a flag), find
the same fact on a second page, or mark it `[web, unverified]`.

## 6. Advice on pacing fetches

- Fetch one site at a time and space requests out. A burst from one domain is what gets it refused.
- Once a domain refuses or errors twice, stop on that domain and move on. Record it in section 4 with its code.
- For a truncated page, read the next chunk by offset. Do not re-fetch the first chunk.
- Prefer the page's text over screenshots. Use screenshots only to check a single table.
- Write each finding to the PR file as you go, so a partial run is still useful.
- Cite each page by URL and the date it was read. Note stored copies that are older than the game's 2.1.7b patch.

## 7. What is not known yet

- Whether the wiki and forum pages are the same content as in the game files. Nothing has run in the game.
- Whether 2.1.7b changed anything listed in the older GOG notes. Check against the 2.1.7b entry.
- Which of the mechanics above the mod's existing scenarios already exercise on a chapter 3 or later save. No
  fixture later than `ch2-kingdom` exists, so almost nothing is covered at that stage.

## 8. Status after the fourth pass (2026-12-07)

The pages in section 4 were worked through in one hour (89 page loads). Findings are in a "Fourth pass (2026-12-07)"
section at the end of each of the four files in section 2; each ends with its own "Still unread" list. Nothing has
run in the game.

Now read: GOG changelog pages 2 to 6 (page 2 and 4 have small gaps); Gamer Guides Prologue to Chapter 2 overviews,
Stag Lord's Fort, Hour of Rage (early and late), Royal Palace remainder, House at the Edge of Time, Lantern King,
Rushlight boasting contest; ludo.guide index only; fandom *Throne room events* (all 159,000 characters), *Kingdom
projects*, *Kingdom events*, *Kingdom opportunities*, *Kingdom problems*, *Kingdom buffs*, *Artisans*, *Romance*,
*Animal Companions*, *Companions*, *Stag Lord*, *Nyrissa*, *How to Build a Kingdom*, *Varnhold's Lot*, the five
companion and deadline quests, *Poison*, *Disease*, *Death Effect*, *Initiative*, *Saving throws*, *Patch Notes*.

Still failing, with codes:

| Source | Code | Note |
|---|---|---|
| Fextralife Camping, Lantern King, Irovetti, Endings | S | 404 stubs in the built-in browser too; the cloud fetch is refused (R). "King+Irovetti" not tried. |
| Fextralife Patch Notes | S | index rows for 2.1.7 and 2.1.7b with empty cells; no 2.1.7b text found anywhere yet |
| fandom *The Cursed King* / *Queen* | F | 404 |
| fandom *Random encounters* / world map | N | not reached (budget) |
| Reddit | R | the built-in browser pane refuses reddit.com |
| Steam discussions | S | content-preference wall; not clicked through |
| Owlcat forum | F | forum.owlcat.games has an expired certificate; not bypassed |
| GameFAQs, Neoseeker | R | not retried |
| Beneath the Stolen Lands, Varnhold's Lot quest pages, epilogue, New Game Plus | N | no page found in searches |

Open questions this pass raised: what happens when the Chapter 7 curse's 15 days run out; what starts the "X+60" War
of the River Kings timer; whether the Day 880 Twice-Born Warlord timer moves when chapter 3 ends early.
