## 2026-12-16 — hollow passes: story conversations opened by name, not "the nearest talker" (8 scenarios)

PC job 2026-12-16-hollow68 (main d968183c, pairs). Label: **SETUP-ERROR** for all eight; no sync bug. Causes read from the
blueprint dump (`bpdump-out2/dialog.jsonl.gz`); only the SKIP lines came back from the PC.

- **choice-alliance, alliance-projects, ch2-taxes-alignment, jaethal-quest-needs-party** ("nobody within 200 m of Valerie in
  JamandisMansionThroneroom has a conversation to offer"): their fixtures are synthetic (area `*` in src/FixtureManifest.cs: the
  party stays where the base save stood, the prologue's throne room). Now:
  - the alliance question is **Dialogue_JamandiSurtovaThanks** (the answers that set BB_AlliedWithAldori / BB_AlliedWithSurtova are
    in it; its own condition: BlindedByRage/Objective_0003 started). The scenarios `fixture-set objective ... give`, wait for
    `expect-instep`, then `dialog-open` it (alliance-projects also gets `feature dlgspeaker off`, scenariolint answer-suggestion);
  - ch2-taxes-alignment opens **RecruitTest** (no conditions, no speakers; its first line offers Answer_98535 Neutral and
    Answer_98537 Evil: the only Common conversation whose first answers carry an alignment and nothing else) and takes no answer;
  - jaethal-quest-needs-party opens Harrim's quest start **ktc21_Harrim_Q1_Start** (the fixture's party has Harrim, not Jaethal)
    with him in the party and in the reserve.
- **ch1-stag-lord-choice, ch1-stag-lord-choice-4** ("no conversation is open here" in the second round): `talk` opened whatever
  the nearest unit had. Now **StagLordAfterFight** (the Stag Lord's four-way answer list on its first line, each to one closing
  line). It has one decision line, so the crossed clicks happen there; the second joined click answers the closing line and no
  host answer follows.
- **raven-refuse-name** (dlgactor-seek: "no conversation is open here"): no raven conversation has a random-speaker answer. In
  the whole dump only 2 answers are CharacterSelection Random, both in **ForgottenCache_SwampThing**; the scenario opens that book.
- **dlc2-bulette-flag** (book-to-choose: "no choose-character answer can be reached"): Bulette_DLC2_GMBE's 13 answers are all
  Clear. The choose lines are gone; the three plain `book-through` lines (they answer "fail: still open" until the book closes)
  are one `retry 90 H book-through`.

Checks added (every mistake becomes a check): scenariolint **`talker-synthetic-fixture`** (`need talker`/`talk` on a fixture with
area `*` and no travel first; flags the 4 old scenarios) and **`book-through-plain`**; datacheck **`no-random-answer`** and
**`no-choose-answer`** (flag the old raven and bulette lines), with selftest cases.

Verified: the dialog graphs, conditions, speakers and selection types above (dump); [IL 2.1.7b] `BlueprintAnswer.CanSelect` checks
the alignment (`IsAlignmentRequirementSatisfied`) and `AddAnswers` shows by `CanShow` only, so gated answers count on both copies.
Guessed: that `fixture-set objective BlindedByRage/Objective_0003 give` makes the objective Started as the dialog's condition wants,
and that each conversation plays out of place with speakers not required (dialog-open) as the others have.

Checks run: whole suite (offset 3000, --par 4): 10597 ok, 0 failed; preflight with the game dlls on the 8 scenarios 0 findings;
datacheck 0 on them; scenariolint 0 (selftest 167 cases).
PC rerun: choice-alliance alliance-projects ch2-taxes-alignment jaethal-quest-needs-party ch1-stag-lord-choice ch1-stag-lord-choice-4 raven-refuse-name dlc2-bulette-flag
