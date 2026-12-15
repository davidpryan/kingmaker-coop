using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Story-scene shortcuts for the test bot (issues #307, #314; area D of #354). Game-free part: which cutscene the
    /// bot may play out of its story place, which book event or chapter screen it may open, and which answer it takes
    /// on the way through. The game part (src/Game/GameBridge.Botscene.cs) reads the blueprints into the plain values
    /// below. Test bot only: nothing here runs for players. No game or Steam types here.
    /// </summary>
    public static class Scenepick
    {
        /// <summary>
        /// Cutscene commands that only move, animate, wait, talk in a bubble, lock the controls or move the camera:
        /// played out of their story place they change nothing that lasts (2.1.7b type names, Kingmaker.AreaLogic.
        /// Cutscenes.Commands). Every other command (CommandAction runs any game action; dialogs, time skips,
        /// teleports, fights, camp, encounters, facts, timelines that need their scene) and any unknown name is unsafe.
        /// </summary>
        public static readonly string[] SafeCommands =
        {
            "CommandDelay", "CommandLockControls", "CommandBark", "CommandCameraFollow", "CommandCameraShake", "CommandMoveCamera",
            "CommandUnitLookAt", "CommandCrossfadeToIdle", "CommandFadeout", "CommandDebugLog", "CommandMarkUnitControlled",
            "CommandStopUnit", "CommandPlayAnimationSequence", "CommandUnitPlayCutsceneAnimation", "CommandMoveUnit",
            "CommandReevaluateParameters",
        };

        /// <summary>Longest wait the picker takes (seconds of CommandDelay along the longest gate chain).</summary>
        public const float PickMaxDelaySeconds = 40f;
        /// <summary>Most commands the picker takes: a short scene.</summary>
        public const int PickMaxCommands = 30;
        /// <summary>Waits the picker prefers at least (seconds), so the scene is still playing when the script looks.</summary>
        public const float PickMinDelaySeconds = 3f;

        public static bool SafeCommand(string typeName) { return typeName != null && Array.IndexOf(SafeCommands, typeName) >= 0; }

        /// <summary>A cutscene blueprint as the game part saw it on this copy.</summary>
        public class Scene
        {
            public string Name = "", Guid = "";
            public bool Background;
            /// <summary>A track that repeats: such a scene never ends by itself.</summary>
            public bool Repeats;
            /// <summary>The type names of all its commands (every gate reached from the start).</summary>
            public List<string> Commands = new List<string>();
            /// <summary>Its default parameters could all be worked out in the loaded area (none counts as true).</summary>
            public bool ParamsOk = true;
            /// <summary>Every command's controlled unit could be worked out in the loaded area (an evaluator that
            /// names a unit of another area throws there).</summary>
            public bool UnitsOk = true;
            /// <summary>It has a CommandLockControls that locks (Lock set): Game.CutsceneLock goes on while it plays.</summary>
            public bool Locks;
            /// <summary>A party member it would control, or "".</summary>
            public string HoldsParty = "";
            /// <summary>The waits along its longest chain of gates, in seconds.</summary>
            public float DelaySeconds;
        }

        /// <summary>Why the bot should not play this scene here (null: it may). First reason only.</summary>
        public static string Why(Scene s)
        {
            if (s == null) return "no such cutscene";
            if (s.Background) return "a background cutscene (no player sees it; not watched by the mod)";
            if (s.Repeats) return "a track repeats (it would not end by itself)";
            if (s.Commands.Count == 0) return "no commands";
            string bad = s.Commands.FirstOrDefault(c => !SafeCommand(c));
            if (bad != null) return "command " + bad + " may change the story or needs its scene";
            if (!s.ParamsOk) return "a parameter cannot be worked out in this area";
            if (!s.UnitsOk) return "a unit it moves is not in this area";
            return null;
        }

        /// <summary>
        /// The scene "play-cutscene pick" takes: one that Why allows, short (PickMaxCommands, PickMaxDelaySeconds),
        /// whose name contains <paramref name="filter"/> (case ignored; null or "" any). Preferred: locks the controls
        /// (#308's refusal shows), then holds a party member, then lasts PickMinDelaySeconds (still playing when the
        /// script looks), then fewer commands, then a shorter wait, then the guid
        /// (so every copy with the same blueprints picks the same). -1 and why when none.
        /// </summary>
        public static int Pick(IList<Scene> scenes, string filter, out string why)
        {
            why = null;
            int best = -1, seen = 0, safe = 0;
            for (int i = 0; i < scenes.Count; i++)
            {
                Scene s = scenes[i];
                if (s == null || s.Background) continue;
                if (!string.IsNullOrEmpty(filter) && s.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                seen++;
                if (Why(s) != null) continue;
                safe++;
                if (s.Commands.Count > PickMaxCommands || s.DelaySeconds > PickMaxDelaySeconds) continue;
                if (best < 0 || Better(s, scenes[best])) best = i;
            }
            if (best < 0)
                why = seen == 0 ? "no foreground cutscene" + (string.IsNullOrEmpty(filter) ? "" : " named like '" + filter + "'")
                    : safe == 0 ? "none of " + seen + " foreground cutscene(s) can be played safely here (list-cutscenes all: why)"
                    : safe + " can be played here but none is short (at most " + PickMaxCommands + " commands, " + PickMaxDelaySeconds + " s of waits)";
            return best;
        }

        static bool Better(Scene a, Scene b)
        {
            if (a.Locks != b.Locks) return a.Locks;
            bool ah = a.HoldsParty != "", bh = b.HoldsParty != "";
            if (ah != bh) return ah;
            bool al = a.DelaySeconds >= PickMinDelaySeconds, bl = b.DelaySeconds >= PickMinDelaySeconds;
            if (al != bl) return al;
            if (a.Commands.Count != b.Commands.Count) return a.Commands.Count < b.Commands.Count;
            if (a.DelaySeconds != b.DelaySeconds) return a.DelaySeconds < b.DelaySeconds;
            return string.CompareOrdinal(a.Guid, b.Guid) < 0;
        }

        /// <summary>
        /// Run D: foreground cutscenes still playing, without the ambient ones (idle scenes the area plays for as long as it is loaded,
        /// already running when the bot first looked). "cutscene-state none" asks about the rest.
        /// </summary>
        public static List<string> WithoutAmbient(IEnumerable<string> playing, ICollection<string> ambient)
        {
            var left = new List<string>();
            if (playing == null) return left;
            foreach (string p in playing) if (ambient == null || !ambient.Contains(p)) left.Add(p);
            return left;
        }

        /// <summary>One line of "list-cutscenes".</summary>
        public static string Line(Scene s)
        {
            string why = Why(s);
            return s.Name + " " + s.Guid + " cmds=" + s.Commands.Count + " waits=" + s.DelaySeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "s"
                + (s.Locks ? " locks" : "") + (s.HoldsParty != "" ? " holds=" + s.HoldsParty : "") + (why == null ? "" : " [no: " + why + "]");
        }

        // ------------------------------------------------------------------ conversations: book events, chapter screens

        /// <summary>The game's DialogType names (2.1.7b: Common, Book, Interchapter) from a script word; null if none.</summary>
        public static string DialogKind(string word)
        {
            switch ((word ?? "").ToLowerInvariant())
            {
                case "book": return "Book";
                case "interchapter": case "chapter": return "Interchapter";
                case "common": return "Common";
                case "any": return "";
            }
            return null;
        }

        /// <summary>A conversation blueprint as the game part saw it (a walk of its cues and answers).</summary>
        public class Talk
        {
            public string Name = "", Kind = "";
            /// <summary>Its conditions hold and a first cue can show now.</summary>
            public bool Startable;
            /// <summary>Answers where the player chooses who acts (CharacterSelection Manual: the book event's
            /// choose-character step).</summary>
            public int Choices;
            /// <summary>A TimeSkip action somewhere in it.</summary>
            public bool TimeSkip;
            /// <summary>The chapter a SwitchChapter in it moves to; 0 none.</summary>
            public int Chapter;
            /// <summary>An action that starts a fight or a trade.</summary>
            public bool Fight, Trade;
            /// <summary>Cues and answers walked (a size).</summary>
            public int Nodes;
        }

        /// <summary>Why the bot should not open this one (null: it may).</summary>
        public static string Why(Talk t)
        {
            if (t == null) return "no such conversation";
            if (!t.Startable) return "its conditions do not hold now";
            if (t.Fight) return "it can start a fight";
            if (t.Trade) return "it opens a trade";
            return null;
        }

        /// <summary>
        /// The conversation "book-start" takes for a kind ("Book" or "Interchapter"): of that kind, Why allows it, name
        /// contains the filter. Preferred for a book event: one with a choose-character step; for a chapter screen: one
        /// that switches the chapter or skips time (what such a screen is for). Then the smaller one, then the name.
        /// </summary>
        public static int PickTalk(IList<Talk> talks, string kind, string filter, out string why)
        {
            why = null;
            int best = -1, seen = 0, ok = 0;
            for (int i = 0; i < talks.Count; i++)
            {
                Talk t = talks[i];
                if (t == null || (kind != "" && t.Kind != kind)) continue;
                if (!string.IsNullOrEmpty(filter) && t.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                seen++;
                if (Why(t) != null) continue;
                ok++;
                if (best < 0 || BetterTalk(t, talks[best], kind)) best = i;
            }
            if (best < 0)
                why = seen == 0 ? "no " + (kind == "" ? "" : kind + " ") + "conversation" + (string.IsNullOrEmpty(filter) ? "" : " named like '" + filter + "'")
                    : "none of " + seen + " " + (kind == "" ? "" : kind + " ") + "conversation(s) can start here now without a fight or trade";
            return best;
        }

        static bool BetterTalk(Talk a, Talk b, string kind)
        {
            bool aw, bw;
            if (kind == "Interchapter") { aw = a.Chapter > 0 || a.TimeSkip; bw = b.Chapter > 0 || b.TimeSkip; }
            else { aw = a.Choices > 0; bw = b.Choices > 0; }
            if (aw != bw) return aw;
            if (a.Nodes != b.Nodes) return a.Nodes < b.Nodes;
            return string.CompareOrdinal(a.Name, b.Name) < 0;
        }

        /// <summary>One line of "list-dialogs".</summary>
        public static string Line(Talk t)
        {
            string why = Why(t);
            return t.Name + " " + t.Kind + " nodes=" + t.Nodes + (t.Choices > 0 ? " choose=" + t.Choices : "") + (t.TimeSkip ? " timeskip" : "")
                + (t.Chapter > 0 ? " chapter=" + t.Chapter : "") + (why == null ? " [can start]" : " [no: " + why + "]");
        }

        /// <summary>An answer on offer, as the game part saw it.</summary>
        public class Offer
        {
            public bool Selectable = true;
            /// <summary>The player picks who acts (CharacterSelection Manual).</summary>
            public bool Manual;
            /// <summary>Lines and answers to the nearest choose-character answer from here (int.MaxValue none).</summary>
            public int ToChoice = int.MaxValue;
            /// <summary>Leads to a fight or trade soon (the walk found one).</summary>
            public bool Risky;
        }

        /// <summary>
        /// "book-through": the answer to take to get through the conversation: the first selectable one that is not
        /// risky, else the first selectable one, else the first. -1 when none is on offer (the game's Continue answer).
        /// </summary>
        public static int Through(IList<Offer> offers)
        {
            if (offers == null || offers.Count == 0) return -1;
            for (int i = 0; i < offers.Count; i++) if (offers[i] != null && offers[i].Selectable && !offers[i].Risky) return i;
            for (int i = 0; i < offers.Count; i++) if (offers[i] != null && offers[i].Selectable) return i;
            return 0;
        }

        /// <summary>
        /// "book-to-choose": the answer that leads nearest to a choose-character answer (ties: the first). -1 when a
        /// choose-character answer is on offer now (stop: the next step is the player's) or none leads to one.
        /// </summary>
        public static int TowardChoice(IList<Offer> offers, out bool choiceNow)
        {
            choiceNow = false;
            if (offers == null) return -1;
            int best = -1;
            for (int i = 0; i < offers.Count; i++)
            {
                Offer o = offers[i];
                if (o == null || !o.Selectable) continue;
                if (o.Manual) { choiceNow = true; return -1; }
                if (o.ToChoice == int.MaxValue) continue;
                if (best < 0 || o.ToChoice < offers[best].ToChoice) best = i;
            }
            return best;
        }

        /// <summary>"book-state": the weariness token, the same on both copies when the party is (names without spaces, hours whole).</summary>
        public static string Weary(IEnumerable<KeyValuePair<string, float>> hoursByName, IEnumerable<int> stacks)
        {
            var parts = new List<string>();
            var s = stacks == null ? new List<int>() : stacks.ToList();
            int n = 0;
            if (hoursByName != null)
                foreach (var kv in hoursByName)
                {
                    string name = (kv.Key ?? "?").Replace(" ", "").Replace(",", "");
                    parts.Add(name + ":" + (n < s.Count ? s[n] : 0) + ":" + Math.Floor(kv.Value).ToString("0", System.Globalization.CultureInfo.InvariantCulture));
                    n++;
                }
            return parts.Count == 0 ? "none" : string.Join(",", parts.ToArray());
        }
    }

    /// <summary>
    /// What the cutscene bot actions remember on one copy: the last foreground cutscene started here and the last the
    /// host announced (cutscene.start / cutscene.end). Game-free so the tests can drive it.
    /// </summary>
    public class SceneMemory
    {
        public string LastGuid = "", LastName = "", LastFrom = "";
        public double LastAt = -1;
        public string HostGuid = "", HostName = "";
        public bool HostEnded;
        public double HostAt = -1;

        /// <summary>A foreground cutscene started on this copy.</summary>
        public void StartedHere(string guid, string name, double now)
        {
            if (string.IsNullOrEmpty(guid)) return;
            LastGuid = guid; LastName = name ?? ""; LastFrom = "here"; LastAt = now;
        }

        /// <summary>A cutscene.start / cutscene.end message from the host (on a joined copy).</summary>
        public void Heard(string topic, string guid, string name, double now)
        {
            if (string.IsNullOrEmpty(guid)) return;
            if (topic == "cutscene.start")
            {
                HostGuid = guid; HostName = name ?? ""; HostEnded = false; HostAt = now;
                if (LastAt < 0 || LastFrom != "here" || now >= LastAt) { LastGuid = guid; LastName = name ?? ""; LastFrom = "host"; LastAt = now; }
            }
            else if (topic == "cutscene.end" && guid == HostGuid) { HostEnded = true; HostAt = now; }
        }

        /// <summary>"cutscene-last": the newest one seen here or announced by the host; null when none.</summary>
        public string Last(double now)
        {
            if (LastGuid == "") return null;
            return LastGuid + " " + LastName + " (" + (LastFrom == "here" ? "started here" : "announced by the host") + " "
                + Math.Max(0, now - LastAt).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " s ago)";
        }

        /// <summary>The bot's answer to "cutscene-last [need [name part]]" from <see cref="Last"/>. Without "need" none is a
        /// "skip:" (a print); with it none is a FAIL, and so is a newest cutscene whose text lacks the name part (PC fixture
        /// job 2026-12-15: hour-of-rage-late's print skipped and the rest of the scenario with it, a hollow pass).</summary>
        public static string LastAnswer(string last, string[] w)
        {
            bool need = w != null && w.Length > 1 && w[1] == "need";
            string want = need && w.Length > 2 ? w[2] : null;
#if COOP_MUT
            if (Mut.On("scenepick_need_skips")) need = false;
#endif
            if (last == null) return (need ? "fail: " : "skip: ") + "no foreground cutscene started here or announced by the host yet";
            if (want != null && last.IndexOf(want, StringComparison.OrdinalIgnoreCase) < 0) return "fail: the newest cutscene is not " + want + ": " + last;
            return "ok: " + last;
        }

        /// <summary>"cutscene-state": what this copy heard from the host.</summary>
        public string HostLine()
        {
            if (HostGuid == "") return "host: none announced";
            return "host: " + HostName + " " + (HostEnded ? "ended" : "playing");
        }
    }

    /// <summary>
    /// Cutscene catch-up (#364; switch GameBridge.CutsceneCatchUp, off by default). Unlike the rest of this file this
    /// runs for players too: a joined copy still plays a cutscene CutsceneLagSeconds after the host finished it. The
    /// game part (GameBridge.GapsTick) reads every entry of Game.State.Cutscenes, the list the game's own
    /// stop_cutscenes cheat walks (CutscenePlayerData.Queue holds only cutscenes started as queued, so story scenes
    /// played unqueued were never found). Matched by blueprint, as the cheat does: the host announces only the
    /// blueprint's guid and name, no start time or entity id. No game or Steam types here.
    /// </summary>
    public static class Scenecatch
    {
        /// <summary>One entry of Game.State.Cutscenes as the game part saw it.</summary>
        public class Entry
        {
            public string Guid = "";
            public bool Finished, Destroyed, Background;
        }

        /// <summary>Indices of the entries to stop: every foreground one with the host's blueprint still playing here.</summary>
        public static List<int> ToStop(IList<Entry> here, string hostGuid)
        {
            var result = new List<int>();
            if (here == null || string.IsNullOrEmpty(hostGuid)) return result;
            for (int i = 0; i < here.Count; i++)
            {
                Entry e = here[i];
                if (e != null && !e.Finished && !e.Destroyed && !e.Background && e.Guid == hostGuid) result.Add(i);
            }
            return result;
        }

        /// <summary>
        /// Ask the host (live catch-up, then its save) only when one was found playing here, stopped or not. Found
        /// nowhere: it no longer plays here (its end was missed), there is nothing to mend.
        /// </summary>
        public static bool AskHost(int found) { return found > 0; }

        /// <summary>The log line and the bot's last outcome.</summary>
        public static string Outcome(string name, int found, int stopped)
        {
            if (found == 0) return "cutscene '" + name + "' is not playing here by the game's own list: nothing stopped, nothing asked";
            return "cutscene '" + name + "': stopped " + stopped + " of " + found + " playing here; asked for the host's state";
        }

        /// <summary>
        /// Bot "cutscene-catchup done", for "retry": ok once a catch-up since "cutscene-catchup on" found the scene;
        /// fail when it ran and found nothing (#364's fault); skip when the scene here ended by itself first (the
        /// round cannot show the catch-up); otherwise not yet.
        /// </summary>
        public static string DoneAnswer(bool on, int tries, int found, string last, bool playingHere, bool hostEndPending)
        {
            if (!on) return "fail: catch-up is off on this copy (cutscene-catchup on first)";
            if (found > 0) return "ok: " + last;
            if (tries > 0) return "fail: " + last;
            if (!playingHere && !hostEndPending) return "skip: no cutscene the host finished is still playing here (it ended by itself before the catch-up's wait)";
            return "fail: not yet" + (hostEndPending ? " (the host finished it; waiting out the lag)" : " (the host has not finished it)");
        }
    }
}
