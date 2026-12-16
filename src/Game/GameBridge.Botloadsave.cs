using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
#if !COOP_STUBS
using UnityEngine;
using Kingmaker;
using Kingmaker.EntitySystem.Persistence;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botloadsave" part (thread "saveload": loading EXISTING saves into a co-op session). Test bot
    // only. Written 2026-12-08 in a cloud container; NEVER RUN IN THE GAME. Rules and tests: src/Saveload.cs.
    //
    //   save-kinds                       THIS copy: how many saves of each kind the player has (manual, quick, auto, import, ...),
    //                                    the mod's own apart, the newest of each kind and how old it is, saves of an older file
    //                                    format, DLC campaign saves. Reads only.
    //   load-save <manual|quick|auto|import> [older] [campaign <name>]
    //                                    host only: loads the newest (older: second newest) save of that kind that the mod did
    //                                    not write ("Coop ..." names are never picked), in the main campaign unless a campaign
    //                                    (the game's DlcType name, e.g. Varnhold) is named. "skip:" when there is none. The
    //                                    other players follow with the host's next co-op save, as after fixture-load and backup-load.
    //   combat-state in|out              THIS copy: "ok:" when the party is (in) or is not (out) in a fight here, with the number of
    //                                    living enemies in combat; "fail:" otherwise, so "retry" waits (src/Combatstate.cs).
    //   loaded-save <kind>               the save the game says is in play (Game.LoadGame's prefix noted it): "ok:" when it is
    //                                    of that kind and not the mod's own, so a scenario can tell that the existing save, and
    //                                    not a co-op save, was what the host loaded.
    //
    // Game members: SaveManager enumeration (as in GameBridge.Autobackup.cs), SaveInfo.Name, Type, FolderName, SystemSaveTime,
    // CampaignDLC (DlcType), Area (read as ToString), CompatibilityVersion (int, read as a number when it converts; GUESSED
    // to be an int, the real build tells), SaveInfo.CurrentCompatibilityVersion (static field, same guess).
    public partial class GameBridge
    {
#if !COOP_STUBS
        string BotLoadsaveAction(string[] w, Session session)
        {
            if (w == null || w.Length == 0) return null;
            switch (w[0])
            {
                case "save-kinds": return BotLoadsaveKinds();
                case "load-save": return BotLoadsaveLoad(w, session);
                case "loaded-save": return BotLoadsaveLoaded(w);
                case "own-save": return BotLoadsaveOwn(w, session);
                case "combat-state": return BotCombatState(w);
            }
            return null;
        }

        /// <summary>combat-state in|out (any copy): is the party in a fight here (src/Combatstate.cs, load-combat-save 2026-12-16).</summary>
        string BotCombatState(string[] w)
        {
            Game game = Game.Instance;
            if (!InGame) return Combatstate.Answer(w, false, false, 0, null);
            Kingmaker.EntitySystem.Entities.UnitEntityData main = game.Player.MainCharacter.Value;
            int enemies = main == null ? 0 : game.State.Units.Count(u => u != null && u.IsInGame && !u.Descriptor.State.IsDead && u.IsInCombat && main.IsEnemy(u));
            return Combatstate.Answer(w, true, game.Player.IsInCombat, enemies, game.CurrentlyLoadedArea != null ? game.CurrentlyLoadedArea.name : null);
        }

        List<KeyValuePair<Saveload.Row, SaveInfo>> BotLoadsaveRows()
        {
            var list = new List<KeyValuePair<Saveload.Row, SaveInfo>>();
            var manager = Game.Instance.SaveManager;
            manager.UpdateSaveListIfNeeded(false);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (SaveInfo save in manager)
            {
                if (save == null || string.IsNullOrEmpty(save.FolderName)) continue;
                string full;
                try { full = Path.GetFullPath(save.FolderName); } catch (Exception) { continue; }
                if (!seen.Add(full)) continue;
                var row = new Saveload.Row { Path = full, Name = save.Name ?? "", Type = (int)save.Type, Time = save.SystemSaveTime };
                try { row.Campaign = save.CampaignDLC.ToString(); if (row.Campaign == "None") row.Campaign = ""; } catch (Exception) { }
                try { row.Area = save.Area != null ? save.Area.ToString() : ""; } catch (Exception) { }
                try { row.Compat = Convert.ToInt32(save.CompatibilityVersion); row.CurrentCompat = Convert.ToInt32(SaveInfo.CurrentCompatibilityVersion); } catch (Exception) { }
                list.Add(new KeyValuePair<Saveload.Row, SaveInfo>(row, save));
            }
            return list;
        }

        string BotLoadsaveKinds()
        {
            try { return Saveload.Describe(BotLoadsaveRows().Select(p => p.Key).ToList(), DateTime.Now); }
            catch (Exception ex) { Log("Co-op: test bot: save-kinds threw " + ex); return "fail: save-kinds threw " + ex.GetType().Name + ": " + ex.Message; }
        }

        string BotLoadsaveLoad(string[] w, Session session)
        {
            string usage = "fail: load-save <manual|quick|auto|import> [older] [campaign <DlcType name>] [name <save name>]";
            if (w.Length < 2) return usage;
            int type = Saveload.KindOf(w[1]);
            if (type < 0) return usage;
            bool older = false; string campaign = "", only = null;
            for (int i = 2; i < w.Length; i++)
            {
                if (w[i] == "older") older = true;
                else if (w[i] == "campaign" && i + 1 < w.Length) campaign = w[++i];
                else if (w[i] == "name" && i + 1 < w.Length) only = w[++i];
                else return usage;
            }
            if (session.Mode != SessionMode.Host) return "fail: only the host loads a save (the others follow with its next co-op save)";
            if (LoadingProcess.Instance.IsLoadingInProcess || _saving) return "fail: still loading or saving (" + SaveBusyWhy() + ")";
            try
            {
                var rows = BotLoadsaveRows();
                string why;
                Saveload.Row pick = Saveload.Pick(rows.Select(p => p.Key).Where(r => only == null || string.Equals(r.Name, only, StringComparison.OrdinalIgnoreCase)).ToList(), type, older, campaign, out why);
                if (pick == null) return "skip: " + why + " (make one in this test copy: play and quicksave, wait for an autosave, or save by hand under a name that does not start with 'Coop ')";
                if (!File.Exists(pick.Path)) return "fail: the save '" + pick.Name + "' is listed but its file is not there";
                return LoadSave(pick.Path)
                    ? "ok: loading the " + Saveload.KindWord(type) + " save '" + pick.Name + "' (" + Path.GetFileName(pick.Path) + (older ? ", the second newest" : "") + "); the other players get the host's next co-op save"
                    : "fail: could not load '" + pick.Name + "' (" + Path.GetFileName(pick.Path) + "; see the log)";
            }
            catch (Exception ex) { Log("Co-op: test bot: load-save threw " + ex); return "fail: load-save threw " + ex.GetType().Name + ": " + ex.Message; }
        }

        // own-save <name> [in-combat]: the host writes a plain manual save under the player's own name (letters and digits, not starting with
        // "coop"), as a game without the mod would leave one, so a test copy with no save of its own can still run load-save manual.
        // in-combat: for the host in a fight only ("fail: not in combat yet" otherwise, so "retry" waits for the fight): the game's own
        // SaveManager.IsSaveAllowed refuses in combat, which is why no player can make such a save by hand either [IL, docs/game/README.md],
        // so this calls Game.SaveGame directly, as every other save does, past that check. GUESSED: that SaveGame itself does not refuse and
        // that the file loads into the same fight; the answer after the write ("own save ... written", or the exception) is the first sight of it.
        float _fixtureWritingSince;

        string BotLoadsaveOwn(string[] w, Session session)
        {
            bool inCombat = w.Length == 3 && w[2] == "in-combat";
            if (!(w.Length == 2 || inCombat) || !BotgiveLib.NameOk(w[1]) || w[1].StartsWith("coop", StringComparison.OrdinalIgnoreCase)) return "fail: own-save <name: letters and digits, not starting with Coop> [in-combat]";
            if (session.Mode != SessionMode.Host) return "fail: only the host saves";
            if (inCombat)
            {
                if (!InGame || LoadingProcess.Instance.IsLoadingInProcess) return "fail: not in a game, or still loading";
                if (!Game.Instance.Player.IsInCombat) return "fail: not in combat yet";
                if (Dialogs.Dialog != null) return "fail: a conversation is open";
            }
            else if (!QuietMoment) return "fail: the game cannot be saved now (combat, a conversation, a cutscene or a load; " + NotQuietWhy() + ")";
            // PC run on ce3c63d3: in combat the game's save routine returned without saving and never called back, so _fixtureWriting
            // stayed set and every later save and load of the run failed with "a save is being written". The game's own refusal
            // (IsSaveAllowed false, docs/game/README.md) is now asked first: no save is made and nothing is left set.
            if (inCombat && !Game.Instance.SaveManager.IsSaveAllowed()) return "skip: the game refuses to save in combat (SaveManager.IsSaveAllowed is false); no combat save was made and nothing is left waiting";
            if (_fixtureWritingSince > 0 && Time.realtimeSinceStartup - _fixtureWritingSince > 60 && _fixtureWriting != null && !Game.Instance.SaveManager.CommitInProgress && !_saving)
            { Log("Co-op: test bot: the save '" + _fixtureWriting + "' never called back in 60 s; forgotten"); _fixtureWriting = null; }
            if (_saving || _fixtureWriting != null || _botgiveBackupWriting != null || Game.Instance.SaveManager.CommitInProgress) return "fail: a save is being written; try again in a few seconds (" + SaveBusyWhy() + ")";
            SaveInfo save = Game.Instance.SaveManager.CreateNewSave(w[1]);
            _fixtureWriting = w[1]; _fixtureWritingSince = Time.realtimeSinceStartup;
            try { Game.Instance.SaveGame(save, () => { _fixtureWriting = null; Log("Co-op: test bot: own save '" + w[1] + "' written" + (inCombat ? " in combat" : "")); }); }
            catch (Exception ex) { _fixtureWriting = null; Log("Co-op: test bot: own-save threw " + ex); return "fail: the game could not save: " + ex.Message; }
            return "ok: writing the plain manual save '" + w[1] + "'" + (inCombat ? " (made in combat)" : "") + " (wait a few seconds before load-save)";
        }

        string BotLoadsaveLoaded(string[] w)
        {
            if (w.Length != 2) return "fail: loaded-save <manual|quick|auto|import>";
            try
            {
                string path = LoadedSavePath;
                if (string.IsNullOrEmpty(path)) return Saveload.Verdict(w[1], null, 0, null, null);
                foreach (var p in BotLoadsaveRows())
                    if (string.Equals(p.Key.Path, path, StringComparison.OrdinalIgnoreCase))
                        return Saveload.Verdict(w[1], p.Key.Name, p.Key.Type, path, Path.GetFileName(path));
                return "fail: the save in play (" + Path.GetFileName(path) + ") is not in the game's save list any more";
            }
            catch (Exception ex) { Log("Co-op: test bot: loaded-save threw " + ex); return "fail: loaded-save threw " + ex.GetType().Name + ": " + ex.Message; }
        }
#else
        string BotLoadsaveAction(string[] w, Session session) { return null; }
#endif
    }
}
