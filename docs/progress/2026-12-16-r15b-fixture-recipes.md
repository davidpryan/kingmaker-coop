## 2026-12-16 — fixture recipes for prologue-join and ch1-envoy-choice (hollow rerun)

Both had no save to run against: prologue-join's "prologue" fixture is the PC's early save (party of six, no guest to recruit;
`need talker -> nobody ... has a conversation to offer`), and ch1-envoy had no recipe at all (NOT-RUN / hollow). Label:
**SETUP-ERROR** (fixture). No mod change.

- `build-prologue-start` (new fixture `prologue-start`): a NEW GAME from the game's own preset JamandisMansionThroneroom_Enter_Preset
  (main character alone, no flags, no companions, no CharGen; areas dump). The StartGame preset was not used: it opens character
  creation. The scene tour has the reception's spawners in that area (Linzi, Amiri, Harrim, Jaethal, Valerie, Jamandi, ...).
- `build-ch1-envoy` (on prologue-start): the envoy choice is Dialogue_Jamandi_Official Answer_0012/0013/0014 at the prologue's
  reception, gated by CueSeen of Lander's or Natala's Cue_0001; the recipe opens Dialogue_Lander, ends it, founds a bare kingdom.
  Manifest: ch1-envoy is now chapter 0 in JamandisMansionThroneroom with a build script; ch1-envoy-choice's header follows.
- Check: the manifest entry of prologue-start holds `party 1`, so the bot's fixture-verify after each load (and fixture-save in the recipe) refuses a save that is not a party of one, which is what the old "prologue" fixture was.
- prologue-join: on prologue-start it opens Dialogue_End (the prologue's last talk, whose cues recruit Valerie, Harrim, Jaethal,
  Linzi, Amiri by the story's Recruit action) and walks it with fresh answers until it closes; who joins depends on the host's
  rolls, so only "same party and owners on every copy" is asserted.

Verified [IL 2.1.7b]: CueSeen reads Player.Dialog.ShownCues; DialogController.PlayCue adds to it. Blueprint dump: the conditions
above; areas dump: the presets. Guessed: that fixture-preset starts the prologue cleanly from that preset; that Dialogue_End and
Dialogue_Lander play out of their place (dialog-open, speakers not required) and Dialogue_End's Recruit finds its spawners' units.
Not run in the game. PC: a fixtures job with build-prologue-start, then build-ch1-envoy (in that order), then rerun prologue-join
and ch1-envoy-choice. Bring back: the fixture-check and `people` lines of build-prologue-start, and prologue-join's party-print lines.
