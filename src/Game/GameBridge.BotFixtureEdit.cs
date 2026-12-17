using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Area;
using Kingmaker.Blueprints.Quests;
using Kingmaker.EntitySystem.Persistence;

namespace KingmakerCoop
{
    // Part of GameBridge: building later-chapter fixtures WITHOUT playing (rules and tests in src/Fixtureedit.cs, game-free).
    // Test bot only; nothing here runs for players, sends a message or installs a hook. A scenario starts from the early
    // save, sets the state with these actions, and ends with `H fixture-save <tag>` (src/Game/GameBridge.BotFixture.cs).
    //
    // Bot actions (host only; refused until a `backup-save` of this run has finished, as for the other story-changing shortcuts):
    //   fixture-set chapter <n>              Player.Chapter = Max(Chapter, code of n); n 1..9 = start of chapter n = n*10+1 (the game numbers chapters 11, 21 .. 71): what the game's SwitchChapter action does, no more
    //   fixture-set day <n>                  Game.AdvanceGameTime to the start of game day n (forward only): the clock handlers run,
    //                                        so quest deadlines and the kingdom's time react as to real time passing
    //   fixture-set kingdom-day <n>          KingdomState.CurrentDay = n and StartDay = clock day - n (may be below 0), so the game's
    //                                        relation holds and later kingdom days pass (full suite 2026-12-09)
    //   fixture-set kingdom-sync-day         CurrentDay = clock day - StartDay: the relation the game keeps while time passes
    //   fixture-set kingdom-age <n>          StartDay = clock day - n, CurrentDay = clock day - StartDay: kingdom day n with the relation kept
    //   fixture-set flag <name> [value]      unlockable flag: Unlock + SetFlagValue (default 1)
    //   fixture-set unflag <name>            unlockable flag: Lock
    //   fixture-set objective <name> give|complete|fail|reset   QuestBook.GiveObjective / CompleteObjective / FailObjective / ResetObjective
    //   fixture-find flag|objective|quest|area <part>   which blueprint names hold the part (names are not in the repository:
    //                                        ask the game); any copy
    //   fixture-state                        chapter, clock day, kingdom day, counts of flags and quests by state: the line to
    //                                        compare a synthetic fixture with a real save of the same point; any copy
    //   fixture-preset <preset>              host: a NEW GAME from one of the game's own start presets (BlueprintAreaPreset; 535 in
    //                                        2.1.7b, the developers' "start here" states): Game.LoadNewGame(preset, null), whose
    //                                        SetupState gives the party, XP, flags, quest objectives, seen cues and answers, the
    //                                        kingdom (stats, regions, history, events, day) and the area. It does NOT set the chapter
    //                                        or the clock: follow with fixture-set chapter. Wait for the load (retry ... H fixture-check)
    //                                        With a game loaded the host goes to the main menu first and starts the preset from
    //                                        there (src/Presetstart.cs, GameBridge.Presetstart.cs), as the game's own cheat does.
    //   fixture-check <what> <value> ...     any copy: "ok:" when the loaded game is the point a fixture claims (chapter, area, dlc
    //                                        campaign, kingdom, kingdom day, party, quests, objectives, flags; src/Fixturecheck.cs)
    // An objective is named Quest/Objective when several quests use its name (Fixtureedit.ResolveObjective).
    // A flag, objective or area name may be a part of the name when exactly one name holds it (Fixtureedit.Resolve).
    // These are the game's own calls, not scripted outcomes: no area script, cutscene or dialog runs for an edit, so a
    // fixture made this way is state-only (docs/fixtures/BUILDING.md says what that means for each use).
    //
    // Game members used (2.1.7b, from the member lists and IL; none of this has run in the game): Player.Chapter (public int field;
    // the only writer is SwitchChapter.RunAction: Max(Chapter, action's)), Player.GameTime (TimeSpan), Game.AdvanceGameTime(TimeSpan),
    // KingdomState.CurrentDay (public get/set: a plain backing-field set) and StartDay, KingdomState.Founded, Player.Kingdom,
    // UnlockableFlagsManager.Unlock/Lock/SetFlagValue/GetFlagValue/IsUnlocked/UnlockedFlags, QuestBook.GiveObjective/CompleteObjective/
    // FailObjective/ResetObjective/GetObjectiveState/Quests, Quest.State, QuestState/QuestObjectiveState enums,
    // ResourcesLibrary.GetBlueprints<T>() (as set-flag does), BlueprintUnlockableFlag/BlueprintQuestObjective/BlueprintQuest/BlueprintArea.
    public partial class GameBridge
    {
        string BotFixtureEditAction(string[] w, Session session)
        {
            if (w[0] == "fixture-find") return BotFixtureFind(w);
            if (w[0] == "fixture-state") return BotFixtureStateLine();
            if (w[0] == "fixture-check") return BotFixtureCheck(w);
            if (w[0] == "fixture-preset") return BotFixturePreset(w, session);
            if (w[0] != "fixture-set") return null;
            var inv = CultureInfo.InvariantCulture;
            string err;
            var edit = Fixtureedit.Parse(w, out err);
            if (edit == null) return "fail: " + err;
            if (session.Mode != SessionMode.Host) return "fail: only the host edits the state (its game is the one the fixture is made from)";
            if (_botgiveBackupName == null) return "fail: " + w[1] + " changes the story for good; first `H backup-save <name>` in this run and wait for it";
            string busy = FixtureSaveBusy();
            if (busy != null) return "fail: " + busy;
            if (LoadingProcess.Instance.IsLoadingInProcess) return "fail: still loading";
            var game = Game.Instance;
            var player = game.Player;
            switch (edit.Kind)
            {
                case Fixtureedit.Kind.Chapter:
                {
                    int before = player.Chapter;
                    player.Chapter = Fixtureedit.ChapterAfter(before, edit.Number);
                    return "ok: chapter " + before + " -> " + player.Chapter;
                }
                case Fixtureedit.Kind.Day:
                {
                    if (!QuietMoment) return "fail: not now (combat, a conversation, a cutscene or a load)";
                    double before = player.GameTime.TotalDays;
                    var add = Fixtureedit.DaysToAdd(before, edit.Number, out err);
                    if (!add.HasValue) return "fail: " + err;
                    FixtureEternalKingdom(true);   // the days run through the kingdom's daily update later, frame by frame: see there
                    game.AdvanceGameTime(add.Value);
                    var kd = player.Kingdom;   // the days that pass here run the kingdom's daily update; see the unrest hold at KingdomSyncDay
                    if (kd != null && Kingmaker.Kingdom.KingdomState.Founded && KingdomUnrestSetter != null && (int)kd.Unrest < (int)Kingmaker.Kingdom.KingdomStatusType.Stable)
                        KingdomUnrestSetter.Invoke(kd, new object[] { Kingmaker.Kingdom.KingdomStatusType.Stable });
                    return "ok: game day " + Math.Floor(before).ToString("0", inv) + " -> " + Math.Floor(player.GameTime.TotalDays).ToString("0", inv) + "; wait a few seconds for the clock handlers before saving";
                }
                case Fixtureedit.Kind.KingdomDay:
                case Fixtureedit.Kind.KingdomSyncDay:
                case Fixtureedit.Kind.KingdomAge:
                {
                    var k = player.Kingdom;
                    if (k == null || !Kingmaker.Kingdom.KingdomState.Founded) return "fail: no kingdom founded (`H kingdom-found` first)";
                    int before = k.CurrentDay;
                    if (edit.Kind == Fixtureedit.Kind.KingdomAge) k.StartDay = Fixtureedit.StartDayFor(player.GameTime.TotalDays, edit.Number);   // public set (IL)
                    else if (edit.Kind == Fixtureedit.Kind.KingdomDay) k.StartDay = Fixtureedit.StartDayKeeping(player.GameTime.TotalDays, edit.Number);   // full suite 2026-12-09: keep the relation, or no later kingdom day passes
                    k.CurrentDay = edit.Kind == Fixtureedit.Kind.KingdomDay ? edit.Number : Fixtureedit.KingdomDayFor(player.GameTime.TotalDays, k.StartDay);
                    // The kingdom's daily update ends the game (KingdomIsDestroyed) when unrest is below Crumbling; the day jump
                    // lets days of a bare kingdom pass. A fixture is no test of that, so hold unrest at Stable.
                    if (KingdomUnrestSetter != null && (int)k.Unrest < (int)Kingmaker.Kingdom.KingdomStatusType.Stable)
                        KingdomUnrestSetter.Invoke(k, new object[] { Kingmaker.Kingdom.KingdomStatusType.Stable });
                    return "ok: kingdom day " + before + " -> " + k.CurrentDay + " (start day " + k.StartDay + ", game day " + Math.Floor(player.GameTime.TotalDays).ToString("0", inv) + ")";
                }
                case Fixtureedit.Kind.Flag:
                case Fixtureedit.Kind.Unflag:
                {
                    string name = Fixtureedit.Resolve(FixtureBlueprints.Names("flag"), edit.Name, out err);
                    if (name == null) return "fail: flag: " + err;
                    var flag = FixtureBlueprints.Flag(name);
                    var manager = player.UnlockableFlags;
                    if (edit.Kind == Fixtureedit.Kind.Unflag)
                    {
                        bool was = manager.IsUnlocked(flag);
                        if (was) manager.Lock(flag);
                        return "ok: story flag " + name + (was ? " locked" : " was not set");
                    }
                    if (!manager.IsUnlocked(flag)) manager.Unlock(flag);
                    manager.SetFlagValue(flag, edit.Number);
                    return "ok: story flag " + name + " = " + manager.GetFlagValue(flag);
                }
                case Fixtureedit.Kind.Objective:
                {
                    string name = Fixtureedit.ResolveObjective(FixtureBlueprints.Names("objective"), edit.Name, out err);
                    if (name == null) return "fail: objective: " + err;
                    var bp = FixtureBlueprints.Objective(name);
                    var book = player.QuestBook;
                    var before = book.GetObjectiveState(bp);
                    switch (edit.Verb)
                    {
                        case "give": book.GiveObjective(bp); break;
                        case "complete": book.CompleteObjective(bp); break;
                        case "fail": book.FailObjective(bp); break;
                        default: book.ResetObjective(bp); break;
                    }
                    return "ok: objective " + name + " " + before + " -> " + book.GetObjectiveState(bp) + " (" + edit.Verb + ")";
                }
            }
            return "fail: not handled";
        }

