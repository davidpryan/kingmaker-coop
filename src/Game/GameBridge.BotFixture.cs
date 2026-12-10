using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kingmaker;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.Utility;

namespace KingmakerCoop
{
    // Part of GameBridge: chapter fixtures for the test bot (rule and header in src/Fixture.cs, game-free and tested).
    // Test bot only; nothing here runs for players, sends a message or installs a hook.
    //
    // Bot actions (a scenario's "# fixture: <tag> [chapter N]" header makes the first three lines of a scenario):
    //   fixture-save <tag>      host: writes the save "Coop fixture <tag>" of the state now (same call as backup-save);
    //                           this is how a fixture is made on a test copy, after playing or scripting to the point
    //   fixture-load <tag>      host: loads the newest save of that tag from this copy's save folder; "skip:" when the
    //                           copy has none (the scenario is skipped with that reason); the other players follow with
    //                           the host's next co-op save, as after backup-load
    //   fixture-list            any copy: the fixtures in this copy's save folder (tag and date), for the run's coverage line
    //   fixture-dialog-close    host: ends the conversation an area opens on arrival, so the fixture can be saved;
    //     [after-cutscene]        with it, fails while a cutscene plays and nothing is open ("retry N" waits for the cutscene)
    //   fixture-chapter <n>     any copy: "ok" when Player.Chapter is n (use "retry": the load takes 10-40 s)
    //
    // Game members used: exactly those of backup-save / backup-load (SaveManager.CreateNewSave, Game.SaveGame,
    // LoadSave) and Player.Chapter (read in the fingerprint, story.chapter). Nothing here has run in the game.
    public partial class GameBridge
    {
        string _fixtureWriting;

        string BotFixtureAction(string[] w, Session session)
        {
            if (w[0] == "fixture-save") return BotFixtureSave(w, session);
            if (w[0] == "fixture-load") return BotFixtureLoad(w, session);
            if (w[0] == "fixture-chapter") return BotFixtureChapter(w);
            if (w[0] == "fixture-list") return BotFixtureList();
            if (w[0] == "fixture-dialog-close") return BotFixtureDialogClose(w, session);
            return null;
        }

        /// <summary>Host: ends the conversation that an area opens on arrival (the Nyrissa and Ravaged Capital squares), which
        /// otherwise keeps the game from saving ("game mode Dialog"). The game's own StopDialog, as the dialog's close button.</summary>
        string BotFixtureDialogClose(string[] w, Session session)
        {
            if (session.Mode != SessionMode.Host) return "fail: only the host ends a conversation here";
            var dc = Game.Instance.DialogController;
            // q886 rerun 2026-12-09 (load-varnhold-save): VarnholdDLC2's arrival conversation opens only when the start cutscene
            // ends (~20 s after fixture-check); both closes ran during it and found nothing, then own-save met "dialog mode".
            // "fixture-dialog-close after-cutscene" fails while a cutscene plays, so "retry N" waits for it to end first.
            bool afterCutscene = w.Length > 1 && w[1] == "after-cutscene";
            if (afterCutscene && (dc == null || dc.Dialog == null) && Game.Instance.IsModeActive(Kingmaker.GameModes.GameModeType.Cutscene))
                return "fail: a cutscene is still playing (the conversation an area opens on arrival comes after it)";
            if (dc == null || dc.Dialog == null) return "ok: no conversation is open";
            string name = dc.Dialog.name;
            try { dc.StopDialog(); } catch (Exception ex) { return "fail: StopDialog threw " + ex.GetType().Name; }
            Session.MarkStoryChanged();
            return "ok: ended the conversation '" + name + "'";
        }

        /// <summary>Bot answers (full suite 2026-12-09): why the game cannot be saved now, so a FAIL names the cause (a fight or a
        /// conversation the last scenario left, the world map while travelling, a load), not only "cannot be saved now".</summary>
        string NotQuietWhy()
        {
            if (!InGame) return "not in a game";
            string why = "game mode " + Game.Instance.CurrentMode + ", the game's own save check says " + (Game.Instance.SaveManager.IsSaveAllowed() ? "allowed" : "not allowed")
                + "; in combat " + Game.Instance.Player.IsInCombat + ", cutscene mode " + Game.Instance.IsModeActive(Kingmaker.GameModes.GameModeType.Cutscene) + ", dialog mode " + Game.Instance.IsModeActive(Kingmaker.GameModes.GameModeType.Dialog) + ", encounter " + (Game.Instance.Player.GlobalMap.CurrentEncounterData != null) + ", game over " + Game.Instance.Player.GameOverReason.HasValue;
#if !COOP_STUBS
            var rules = Kingmaker.Globalmap.GlobalMapRules.Instance;
            if (rules != null) why += ", travelling on the world map " + rules.PartyInTravel;
#endif
            return why;
        }

