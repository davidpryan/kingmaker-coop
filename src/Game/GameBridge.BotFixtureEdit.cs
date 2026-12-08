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
    //   fixture-set kingdom-day <n>          KingdomState.CurrentDay = n (a plain field set, as the mod's own kingdom sync does)
    //   fixture-set kingdom-sync-day         CurrentDay = clock day - StartDay: the relation the game keeps while time passes
    //   fixture-set flag <name> [value]      unlockable flag: Unlock + SetFlagValue (default 1)
    //   fixture-set unflag <name>            unlockable flag: Lock
    //   fixture-set objective <name> give|complete|fail|reset   QuestBook.GiveObjective / CompleteObjective / FailObjective / ResetObjective
    //   fixture-find flag|objective|quest|area <part>   which blueprint names hold the part (names are not in the repository:
    //                                        ask the game); any copy
    //   fixture-state                        chapter, clock day, kingdom day, counts of flags and quests by state: the line to
    //                                        compare a synthetic fixture with a real save of the same point; any copy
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
            if (w[0] != "fixture-set") return null;
            var inv = CultureInfo.InvariantCulture;
            string err;
            var edit = Fixtureedit.Parse(w, out err);
            if (edit == null) return "fail: " + err;
            if (session.Mode != SessionMode.Host) return "fail: only the host edits the state (its game is the one the fixture is made from)";
            if (_botgiveBackupName == null) return "fail: " + w[1] + " changes the story for good; first `H backup-save <name>` in this run and wait for it";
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
                    game.AdvanceGameTime(add.Value);
                    return "ok: game day " + Math.Floor(before).ToString("0", inv) + " -> " + Math.Floor(player.GameTime.TotalDays).ToString("0", inv) + "; wait a few seconds for the clock handlers before saving";
                }
                case Fixtureedit.Kind.KingdomDay:
                case Fixtureedit.Kind.KingdomSyncDay:
                {
                    var k = player.Kingdom;
                    if (k == null || !Kingmaker.Kingdom.KingdomState.Founded) return "fail: no kingdom founded (`H kingdom-found` first)";
                    int before = k.CurrentDay;
                    k.CurrentDay = edit.Kind == Fixtureedit.Kind.KingdomDay ? edit.Number : Fixtureedit.KingdomDayFor(player.GameTime.TotalDays, k.StartDay);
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
                    string name = Fixtureedit.Resolve(FixtureBlueprints.Names("objective"), edit.Name, out err);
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
                    case "objective": return ResourcesLibrary.GetBlueprints<BlueprintQuestObjective>().Where(b => b != null).Select(b => b.name).ToList();
                    case "quest": return ResourcesLibrary.GetBlueprints<BlueprintQuest>().Where(b => b != null).Select(b => b.name).ToList();
                    default: return ResourcesLibrary.GetBlueprints<BlueprintArea>().Where(b => b != null).Select(b => b.name).ToList();
                }
            }
            public static BlueprintUnlockableFlag Flag(string name) { return ResourcesLibrary.GetBlueprints<BlueprintUnlockableFlag>().First(b => b != null && b.name == name); }
            public static BlueprintQuestObjective Objective(string name) { return ResourcesLibrary.GetBlueprints<BlueprintQuestObjective>().First(b => b != null && b.name == name); }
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
