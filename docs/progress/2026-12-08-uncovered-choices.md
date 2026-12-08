## 2026-12-08 — Story choices that rewrite later state: envoy choice, raven's random speaker, Pludok (fix + 3 scenarios)

Risk rows (docs/risks/COVERAGE.md on the coverage branch): early item 11 addendum (envoy choice, Dovan, cartloads), middle
item 7 addendum (raven: refuse the name), late addendum item 6 (Pludok's death).

- **Fix, switch `dlgactor`** (src/Dlgactor.cs, src/Game/GameBridge.Dlgactor.cs, one hook): a conversation answer whose
  speaker is "a random party member" is `CharacterSelection.Type.Random` (2.1.7b IL: `DialogController.SelectAnswer` calls
  `CharacterSelection.SelectUnit(answer, manualSelection, true)`, which for Random draws `ControllableCharacters[Random.Range]`
  and ignores the unit the mod sends with an answer). Each copy drew its own speaker, so the answer's actions and the
  following cues could run for another member, ending in "out of step" and a save load. Now the host records its draw
  (postfix on SelectUnit, only inside its own SelectAnswer) and sends it in the `dialog.answered` marker (field `acting`);
  a joined copy playing that answer returns the host's unit (prefix). Missing or not pickable: draws its own, logs once,
  counted. docs/research/rng.md's "Dialog random cues ... None (already driven)" was wrong for the speaker; random cue
  picks (`CueSelection` Strategy Random) are still not covered.
- **Scenarios** (never run in the game): `ch1-envoy-choice` (Dialogue_Jamandi_Official opened by name, crossed clicks,
  flags Envoy (value 1-3), Displeasure_*, SellemiusDealFlag, DovanFled and the kingdom's build points compared; synthetic
  fixture recipe in the header), `raven-refuse-name` (Dialogue_Raven_FirstTalk, walks to a Random answer, compares the
  acting unit and the NameRevealed flags), `ch6-pludok-fate` (late-synth fixture, goto-area HouseAtTheEdgeOfTime,
  Pludock_HATEOT_dialog, the unit HATEOT_MephitPludok's fate and the dialog checks compared).
- New bot words: `dlgactor`, `dialog-open <name> <backup>`, `dlgactor-seek`, `npc-fate <part>`.
- Not known: which answer index is which envoy, whether the raven's refusal is a Random answer (conversation data is not
  in the dumps), whether Pludok's Strength 17 check is a conversation check or a map object's. Dovan's spare-or-kill is a
  separate conversation (Dialogue_AuchDovan) with a fight: only its flag is compared.
- Tests: Dlgactor suite (new), Bot, Wiring, Hookcheck; whole suite before the commit (count in the commit message).
  Real build against the 2.1.7b dlls: coretypes ok; hooks/hooks-2.1.7b.txt regenerated (one new hook line).