        static bool? _fixtureEternalWas;   // the Eternal Kingdom setting before a day jump turned it on

        /// <summary>The daily kingdom update ends the game when unrest is below Crumbling, unless the Eternal Kingdom setting is on
        /// (then it resets unrest). A jump of hundreds of days over a bare kingdom gets there inside that update, before any hold
        /// of ours can run, so the setting is switched on for a fixture build and put back when the fixture is saved (or by hand:
        /// Settings > Game > Eternal Kingdom). [IL: KingdomTimelineManager.UpdateTimelineOneDay]</summary>
        void FixtureEternalKingdom(bool on)
        {
            try
            {
                var entry = Kingmaker.UI.SettingsUI.SettingsRoot.Instance.EternalKingdom;
                if (on) { if (!_fixtureEternalWas.HasValue) _fixtureEternalWas = entry.CurrentValue; entry.CurrentValue = true; }
                else if (_fixtureEternalWas.HasValue) { entry.CurrentValue = _fixtureEternalWas.Value; _fixtureEternalWas = null; }
            }
            catch (Exception ex) { Log("Co-op: test bot: the Eternal Kingdom setting could not be changed: " + ex.GetType().Name); }
        }

        string BotFixtureFind(string[] w)
        {
            if (w.Length != 3 || Array.IndexOf(Fixtureedit.FindKinds, w[1]) < 0 || w[2].Length < 2) return "fail: fixture-find " + string.Join("|", Fixtureedit.FindKinds) + " <part of a name, 2+ characters>";
            IEnumerable<string> names = FixtureBlueprints.Names(w[1]);
            return Fixtureedit.FindAnswer(w[1], w[2], names);
        }

