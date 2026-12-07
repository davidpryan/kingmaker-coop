using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Alignments;
using Kingmaker.Kingdom;
using Kingmaker.Kingdom.Tasks;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botchoice" part. Test bot only: nothing here runs for players, sends a message or installs
    // a hook; nothing is changed (reports only). Written 2026-12-07 for the irreversible-story-choice scenarios
    // (docs/risks/choice-scenarios.md; risk items walkthrough-early.md 17, walkthrough-middle.md 34 to 37). NOT built
    // against the game's dlls (no Mac in the cloud): The flag, quest, kingdom
    // and roster reads copy calls other parts already make (Flagsig, Kingdom, BotKingdom, BotParty). The rule is
    // src/Storychoice.cs.
    //
    //   choice-print [part|part]   this copy: one line "choice flags <n:hash> quests <n:hash> events <n:hash> roster <n:hash> align <n:hash>"
    //                              for "expect-same flags" (or quests, events, roster, align; a section that could not be read
    //                              is n/a). Only entries whose name holds one of the parts (case ignored; none: all). The entries
    //                              of each section are in the log ("Co-op: test bot: choice-print flags 3: a=1;...") so two logs diff.
    //     flags    unlocked story flags (Player.UnlockableFlags.UnlockedFlags): name=value
    //     quests   Player.QuestBook.Quests and their objectives: name=state (quests as "q:", objectives as "o:")
    //     events   the kingdom's active and finished events (KingdomState.ActiveEvents / FinishedEvents): name=active|finished
    //     align    the main character's alignment (Descriptor.Alignment: Value and Vector), always, not filtered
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
            sections["events"] = ChoiceTry("events", notes, () => ChoiceEvents(parts));
            sections["roster"] = ChoiceTry("roster", notes, () => ChoiceRoster(player, parts));
            sections["align"] = ChoiceTry("align", notes, () => ChoiceAlign(player));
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

        // The main character's alignment: UnitDescriptor.Alignment (a field, Kingmaker.UnitLogic.Alignments.UnitAlignment), its Value
        // (the named alignment) and Vector (IL, 2026-12-07). Not filtered by name: it is always in the report.
        static List<string> ChoiceAlign(Player player)
        {
            UnitEntityData me = player.MainCharacter.Value;
            if (me == null || me.Descriptor == null || me.Descriptor.Alignment == null) return null;
            var a = me.Descriptor.Alignment;
            var all = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("alignment", a.Value.ToString() + "/" + a.Vector.x.ToString("0.##", CultureInfo.InvariantCulture) + ":" + a.Vector.y.ToString("0.##", CultureInfo.InvariantCulture)) };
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
