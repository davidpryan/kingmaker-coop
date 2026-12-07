using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.Kingdom;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botchoice" part. Test bot only: nothing here runs for players, sends a message or installs
    // a hook; nothing is changed (reports only). Written 2026-12-07 for the irreversible-story-choice scenarios
    // (docs/risks/choice-scenarios.md; risk items walkthrough-early.md 17, walkthrough-middle.md 34 to 37). NOT built
    // against the game's dlls (no Mac in the cloud): the unsure reads (etudes) go by reflection on purpose, so a wrong
    // guess about where they live gives "n/a" for that section and a log line, not a compile error. The flag, quest, kingdom
    // and roster reads copy calls other parts already make (Flagsig, Kingdom, BotKingdom, BotParty). The rule is
    // src/Storychoice.cs.
    //
    //   choice-print [part|part]   this copy: one line "choice flags <n:hash> quests <n:hash> etudes <n:hash> events <n:hash> roster <n:hash> align <n:hash>"
    //                              for "expect-same flags" (or quests, etudes, events, roster; a section that could not be read
    //                              is n/a). Only entries whose name holds one of the parts (case ignored; none: all). The entries
    //                              of each section are in the log ("Co-op: test bot: choice-print flags 3: a=1;...") so two logs diff.
    //     flags    unlocked story flags (Player.UnlockableFlags.UnlockedFlags): name=value
    //     quests   Player.QuestBook.Quests and their objectives: name=state (quests as "q:", objectives as "o:")
    //     etudes   by reflection: a member of Player (or of Game.Instance) whose type name holds "Etude", its entries as name=state
    //     events   the kingdom's active and finished events (KingdomState.ActiveEvents / FinishedEvents): name=active|finished
    //     align    the main character's alignment by reflection (Descriptor.Alignment: Value and Vector), always, not filtered
    //     roster   every character the player has: party, reserve, lost list (PartyCharacters, RemoteCompanions, ExCompanions): name=where
    public partial class GameBridge
    {
        #region botchoice
#if !COOP_STUBS
        static string ChoiceName(object o)
        {
            if (o == null) return null;
            var u = o as UnityEngine.Object;
            return u != null ? u.name : o.ToString();
        }

        static object ChoiceMember(object o, string name)
        {
            if (o == null) return null;
            try
            {
                var p = o.GetType().GetProperties().FirstOrDefault(x => x.Name == name && x.CanRead && x.GetIndexParameters().Length == 0);
                if (p != null) return p.GetValue(o, null);
                var f = o.GetType().GetFields().FirstOrDefault(x => x.Name == name);
                return f != null ? f.GetValue(o) : null;
            }
            catch (Exception) { return null; }
        }

        string BotChoice(string[] w)
        {
            if (w.Length == 0 || w[0] != "choice-print") return null;
            Player player = Game.Instance.Player;
            string[] parts = Storychoice.Parts(w, 1);
            var sections = new Dictionary<string, List<string>>();
            var notes = new List<string>();
            sections["flags"] = ChoiceTry("flags", notes, () => ChoiceFlags(player, parts));
            sections["quests"] = ChoiceTry("quests", notes, () => ChoiceQuests(player, parts));
            sections["etudes"] = ChoiceTry("etudes", notes, () => ChoiceEtudes(player, parts, notes));
            sections["events"] = ChoiceTry("events", notes, () => ChoiceEvents(parts));
            sections["roster"] = ChoiceTry("roster", notes, () => ChoiceRoster(player, parts));
            sections["align"] = ChoiceTry("align", notes, () => ChoiceAlign(player, notes));
            foreach (string s in Storychoice.Sections)
                if (sections[s] != null) Log("Co-op: test bot: choice-print " + Storychoice.LogText(s, sections[s]));
            foreach (string n in notes) Log("Co-op: test bot: choice-print " + n);
            return "ok: " + Storychoice.Line(sections) + (notes.Count > 0 ? " (" + notes.Count + " note(s) in the log)" : "");
        }

        static List<string> ChoiceTry(string section, List<string> notes, Func<List<string>> read)
        {
            try { return read(); }
            catch (Exception ex) { notes.Add(section + " could not be read: " + ex.GetType().Name + " " + ex.Message); return null; }
        }

        static List<string> ChoiceFlags(Player player, string[] parts)
        {
            var all = new List<KeyValuePair<string, string>>();
            foreach (var kv in player.UnlockableFlags.UnlockedFlags)
                if (kv.Key != null) all.Add(new KeyValuePair<string, string>(kv.Key.name, kv.Value.ToString(CultureInfo.InvariantCulture)));
            return Storychoice.Select(all, parts);
        }

        static List<string> ChoiceQuests(Player player, string[] parts)
        {
            var all = new List<KeyValuePair<string, string>>();
            foreach (var quest in player.QuestBook.Quests)
            {
                if (quest == null || quest.Blueprint == null) continue;
                all.Add(new KeyValuePair<string, string>("q:" + quest.Blueprint.name, quest.State.ToString()));
                foreach (var objective in quest.Objectives)
                    if (objective != null && objective.Blueprint != null) all.Add(new KeyValuePair<string, string>("o:" + objective.Blueprint.name, objective.State.ToString()));
            }
            return Storychoice.Select(all, parts);
        }

        // Etudes: where the game keeps them is a guess (a member of Player, or of Game, whose type name holds "Etude"). Each entry
        // of its first collection becomes name=state: a dictionary's key and value, or an item's Blueprint and State/IsPlaying.
        static List<string> ChoiceEtudes(Player player, string[] parts, List<string> notes)
        {
            object holder = null; string where = null;
            foreach (object root in new object[] { player, Game.Instance })
            {
                if (root == null) continue;
                foreach (var p in root.GetType().GetProperties())
                    if (p.CanRead && p.GetIndexParameters().Length == 0 && p.PropertyType.Name.IndexOf("Etude", StringComparison.OrdinalIgnoreCase) >= 0)
                    { try { holder = p.GetValue(root, null); where = root.GetType().Name + "." + p.Name; } catch (Exception) { } if (holder != null) break; }
                if (holder != null) break;
                foreach (var f in root.GetType().GetFields())
                    if (f.FieldType.Name.IndexOf("Etude", StringComparison.OrdinalIgnoreCase) >= 0)
                    { try { holder = f.GetValue(root); where = root.GetType().Name + "." + f.Name; } catch (Exception) { } if (holder != null) break; }
                if (holder != null) break;
            }
            if (holder == null) { notes.Add("etudes: no member of Player or Game with an 'Etude' type; section is n/a (find where the game keeps them and fix ChoiceEtudes)"); return null; }
            var all = new List<KeyValuePair<string, string>>();
            // the first member of the holder (or the holder itself) that is a collection of entries
            object list = holder as System.Collections.IEnumerable != null ? holder : null;
            if (list == null)
            {
                foreach (var p in holder.GetType().GetProperties())
                {
                    if (!p.CanRead || p.GetIndexParameters().Length > 0 || p.PropertyType == typeof(string) || !typeof(System.Collections.IEnumerable).IsAssignableFrom(p.PropertyType)) continue;
                    try { list = p.GetValue(holder, null); } catch (Exception) { }
                    if (list != null) { where += "." + p.Name; break; }
                }
            }
            if (list == null) { notes.Add("etudes: " + where + " holds no collection; section is n/a"); return null; }
            notes.Add("etudes read from " + where);
            foreach (object item in (System.Collections.IEnumerable)list)
            {
                if (item == null) continue;
                object key = ChoiceMember(item, "Key"), value = ChoiceMember(item, "Value");
                if (key != null || value != null) { all.Add(new KeyValuePair<string, string>(ChoiceName(key) ?? "?", value == null ? "" : value.ToString())); continue; }
                object bp = ChoiceMember(item, "Blueprint");
                object state = ChoiceMember(item, "State") ?? ChoiceMember(item, "IsPlaying") ?? ChoiceMember(item, "IsCompleted");
                all.Add(new KeyValuePair<string, string>(ChoiceName(bp ?? item) ?? "?", state == null ? "" : state.ToString()));
            }
            return Storychoice.Select(all, parts);
        }

        static List<string> ChoiceEvents(string[] parts)
        {
            if (!KingdomState.Founded) return new List<string>();
            KingdomState k = KingdomState.Instance;
            var all = new List<KeyValuePair<string, string>>();
            foreach (KingdomEvent e in k.ActiveEvents)
                if (e != null && e.EventBlueprint != null) all.Add(new KeyValuePair<string, string>(e.EventBlueprint.name, e.IsFinished ? "finished" : "active"));
            foreach (var e in k.FinishedEvents)
                if (e != null && e.Event != null) all.Add(new KeyValuePair<string, string>(ChoiceName((object)e.Event) ?? "?", "finished"));
            return Storychoice.Select(all, parts);
        }

        // The main character's alignment, by reflection (nobody has read it in the game yet): a property named Alignment on the
        // Descriptor, its Value (the named alignment) and Vector. Not filtered by name: it is always in the report.
        static List<string> ChoiceAlign(Player player, List<string> notes)
        {
            UnitEntityData me = player.MainCharacter.Value;
            object alignment = me != null && me.Descriptor != null ? ChoiceMember(me.Descriptor, "Alignment") : null;
            if (alignment == null) { notes.Add("align: no member named Alignment on the main character's Descriptor; section is n/a (fix ChoiceAlign)"); return null; }
            object name = ChoiceMember(alignment, "Value"), vector = ChoiceMember(alignment, "Vector");
            var all = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("alignment", Convert.ToString(name ?? alignment, CultureInfo.InvariantCulture) + "/" + Convert.ToString(vector, CultureInfo.InvariantCulture)) };
            return Storychoice.Select(all, null);
        }

        static List<string> ChoiceRoster(Player player, string[] parts)
        {
            var all = new List<KeyValuePair<string, string>>();
            Action<IEnumerable<UnitReference>, string> add = (refs, where) =>
            {
                foreach (UnitReference r in refs)
                {
                    UnitEntityData u = r.Value;
                    if (u == null || u.Descriptor == null || u.Descriptor.IsPet) continue;
                    all.Add(new KeyValuePair<string, string>(u.Blueprint != null ? u.Blueprint.name : (u.CharacterName ?? "?"), where));
                }
            };
            add(player.PartyCharacters, "party");
            add(player.RemoteCompanions, "reserve");
            add(player.ExCompanions, "lost");
            return Storychoice.Select(all, parts);
        }
#else
        string BotChoice(string[] w) { return null; }
#endif
        #endregion
    }
}