        // Blueprint lookups live in a nested class so that the lambdas (and mcs's delegate caches for them) name the game's
        // blueprint types there and not in fields of GameBridge (coretypes rule, tools/coretypes/CoreTypes.cs).
        static class FixtureBlueprints
        {
            public static List<string> Names(string kind)
            {
                switch (kind)
                {
                    case "flag": return ResourcesLibrary.GetBlueprints<BlueprintUnlockableFlag>().Where(b => b != null).Select(b => b.name).ToList();
                    // "Quest/Objective": objective names repeat across quests (Objective_0001 is in many)
                    case "objective": return ResourcesLibrary.GetBlueprints<BlueprintQuestObjective>().Where(b => b != null).Select(b => Key(b)).ToList();
                    case "quest": return ResourcesLibrary.GetBlueprints<BlueprintQuest>().Where(b => b != null).Select(b => b.name).ToList();
                    case "preset": return ResourcesLibrary.GetBlueprints<BlueprintAreaPreset>().Where(b => b != null).Select(b => b.name).ToList();
                    default: return ResourcesLibrary.GetBlueprints<BlueprintArea>().Where(b => b != null).Select(b => b.name).ToList();
                }
            }
            public static BlueprintUnlockableFlag Flag(string name) { return ResourcesLibrary.GetBlueprints<BlueprintUnlockableFlag>().First(b => b != null && b.name == name); }
            static string Key(BlueprintQuestObjective b) { return (b.Quest != null ? b.Quest.name : "") + "/" + b.name; }
            /// <summary>The objective of a "Quest/Objective" key (Fixtureedit.ResolveObjective's answer).</summary>
            public static BlueprintQuestObjective Objective(string key) { return ResourcesLibrary.GetBlueprints<BlueprintQuestObjective>().First(b => b != null && Key(b) == key); }
            public static BlueprintQuest Quest(string name) { return ResourcesLibrary.GetBlueprints<BlueprintQuest>().First(b => b != null && b.name == name); }
            public static BlueprintAreaPreset Preset(string name) { return ResourcesLibrary.GetBlueprints<BlueprintAreaPreset>().First(b => b != null && b.name == name); }

