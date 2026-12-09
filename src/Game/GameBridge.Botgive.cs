#if !COOP_STUBS
using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.GameModes;
using Kingmaker.Kingdom;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.View.MapObjects;
using KingmakerCoop.Net;
using UnityEngine;
using CultureInfo = System.Globalization.CultureInfo;
using NumberStyles = System.Globalization.NumberStyles;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botgive" part (issues #144 and #145, and trap finding for the field trips).
    // Test bot only; nothing here runs for players, sends a message or installs a hook.
    //
    //   find-traps [go [metres]]      the traps of the area this copy is in: how many, how many armed, and the nearest
    //                                 six to the main character (name, distance, armed, what they cast). "go" (host):
    //                                 also puts the party that many metres (default 8, 4 to 30) short of the nearest
    //                                 armed trap, the way go-near does, so that trap-show / trap-fire (40 m) reach it;
    //                                 with no armed trap in the area "go" answers "skip: ...". Without "go" it never
    //                                 skips or fails: it is a report.
    //   give <item name|guid> [n]     host: n (default 1, up to 99) new items of that blueprint in the party inventory
    //                                 (the game's own CreateItem cheat makes the same call); the clients get them
    //                                 with the belongings copy. A client answers "fail:".
    //   give cheapest scroll|wand|potion [name part] [n]
    //                                 host: the cheapest usable item of that kind that carries a spell (the part is
    //                                 looked for in the item's and the spell's blueprint name), so that a script
    //                                 needs no blueprint name; "skip:" when the data has none
    //   give list scroll|wand|potion [name part]
    //                                 up to 15 usable item blueprints of that kind with the spell each carries
    //   learn <member> <spell name|guid> [level]
    //                                 THIS copy: the spell becomes known in the member's first spellbook whose spell
    //                                 list holds it (level: the list's, unless given). Nothing carries known spells
    //                                 between copies: send it to H and to C, or to one to make them differ on purpose.
    //   uses <member> <resource name part|all> restore|spend [n]
    //                                 THIS copy: restores (all, or n) or spends n (default 1) uses of the member's
    //                                 ability resources (channel energy, bardic performance, ...). Per copy, as learn.
    //   backup-save <name>            host: a named save "Coop backup <name>" of the game as it is now (never
    //                                 touched by the mod's tidying of its "Coop sync" saves). The answer says how to
    //                                 go back to it.
    //   backup-load <name> [older]    host: loads the newest "Coop backup <name>" save; without "older" only one written
    //                                 since the game started (run A on 0.9.4) (clients follow with the
    //                                 host's next co-op save, as after any load by the host).
    //   kingdom-found                 host: founds a bare kingdom with the game's own call. Refused until a
    //                                 backup-save made in this run has finished. Changes the story state: the last
    //                                 thing a run should do.
    //
    // Game members used (2.1.7b, from the member lists and IL; none of this has run in the game):
    //   Game.State.MapObjects, MapObjectEntityData.View as TrapObjectView (.TrapActive, .Blueprint, as the "traps"
    //   part); ItemsCollection.Add(BlueprintItem, int) on Player.Inventory; BlueprintItemEquipmentUsable.Type
    //   (UsableItemType Wand/Scroll/Potion), BlueprintItemEquipment.Ability; UnitDescriptor.Spellbooks,
    //   Spellbook.Blueprint.SpellList (BlueprintSpellList.Contains / GetLevel), Spellbook.AddKnown(int,
    //   BlueprintAbility, bool), IsKnown; UnitDescriptor.Resources (UnitAbilityResourceCollection: enumerates its
    //   blueprints; GetResourceAmount, Restore(bp), Restore(bp, int), Spend(bp, int));
    //   SaveManager.CreateNewSave(string name), Game.SaveGame(SaveInfo, Action), SaveManager.IsSaveAllowed();
    //   Kingmaker.Kingdom.KingdomStarter.FoundKingdom() (public static, no parameters; all the story's own
    //   KingdomActionFoundKingdom does). Read in its IL: it puts a NEW KingdomState into Player.Kingdom (keeping the
    //   old one's ReturnPoint), sets StartDay, claims the single region whose Blueprint is
    //   KingdomRoot.Instance.BlueprintRegionCapital (Enumerable.Single: it throws when the new state does not hold
    //   exactly one), starts the project events that can start, then CheckTimeline and RollRandomEvents.
    //   KingdomState.Founded: any region claimed.
    public partial class GameBridge
    {
#if !COOP_STUBS
        const string BotgiveBackupPrefix = "Coop backup ";
        string _botgiveBackupName;     // the backup made in this run, once the game has finished writing it
        readonly HashSet<string> _botgiveBackupsWritten = new HashSet<string>();   // run A: every backup written since the game started
        string _botgiveBackupWriting;  // the one being written

        /// <summary>Bot actions of this part; null when the words are not one of them.</summary>
        string BotgiveAction(string[] w, Session session)
        {
            if (w[0] == "find-traps") return BotgiveTraps(w, session);
            if (w[0] == "give") return BotgiveGive(w, session);
            if (w[0] == "learn") return BotgiveLearn(w, session);
            if (w[0] == "uses") return BotgiveUses(w, session);
            if (w[0] == "backup-save") return BotgiveBackupSave(w, session);
            if (w[0] == "backup-load") return BotgiveBackupLoad(w, session);
            if (w[0] == "kingdom-found") return BotgiveFound(session);
            return null;
        }

        static string BotgiveSide(Session session) { return session.Mode.ToString().ToLowerInvariant(); }

        string BotgiveTraps(string[] w, Session session)
        {
            Game game = Game.Instance;
            var inv = CultureInfo.InvariantCulture;
            bool go = w.Length > 1 && w[1] == "go";
            if (w.Length > 1 && !go) return "fail: find-traps [go [metres]]";
            float gap = 8f;
            if (go && w.Length > 2 && (!float.TryParse(w[2], NumberStyles.Float, inv, out gap) || gap < 4f || gap > 30f)) return "fail: find-traps go <metres>: 4 to 30";
            if (go && session.Mode == SessionMode.Client) return "fail: only the host moves the party this way";
            UnitEntityData me = game.Player.MainCharacter.Value;
            if (me == null) return "fail: no main character";
            string here = game.CurrentlyLoadedArea != null ? game.CurrentlyLoadedArea.name : "(no area)";
            var traps = new List<TrapObjectView>();
            foreach (MapObjectEntityData d in game.State.MapObjects)
            {
                var trap = d == null || !d.IsInGame ? null : d.View as TrapObjectView;
                if (trap != null) traps.Add(trap);
            }
            traps.Sort((a, b) => (a.transform.position - me.Position).sqrMagnitude.CompareTo((b.transform.position - me.Position).sqrMagnitude));
            int armed = 0;
            TrapObjectView nearestArmed = null;
            var shown = new List<string>();
            foreach (TrapObjectView trap in traps)
            {
                if (trap.TrapActive) { armed++; if (nearestArmed == null) nearestArmed = trap; }
                if (shown.Count < 6)
                    shown.Add(trap.name + " " + (trap.transform.position - me.Position).magnitude.ToString("0", inv) + " m " + (trap.TrapActive ? "armed" : "not armed") + " (" + TrapSpellNames(trap) + ")");
            }
            string report = traps.Count + " trap(s) in " + here + " on the " + BotgiveSide(session) + ", " + armed + " armed" + (shown.Count > 0 ? ": " + string.Join("; ", shown.ToArray()) + (traps.Count > shown.Count ? "; ..." : "") : "");
            if (!go) return "ok: " + report;
            if (nearestArmed == null) return "skip: no armed trap in " + here + " to go to (" + traps.Count + " trap(s) in the area)";
            if (game.CurrentMode != GameModeType.Default && game.CurrentMode != GameModeType.Pause) return "fail: cannot move the party in mode " + game.CurrentMode;

            // As go-near: every member a few metres short of the trap, on the side the party comes from.
            Vector3 target = nearestArmed.transform.position;
            float before = (target - me.Position).magnitude;
            if (before <= gap + 2f) return "ok: already " + before.ToString("0.0", inv) + " m from " + nearestArmed.name + "; " + report;
            Vector3 away = me.Position - target; away.y = 0;
            away = away.sqrMagnitude < 0.01f ? new Vector3(1, 0, 0) : away.normalized;
            int n = 0;
            foreach (UnitEntityData member in RealControllable(game.Player))
            {
                if (member == null || !member.IsInGame) continue;
                Vector3 side = new Vector3(-away.z, 0, away.x) * (n - 1) * 1.5f;
                Vector3 spot = Kingmaker.View.ObstacleAnalyzer.GetDeepNavmeshPoint(target + away * gap + side, 1.5f);
                member.CombatState.PreventAttacksOfOpporunityNextFrame = true;
                member.Position = spot;
                n++;
            }
            Log("Co-op: test bot: party put " + gap.ToString("0", inv) + " m from the trap " + nearestArmed.name + " in " + here);
            return "ok: " + n + " party member(s) put near " + nearestArmed.name + " (it was " + before.ToString("0", inv) + " m away; now " + (target - me.Position).magnitude.ToString("0.0", inv) + " m from " + me.CharacterName + "); " + report;
        }

        string BotgiveGive(string[] w, Session session)
        {
            const string usage = "fail: give <item name|guid> [n]   or   give cheapest scroll|wand|potion [name part] [n]   or   give list scroll|wand|potion [name part]";
            if (w.Length < 2) return usage;
            if (w[1] == "list")
            {
                if (w.Length < 3 || (w[2] != "scroll" && w[2] != "wand" && w[2] != "potion")) return usage;
                return BotgiveLib.ListUsable(w[2], w.Length > 3 ? w[3] : "");
            }
            if (session.Mode == SessionMode.Client) return "fail: only the host gives items (the party's belongings are copied from the host)";
            var inv = CultureInfo.InvariantCulture;
            int n = 1;
            string why;
            BlueprintItem bp;
            if (w[1] == "cheapest")
            {
                if (w.Length < 3 || (w[2] != "scroll" && w[2] != "wand" && w[2] != "potion")) return usage;
                string part = "";
                int at = 3, parsed;
                if (at < w.Length && !int.TryParse(w[at], NumberStyles.Integer, inv, out parsed)) part = w[at++];
                if (at < w.Length && (!int.TryParse(w[at], NumberStyles.Integer, inv, out n) || n < 1 || n > 99)) return "fail: a count must be 1 to 99";
                List<BlueprintItemEquipmentUsable> found = BotgiveLib.Usable(w[2], part);
                if (found.Count == 0) return "skip: no " + w[2] + " blueprint" + (part != "" ? " named like '" + part + "'" : "") + " in the game's data";
                bp = found[0];
            }
            else
            {
                if (w.Length > 2 && (!int.TryParse(w[2], NumberStyles.Integer, inv, out n) || n < 1 || n > 99)) return "fail: a count must be 1 to 99";
                // "ration(s)": the camping ration, BlueprintRoot.RestItem (review 2026-12-08: no item blueprint is named so, and
                // the name search found the Restoration potions, scrolls and wands)
                if (w[1] == "ration" || w[1] == "rations") { bp = Game.Instance.BlueprintRoot.RestItem; why = "fail: the game has no BlueprintRoot.RestItem"; }
                else bp = BotfillLib.Item(w[1], out why);   // a guid, an exact name, or the only name containing the word
                if (bp == null) return why;
            }
            Game game = Game.Instance;
            int before = BotgiveLib.Count(game, bp);
            game.Player.Inventory.Add(bp, n);
            int after = BotgiveLib.Count(game, bp);
            Log("Co-op: test bot: gave " + n + " x " + bp.name + " to the party");
            return (after > before ? "ok: " : "fail: the count did not go up: ") + bp.name + " " + bp.AssetGuid + " in the party inventory " + before + " -> " + after + BotgiveLib.Carries(bp) + "; clients get it with the belongings copy";
        }

        string BotgiveLearn(string[] w, Session session)
        {
            if (w.Length < 3) return "fail: learn <member> <spell name|guid> [level]";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            string why;
            BlueprintAbility spell = BotgiveLib.Spell(w[2], out why);
            if (spell == null) return why;
            var inv = CultureInfo.InvariantCulture;
            int level = -1;
            if (w.Length > 3 && (!int.TryParse(w[3], NumberStyles.Integer, inv, out level) || level < 0 || level > 9)) return "fail: a spell level is 0 to 9";
            var books = new List<string>();
            foreach (Spellbook book in unit.Descriptor.Spellbooks)
            {
                if (book == null || book.Blueprint == null) continue;
                books.Add(book.Blueprint.name);
                if (book.Blueprint.SpellList == null || !book.Blueprint.SpellList.Contains(spell)) continue;
                if (book.IsKnown(spell)) return "ok: " + unit.CharacterName + " already knows " + spell.name + " (" + book.Blueprint.name + ") on the " + BotgiveSide(session) + " known=True";
                int at = level >= 0 ? level : book.Blueprint.SpellList.GetLevel(spell);
                if (at < 0) return "fail: " + book.Blueprint.name + " gives no level for " + spell.name + "; add one (learn <member> <spell> <level>)";
                book.AddKnown(at, spell, false);
                bool known = book.IsKnown(spell);
                Log("Co-op: test bot: " + unit.CharacterName + " was taught " + spell.name + " (level " + at + ", " + book.Blueprint.name + ") on this copy only");
                return (known ? "ok: " : "fail: ") + unit.CharacterName + " learnt " + spell.name + " at level " + at + " in " + book.Blueprint.name + " on the " + BotgiveSide(session) + " only, known=" + known;
            }
            return books.Count == 0 ? "skip: " + unit.CharacterName + " has no spellbook"
                : "skip: none of " + unit.CharacterName + "'s spellbooks (" + string.Join(", ", books.ToArray()) + ") has " + spell.name + " in its spell list";
        }

        string BotgiveUses(string[] w, Session session)
        {
            const string usage = "fail: uses <member> <resource name part|all> restore|spend [n]";
            if (w.Length < 4 || (w[3] != "restore" && w[3] != "spend")) return usage;
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            var inv = CultureInfo.InvariantCulture;
            int n = 0;
            if (w.Length > 4 && (!int.TryParse(w[4], NumberStyles.Integer, inv, out n) || n < 1 || n > 99)) return "fail: a count must be 1 to 99";
            bool spend = w[3] == "spend";
            if (spend && n == 0) n = 1;
            UnitAbilityResourceCollection resources = unit.Descriptor.Resources;
            var mine = new List<BlueprintScriptableObject>();
            foreach (BlueprintScriptableObject r in resources) if (r != null) mine.Add(r);
            BotgiveLib.SortByName(mine);
            if (mine.Count == 0) return "skip: " + unit.CharacterName + " has no ability resource (level-up <member> may give one)";
            var changed = new List<string>(); var same = 0;
            foreach (BlueprintScriptableObject r in mine)
            {
                if (w[2] != "all" && r.name.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) < 0) continue;
                int before = resources.GetResourceAmount(r);
                if (spend) { if (before < n) { same++; continue; } resources.Spend(r, n); }
                else if (n > 0) resources.Restore(r, n);
                else resources.Restore(r);
                int after = resources.GetResourceAmount(r);
                if (after == before) same++; else changed.Add(r.name + " " + before + " -> " + after);
            }
            string all = string.Join(", ", mine.Select(r => r.name + "=" + resources.GetResourceAmount(r)).ToArray());
            if (changed.Count == 0)
                return (spend ? "skip: " : "ok: ") + "nothing " + (spend ? "spent" : "restored") + " for " + unit.CharacterName + " on the " + BotgiveSide(session)
                    + (same > 0 ? (spend ? " (not enough uses left)" : " (already full)") : " (no resource named like '" + w[2] + "')") + "; has " + all;
            Log("Co-op: test bot: " + unit.CharacterName + "'s ability uses changed on this copy only: " + string.Join(", ", changed.ToArray()));
            return "ok: " + unit.CharacterName + " on the " + BotgiveSide(session) + " only: " + string.Join(", ", changed.ToArray()) + "; has " + all;
        }

        string BotgiveBackupSave(string[] w, Session session)
        {
            if (w.Length != 2 || !BotgiveLib.NameOk(w[1])) return "fail: backup-save <name>   (letters and digits only, up to 24)";
            if (session.Mode != SessionMode.Host) return "fail: only the host makes the backup (its game is the one the others load)";
            if (!QuietMoment) return "fail: the game cannot be saved now (combat, a conversation, a cutscene or a load; " + NotQuietWhy() + ")";
            if (_saving || _botgiveBackupWriting != null || Game.Instance.SaveManager.CommitInProgress) return "fail: a save is being written; try again in a few seconds (" + SaveBusyWhy() + ")";
            string name = BotgiveBackupPrefix + w[1];
            SaveInfo save = Game.Instance.SaveManager.CreateNewSave(name);
            _botgiveBackupWriting = w[1];
            string label = w[1];
            try
            {
                Game.Instance.SaveGame(save, () =>
                {
                    _botgiveBackupWriting = null; _botgiveBackupName = label; _botgiveBackupsWritten.Add(label);
                    Log("Co-op: test bot: backup save '" + BotgiveBackupPrefix + label + "' written (" + (save.FolderName != null ? System.IO.Path.GetFileName(save.FolderName) : "?") + ")");
                });
            }
            catch (Exception ex) { _botgiveBackupWriting = null; return "fail: the game could not save: " + ex.Message; }
            return "ok: writing the save '" + name + "' on the host (in the game's load list under that name). To go back: H backup-load " + w[1] + "  (or load it from the game's menu on the host and host again)";
        }

        string BotgiveBackupLoad(string[] w, Session session)
        {
            if (w.Length < 2 || w.Length > 3 || !BotgiveLib.NameOk(w[1]) || (w.Length == 3 && w[2] != "older")) return "fail: backup-load <name> [older]";
            // Run A on 0.9.4: quest-deadline's backup-save was skipped, yet its "always H backup-load" loaded a backup of
            // that name from an earlier run. Without "older" only a backup written since the game started is loaded.
            if (w.Length == 2 && !_botgiveBackupsWritten.Contains(w[1]))
                return "skip: no backup '" + BotgiveBackupPrefix + w[1] + "' was written since the game started (its backup-save did not run); 'H backup-load " + w[1] + " older' loads the newest one from before";
            if (session.Mode != SessionMode.Host) return "fail: only the host loads the backup (the others follow with its next co-op save)";
            // review 2026-12-08: also while a fixture or co-op save is written, so "always H backup-load" cannot start over "fixture-save"
            if (LoadingProcess.Instance.IsLoadingInProcess || _botgiveBackupWriting != null || _fixtureWriting != null || _saving || Game.Instance.SaveManager.CommitInProgress) return "fail: still loading or saving (" + SaveBusyWhy() + ")";
            var dir = new System.IO.DirectoryInfo(SaveFolder);
            string part = (BotgiveBackupPrefix + w[1]).Replace(' ', '_');
            System.IO.FileInfo newest = dir.Exists ? dir.GetFiles("*" + part + "*.zks").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault() : null;
            if (newest == null) return "fail: no save named '" + BotgiveBackupPrefix + w[1] + "' in this copy's save folder";
            return LoadSave(newest.FullName) ? "ok: loading the backup " + newest.Name + "; the other players get the host's next co-op save" : "fail: could not load " + newest.Name;
        }

        string BotgiveFound(Session session)
        {
            if (session.Mode != SessionMode.Host) return "fail: only the host founds the kingdom (the others get it with the host's save)";
            Game game = Game.Instance;
            if (LoadingProcess.Instance.IsLoadingInProcess) return "fail: still loading";
            if (KingdomState.Founded) return "ok: a kingdom is founded already (" + BotgiveLib.Kingdom() + "); nothing changed";
            if (game.Player.IsInCombat || !QuietMoment) return "fail: not now (combat, a conversation, a cutscene or the world map on the move)";
            if (_botgiveBackupWriting != null) return "fail: the backup save '" + BotgiveBackupPrefix + _botgiveBackupWriting + "' is still being written; wait a few seconds";
            if (_botgiveBackupName == null) return "fail: founding changes the story for good; first `H backup-save <name>` in this run and wait for it (then `H backup-load <name>` goes back)";
            try { KingdomStarter.FoundKingdom(); }
            catch (Exception ex)
            {
                Log("Co-op: test bot: KingdomStarter.FoundKingdom threw " + ex);
                Session.MarkStoryChanged();
                return "fail: the game's founding call threw " + ex.GetType().Name + ": " + ex.Message + " (the kingdom state may be half made: go back with `H backup-load " + _botgiveBackupName + "`)";
            }
            Session.MarkStoryChanged();   // the clients differ in story.kingdom now and load the host's save
            Log("Co-op: test bot: founded a bare kingdom on this copy (" + BotgiveLib.Kingdom() + ")");
            return (KingdomState.Founded ? "ok: " : "fail: the call returned but no region is claimed: ") + "founded=" + KingdomState.Founded + " " + BotgiveLib.Kingdom()
                + "; the clients load the host's next save. To go back: H backup-load " + _botgiveBackupName;
        }

        // In a nested class: its lambdas over game types must not become delegate caches of GameBridge itself (tools/coretypes).
        static class BotgiveLib
        {
            internal static void SortByName(List<BlueprintScriptableObject> list) { list.Sort((a, b) => string.CompareOrdinal(a.name, b.name)); }

            internal static bool NameOk(string name)
            {
                if (string.IsNullOrEmpty(name) || name.Length > 24) return false;
                foreach (char c in name) if (!(c >= 'a' && c <= 'z') && !(c >= 'A' && c <= 'Z') && !(c >= '0' && c <= '9')) return false;
                return true;
            }

            internal static string Kingdom()
            {
                KingdomState k = KingdomState.Instance;
                if (k == null) return "no kingdom state";
                int claimed = 0;
                if (k.Regions != null) foreach (RegionState r in k.Regions) if (r != null && r.IsClaimed) claimed++;
                return "regions claimed=" + claimed + " of " + (k.Regions != null ? k.Regions.Count : 0) + " events=" + (k.ActiveEvents != null ? k.ActiveEvents.Count : 0) + " build points=" + k.BuildPoints + " start day=" + k.StartDay;
            }

            internal static int Count(Game game, BlueprintItem bp)
            {
                int n = 0;
                foreach (Kingmaker.Items.ItemEntity item in game.Player.Inventory.Items) if (item != null && item.Blueprint == bp) n += item.Count;
                return n;
            }

            internal static string Carries(BlueprintItem bp)
            {
                var usable = bp as BlueprintItemEquipmentUsable;
                return usable == null ? "" : " (" + usable.Type.ToString().ToLowerInvariant() + (usable.Ability != null ? " of " + usable.Ability.name : "") + ")";
            }

            /// <summary>The usable items of one kind that carry a spell, cheapest first (then by name and guid: the same order on every copy).</summary>
            internal static List<BlueprintItemEquipmentUsable> Usable(string kind, string part)
            {
                UsableItemType type = kind == "scroll" ? UsableItemType.Scroll : kind == "wand" ? UsableItemType.Wand : UsableItemType.Potion;
                var found = new List<BlueprintItemEquipmentUsable>();
                foreach (BlueprintItemEquipmentUsable bp in ResourcesLibrary.GetBlueprints<BlueprintItemEquipmentUsable>())
                {
                    if (bp == null || bp.name == null || bp.Type != type || bp.Ability == null || bp.Cost <= 0) continue;
                    if (part != "" && bp.name.IndexOf(part, StringComparison.OrdinalIgnoreCase) < 0 && bp.Ability.name.IndexOf(part, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    found.Add(bp);
                }
                found.Sort((a, b) => { int c = a.Cost.CompareTo(b.Cost); if (c == 0) c = string.CompareOrdinal(a.name, b.name); return c != 0 ? c : string.CompareOrdinal(a.AssetGuid, b.AssetGuid); });
                return found;
            }

            internal static string ListUsable(string kind, string part)
            {
                List<BlueprintItemEquipmentUsable> found = Usable(kind, part);
                return "ok: " + found.Count + " " + kind + " blueprint(s)" + (part != "" ? " named like '" + part + "'" : "") + ", cheapest first" + (found.Count == 0 ? "" : ": "
                    + string.Join("; ", found.Take(15).Select(b => b.name + " " + b.AssetGuid + " spell " + b.Ability.name + " cost " + b.Cost).ToArray()) + (found.Count > 15 ? "; ..." : ""));
            }

            /// <summary>The spell a word names: a guid, an exact name, or the only name containing it.</summary>
            internal static BlueprintAbility Spell(string word, out string why)
            {
                why = null;
                if (word.Length == 32 && word.All(Uri.IsHexDigit))
                {
                    BlueprintAbility byGuid = ResourcesLibrary.TryGetBlueprint<BlueprintAbility>(word.ToLowerInvariant());
                    if (byGuid == null) why = "fail: no ability blueprint with guid " + word;
                    return byGuid;
                }
                var exact = new List<BlueprintAbility>(); var partial = new List<BlueprintAbility>();
                foreach (BlueprintAbility bp in ResourcesLibrary.GetBlueprints<BlueprintAbility>())
                {
                    if (bp == null || bp.name == null) continue;
                    if (string.Equals(bp.name, word, StringComparison.OrdinalIgnoreCase)) exact.Add(bp);
                    else if (bp.name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) partial.Add(bp);
                }
                if (exact.Count == 1) return exact[0];
                List<BlueprintAbility> many = exact.Count > 1 ? exact : partial;
                if (many.Count == 1) return many[0];
                if (many.Count == 0) { why = "fail: no ability blueprint named like '" + word + "'"; return null; }
                many.Sort((a, b) => { int c = string.CompareOrdinal(a.name, b.name); return c != 0 ? c : string.CompareOrdinal(a.AssetGuid, b.AssetGuid); });
                why = "fail: " + many.Count + " ability blueprints " + (exact.Count > 1 ? "are named '" : "have names containing '") + word + "'; give the full name or the guid: "
                    + string.Join(", ", many.Take(10).Select(b => b.name + " " + b.AssetGuid).ToArray()) + (many.Count > 10 ? ", ..." : "");
                return null;
            }
        }
#endif
    }
}
