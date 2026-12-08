## 2026-12-08 — Stand-ins found again after a rehost or a rejoin (risks B3, B4)

Rows B3 and B4 of `docs/risks/n-player-edge-cases.md` (PR 756). Game-free only; nothing here has run in the game.

What was still broken on main (new fake-game checks in `tests/StandinTest.cs`, failing before this change):

- B4 (`StandinRejoins`, `StandinRejoinsOwnerGone`, "seats" off): Bo, Ann's stand-in, loses his link and comes back
  with a new id. The host kept `1->2`, and Ann's copy had already sent its choice this session, so it never sent it
  again: Ann away, the host played Amiri, not Bo. With Ann gone at the time, her copy cannot send anything at all.
- B3 with two players of one name (`NextSessionSameName`): the host lists the second as "Bo 2"; after a rehost the
  other Bo joins first, is "Bo", and Ann's copy (which finds the stand-in by name since PR 735) named him. The plain
  rehost case (distinct names, `NextSession`) already passed on main since PR 735.

The change:

- Host: `StandinBook` keeps each stand-in's identity (the memory key, as party memory and give-back use it; none for a
  key-less name two players held, #390/M10) beside the id. A Hello that lets a player in calls `StandinRejoined`, which
  moves every choice of that person to their new id (`StandinBook.Rejoined`). Fixes B4 also while the owner is gone.
- Client: the choice is sent again whenever the name finds another id than the one sent (`_standinSentTo` replaces the
  bool), so the owner's own copy and mod window follow Bo's new id.
- Client: names are compared without the host's " 2" suffix (`Standin.BaseName`); a choice made while two players had
  that name is not sent again after a Welcome (the host stands in), and a choice with no name known is never re-sent
  by id alone.

Left open: a player of the same name who was not there when the choice was made and joins before the right one in a
later session is still taken for them (the lobby carries no identity to the joined copies; that needs a protocol field).

Tests: `tools/test-quiet.sh Standin` 79 ok; whole suite (offset 3000): `test-quiet: 7813 ok, 0 failed, exit 0, 649 s`. Twin `standin_rejoin_kept` caught.
Scenario for a run: none for the rejoin yet; `tests/scenarios/n-standin.txt` covers the stand-in itself. A run would
be: `seats` off in every copy's `switches.txt`, C1 names C2, C2's link is cut and comes back, then C1 opens a full-screen
window: `H owner-is {p1} C2` must pass and `H standin` name C2's new id.