            /// <summary>At the main menu: the game's own new game from a preset, MainMenu.EnterGame(() => LoadNewGame(preset, null)),
            /// as CheatsTransfer.NewGameCoroutine does after ResetToMainMenu [IL 2.1.7b]. False when no MainMenu is up.</summary>
            public static bool EnterGameFromMenu(string name)
            {
                MainMenu menu = UnityEngine.Object.FindObjectOfType<MainMenu>();
                if (menu == null) return false;
                menu.EnterGame(() => LoadPreset(Preset(name)));
                return true;
            }

            /// <summary>Starts a new game from the preset as the main menu's new game does, minus character creation: no new-game unit,
            /// so LoadNewGame takes the preset's PlayerCharacter or BlueprintRoot.DefaultPlayerCharacter [IL, Game.LoadNewGame].</summary>
            public static void LoadPreset(BlueprintAreaPreset preset)
            {
                Game.NewGameUnit = null;
                Game.NewGamePreset = preset;
                Game.Instance.LoadNewGame(preset, null);
            }

            /// <summary>Whether this copy has the preset's DLC campaign (DlcRoot.DlcData.Enabled, as the Load menu asks).</summary>
            public static bool DlcOn(BlueprintAreaPreset preset)
            {
                if (preset.DlcCampaign == Kingmaker.Blueprints.Root.DlcType.None) return true;
                var root = Kingmaker.Blueprints.Root.BlueprintRoot.Instance != null ? Kingmaker.Blueprints.Root.BlueprintRoot.Instance.DlcSettings : null;
                var data = root != null ? root.Get(preset.DlcCampaign) : null;
                return data != null && data.Enabled;
            }

            /// <summary>The facts fixture-check compares, read only for the names it asks about.</summary>
            public static Fixturecheck.Facts Read(List<Fixturecheck.Expect> expects)
            {
                var f = new Fixturecheck.Facts();
                var game = Game.Instance;
                var player = game.Player;
                f.Chapter = player.Chapter;
                f.Area = game.CurrentlyLoadedArea != null ? game.CurrentlyLoadedArea.name : "";
                f.Dlc = player.StartPreset != null ? player.StartPreset.DlcCampaign.ToString() : "None";
                var k = player.Kingdom;
                f.Kingdom = k != null && Kingmaker.Kingdom.KingdomState.Founded;
                f.KingdomDay = f.Kingdom ? k.CurrentDay : 0;
                foreach (var u in player.Party) if (u != null) f.Party.Add(u.Blueprint != null ? u.Blueprint.name : (u.CharacterName ?? "?"));
                string err;
                var questNames = Fixturecheck.NamesOf(expects, Fixturecheck.What.Quest).ToList();
                if (questNames.Count > 0)
                {
                    var all = Names("quest");
                    foreach (var want in questNames)
                    {
                        string name = Fixtureedit.Resolve(all, want, out err);
                        if (name == null) { f.Unread[want] = err; continue; }
                        var bp = Quest(name);
                        var q = player.QuestBook.Quests.FirstOrDefault(x => x != null && x.Blueprint == bp);
                        f.Quests[want] = q == null ? "none" : q.State.ToString().ToLowerInvariant();
                    }
                }
                var objNames = Fixturecheck.NamesOf(expects, Fixturecheck.What.Objective).ToList();
                if (objNames.Count > 0)
                {
                    var all = Names("objective");
                    foreach (var want in objNames)
                    {
                        string key = Fixtureedit.ResolveObjective(all, want, out err);
                        if (key == null) { f.Unread[want] = err; continue; }
                        f.Objectives[want] = player.QuestBook.GetObjectiveState(Objective(key)).ToString().ToLowerInvariant();
                    }
                }
                var flagNames = Fixturecheck.NamesOf(expects, Fixturecheck.What.Flag).ToList();
                if (flagNames.Count > 0)
                {
                    var all = Names("flag");
                    foreach (var want in flagNames)
                    {
                        string name = Fixtureedit.Resolve(all, want, out err);
                        if (name == null) { f.Unread[want] = err; continue; }
                        var flag = Flag(name);
                        f.Flags[want] = player.UnlockableFlags.IsUnlocked(flag) ? (int?)player.UnlockableFlags.GetFlagValue(flag) : null;
                    }
                }
                return f;
            }
        }