        string BotFixtureSave(string[] w, Session session)
        {
            if (w.Length != 2 || !Fixture.TagOk(w[1])) return "fail: fixture-save <tag>   (letters, digits and '-', up to " + Fixture.MaxTag + ")";
            if (session.Mode != SessionMode.Host) return "fail: only the host makes the fixture (its game is the one the others load)";
            if (!QuietMoment) return "fail: the game cannot be saved now (combat, a conversation, a cutscene or a load; " + NotQuietWhy() + ")";
            if (_saving || _fixtureWriting != null || _botgiveBackupWriting != null || Game.Instance.SaveManager.CommitInProgress) return "fail: a save is being written; try again in a few seconds (" + SaveBusyWhy() + ")";
            // The game names a second save of the same name "<name> 1", so loading the tag would still give the OLD fixture (PC, 2026-12-08):
            // an earlier fixture of this tag is deleted first, through the game's own delete.
            int replaced = 0;
            var old = new List<SaveInfo>();
            foreach (SaveInfo existing in Game.Instance.SaveManager) if (existing != null && existing.Name == Fixture.SaveName(w[1])) old.Add(existing);
            foreach (SaveInfo existing in old) { try { Game.Instance.SaveManager.DeleteSave(existing); replaced++; } catch (Exception ex) { Log("Co-op: test bot: the old fixture '" + existing.Name + "' could not be deleted: " + ex.GetType().Name); } }
            if (replaced > 0) Log("Co-op: test bot: " + replaced + " earlier fixture save(s) '" + Fixture.SaveName(w[1]) + "' deleted, to be replaced");
            SaveInfo save = Game.Instance.SaveManager.CreateNewSave(Fixture.SaveName(w[1]));
            _fixtureWriting = w[1]; _fixtureWritingSince = UnityEngine.Time.realtimeSinceStartup;
            try { Game.Instance.SaveGame(save, () => { _fixtureWriting = null; FixtureEternalKingdom(false); Log("Co-op: test bot: fixture save '" + Fixture.SaveName(w[1]) + "' written"); }); }
            catch (Exception ex) { _fixtureWriting = null; return "fail: the game could not save: " + ex.Message; }
            return "ok: writing the save '" + Fixture.SaveName(w[1]) + "' at chapter " + Game.Instance.Player.Chapter + " (keep it in this test copy's save folder; never commit it)";
        }

        string BotFixtureLoad(string[] w, Session session)
        {
            if (w.Length != 2 || !Fixture.TagOk(w[1])) return "fail: fixture-load <tag>";
            if (session.Mode != SessionMode.Host) return "fail: only the host loads the fixture (the others follow with its next co-op save)";
            if (LoadingProcess.Instance.IsLoadingInProcess || _fixtureWriting != null) return "fail: still loading or saving (" + SaveBusyWhy() + ")";
            var dir = new DirectoryInfo(SaveFolder);
            var files = dir.Exists ? dir.GetFiles("*.zks").Select(f => new KeyValuePair<string, DateTime>(f.Name, f.LastWriteTimeUtc)).ToList() : new List<KeyValuePair<string, DateTime>>();
            string name = Fixture.Newest(files, w[1]);
            if (name == null)
            {
                string miss = Fixture.MissDetail(files, w[1]);   // telemetry: say what the folder holds instead
                Log("Co-op: telemetry: fixture-load " + w[1] + " found no save; " + miss);
                return "skip: no save named '" + Fixture.SaveName(w[1]) + "' in this copy's save folder (make one with `H fixture-save " + w[1] + "` at that point of a test copy's game); " + miss;
            }
            if (LoadSave(Path.Combine(SaveFolder, name))) return "ok: loading the fixture " + name + "; the other players get the host's next co-op save";
            return "fail: could not load " + name + (_loadSaveWhy != null ? " (" + _loadSaveWhy + ")" : "");
        }

        string BotFixtureList()
        {
            var dir = new DirectoryInfo(SaveFolder);
            var files = dir.Exists ? dir.GetFiles("*.zks").Select(f => new KeyValuePair<string, DateTime>(f.Name, f.LastWriteTimeUtc)).ToList() : new List<KeyValuePair<string, DateTime>>();
            return Fixture.ListAnswer(files);
        }

        string BotFixtureChapter(string[] w)
        {
            int wanted;
            if (w.Length != 2 || !int.TryParse(w[1], out wanted)) return "fail: fixture-chapter <n>";
            if (LoadingProcess.Instance.IsLoadingInProcess) return "fail: still loading";
            return Fixture.ChapterAnswer(wanted, Convert.ToInt32(Game.Instance.Player.Chapter));
        }
    }
}