        /// <summary>Why the state may not change now: a backup, fixture or co-op save is still being written (review 2026-12-08:
        /// an edit or a new game right after "backup-save" changed the state the backup was still writing). Null when free.</summary>
        string FixtureSaveBusy()
        {
            if (_botgiveBackupWriting != null) return "the backup save '" + BotgiveBackupPrefix + _botgiveBackupWriting + "' is still being written; wait a few seconds";
            if (_fixtureWriting != null) return "the fixture save '" + Fixture.SaveName(_fixtureWriting) + "' is still being written; wait a few seconds";
            if (_saving || Game.Instance.SaveManager.CommitInProgress) return "a save is being written; wait a few seconds";
            return null;
        }

        string BotFixtureCheck(string[] w)
        {
            string err;
            var expects = Fixturecheck.Parse(w, out err);
            if (expects == null) return "fail: " + err;
            if (LoadingProcess.Instance.IsLoadingInProcess) return "wait: still loading";
            if (Game.Instance.Player == null || Game.Instance.CurrentlyLoadedArea == null) return "wait: no game loaded";
            return Fixturecheck.Answer(expects, FixtureBlueprints.Read(expects));
        }

        string BotFixturePreset(string[] w, Session session)
        {
            if (w.Length != 2 || !Fixtureedit.NameOk(w[1])) return "fail: fixture-preset <preset name or a unique part> (list them with fixture-find preset <part>)";
            if (session.Mode != SessionMode.Host) return "fail: only the host starts a game from a preset (its game is the one the fixture is made from)";
            // A new game replaces this copy's state for good: only on a test copy with its own save folder (savefolder.txt), as
            // the other shortcuts that replace a game (save-load of another copy's save) require.
            if (SaveFolderOverride == null) return "fail: only on a test copy (savefolder.txt): fixture-preset replaces the game";
            if (_botgiveBackupName == null) return "fail: fixture-preset replaces the game; first `H backup-save <name>` in this run and wait for it";
            string busy = FixtureSaveBusy();
            if (busy != null) return "fail: " + busy;
            if (LoadingProcess.Instance.IsLoadingInProcess) return "fail: still loading";
            string err;
            string name = Fixtureedit.Resolve(FixtureBlueprints.Names("preset"), w[1], out err);
            if (name == null) return "fail: preset: " + err;
            var preset = FixtureBlueprints.Preset(name);
            string refuse = Fixtureedit.PresetRefusal(name, preset.DlcCampaign.ToString(), FixtureBlueprints.DlcOn(preset));
            if (refuse != null) return "fail: " + refuse;
            string area = preset.Area != null ? preset.Area.name : "?";
            // r18: never LoadNewGame over a loaded game (it broke in AreaDataStash.UnstashAreaState); src/Presetstart.cs.
            string said = PresetstartAsk(name);
            if (said.StartsWith("ok", StringComparison.Ordinal)) Log("Co-op: test bot: new game from preset " + name + " (area " + area + ", dlc " + preset.DlcCampaign + "): " + said);
            return said + " (area " + area + ", dlc " + preset.DlcCampaign + ")";
        }

        string BotFixtureStateLine()
        {
            var inv = CultureInfo.InvariantCulture;
            var player = Game.Instance.Player;
            int flags = 0, started = 0, done = 0, failed = 0;
            foreach (var kv in player.UnlockableFlags.UnlockedFlags) flags++;
            foreach (var q in player.QuestBook.Quests)
            {
                if (q.State == Kingmaker.AreaLogic.QuestSystem.QuestState.Started) started++;
                else if (q.State == Kingmaker.AreaLogic.QuestSystem.QuestState.Completed) done++;
                else if (q.State == Kingmaker.AreaLogic.QuestSystem.QuestState.Failed) failed++;
            }
            var k = player.Kingdom;
            string kingdom = k != null && Kingmaker.Kingdom.KingdomState.Founded ? "kingdom day " + k.CurrentDay + " (start " + k.StartDay + ")" : "no kingdom";
            return "ok: chapter " + player.Chapter + ", game day " + Math.Floor(player.GameTime.TotalDays).ToString("0", inv) + ", " + kingdom + ", " + flags + " flags set, quests " + started + " started / " + done + " completed / " + failed + " failed";
        }
    }
}
