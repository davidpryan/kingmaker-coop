#if !COOP_STUBS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Area;
using Kingmaker.EntitySystem.Persistence;
using UnityEngine;
using UnityEngine.SceneManagement;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "scenedump" part. Test bot only; nothing here runs for players, and nothing here writes
    // outside the mod's own folder (docs/scenedump.md).
    //
    // What designers placed in a level (script zones, unit spawners, map objects and their interaction parts, perception
    // checks, flag triggers, area transitions, the hand-written map scripts of Kingmaker.Designers.TempMapCode) is in the
    // area's scene files, not in its blueprint, so bp-dump cannot see it, and the scene files need Unity 2018.4 type trees
    // to read offline. These words read the scenes the game has loaded, with bp-dump's walker (GameBridge.Bpdump.cs):
    //
    //   scenes-print                     any copy: the loaded area and its loaded scene names, sorted ("scenes <list>" for expect-same)
    //   scene-dump <file> [type T|U] [name N] [has X] [all] [max n] [depth n]
    //                                    any copy in a game: every kept component of every loaded scene, one JSON line
    //                                    each, appended to <mod folder>/bpdump/<file>. Filter words: src/Scenedump.cs.
    //   scene-tour <file> [area A|B] [skip A|B] [dungeons] [restart] [type ..] [name ..] [has ..] [all] [max n] [depth n]
    //                                    host, staged for "retry": loads every area in turn (first enter point by name,
    //                                    Game.LoadArea, no autosave) and dumps its scenes into <file>. Answers "fail: on
    //                                    the way ..." until every area is done, then "ok". Progress is kept in
    //                                    <file without extension>.tour.tsv, so a crashed or stopped run goes on where it
    //                                    stopped; "restart" starts again.
    //
    // A line: {"area":..,"scene":..,"path":"Root/Child/Obj","active":bool,"enabled":bool,"pos":[x,y,z],"uid":..,
    //          "type":..,"bases":[..],"ns":..,"fields":{..}}
    // "uid" is the UniqueId of the EntityViewBase on the same object (what the blueprints' EntityReference names), when
    // there is one. Inside "fields", a reference to another object in a scene is {"$obj":path,"$scene":..,"$type":..}; a
    // blueprint reference placed in a scene is {"$type":"BlueprintReference","guid":..} (look the guid up in
    // blueprint-names.tsv); the rest is as bp-dump writes it.
    //
    // Game members used (2.1.7b, read from Assembly-CSharp on the cloud machine; none of this has run in the game):
    // Game.CurrentlyLoadedArea, Game.LoadArea(BlueprintAreaEnterPoint, AutoSaveMode) (as GameBridge.Encounter.cs),
    // BlueprintAreaEnterPoint.Area, Kingmaker.Dungeon.Blueprints.BlueprintDungeonArea (by class name),
    // LoadingProcess.Instance.IsLoadingInProcess, Game.DialogController.Dialog/StopDialog() (as GameBridge.Botscene.cs),
    // EntityViewBase.UniqueId (field), ResourcesLibrary.GetBlueprints<T>(); Unity SceneManager.sceneCount/GetSceneAt,
    // Scene.GetRootGameObjects, GetComponentsInChildren<MonoBehaviour>(true).
    public partial class GameBridge
    {
#if !COOP_STUBS
        // scene-tour's state between calls (strings and numbers only: tools/coretypes).
        static string _tourTarget, _tourTargetName, _tourFile;
        static float _tourStarted = -1f, _tourArrived = -1f;
        const float TourLoadLimit = 240f;     // real seconds a load may take before the area counts as failed
        const float TourSettle = 4f;          // real seconds after arrival before the scenes are read

        /// <summary>Bot action of this part; null when the words are not it.</summary>
        string ScenedumpAction(string[] w)
        {
            if (w[0] != "scene-dump" && w[0] != "scene-tour" && w[0] != "scenes-print") return null;
            try
            {
                if (!InGame) return w[0] == "scene-tour" ? "fail: on the way: not in a game (load a save first)" : "fail: not in a game";
                if (w[0] == "scenes-print") return "ok: area " + ScenedumpHere() + "; scenes " + string.Join(",", ScenedumpScenes().ToArray());
                string mod = LeaveModFolder ?? (LogFolder != null ? Path.GetDirectoryName(LogFolder.TrimEnd('/', '\\')) : null);
                if (string.IsNullOrEmpty(mod)) return "fail: the mod folder is not known yet";
                string folder = Path.Combine(mod, "bpdump");
                Directory.CreateDirectory(folder);
                bool tour = w[0] == "scene-tour";
                if (w.Length < 2) return tour ? "fail: scene-tour <file> [area A|B] [skip A|B] [dungeons] [restart] [type T] [name N] [has X] [all] [max n] [depth n]"
                                              : "fail: scene-dump <file> [type T|U] [name N] [has X] [all] [max n] [depth n]";
                string file = Bpdump.SafeFileName(w[1]);
                if (file.Length == 0) return "fail: " + w[0] + " needs a file name (letters, digits, - _ .)";
                string error;
                SceneFilter filter = SceneFilter.Parse(w, 2, tour, out error);
                if (filter == null) return "fail: " + error;
                if (!tour)
                {
                    int lines, truncated;
                    ScenedumpWrite(Path.Combine(folder, file), filter, out lines, out truncated);
                    return "ok: " + lines + " component(s) of " + ScenedumpHere() + " (scenes " + string.Join(",", ScenedumpScenes().ToArray()) + ") written to bpdump/" + file
                        + (truncated > 0 ? "; " + truncated + " cut short by depth or size" : "") + (lines >= filter.Max ? "; stopped at max " + filter.Max : "");
                }
                return ScenedumpTour(folder, file, filter);
            }
            catch (Exception ex) { return "fail: " + w[0] + ": " + ex.GetType().Name + ": " + ex.Message; }
        }

        static string ScenedumpHere()
        {
            Game game = Game.Instance;
            return game != null && game.CurrentlyLoadedArea != null ? game.CurrentlyLoadedArea.name : "(no area)";
        }

        static List<string> ScenedumpScenes()
        {
            var names = new List<string>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene s = SceneManager.GetSceneAt(i);
                if (s.IsValid() && s.isLoaded) names.Add(s.name);
            }
            names.Sort(StringComparer.Ordinal);
            return names;
        }

        /// <summary>Appends one line per kept component of every loaded scene to <paramref name="path"/>.</summary>
        void ScenedumpWrite(string path, SceneFilter filter, out int lines, out int truncated)
        {
            lines = 0; truncated = 0;
            string area = ScenedumpHere();
            var chainCache = new Dictionary<Type, List<string>>();
            using (var writer = new StreamWriter(path, true, new UTF8Encoding(false)))
            {
                for (int i = 0; i < SceneManager.sceneCount && lines < filter.Max; i++)
                {
                    Scene scene = SceneManager.GetSceneAt(i);
                    if (!scene.IsValid() || !scene.isLoaded) continue;
                    foreach (GameObject root in scene.GetRootGameObjects())
                    {
                        if (root == null) continue;
                        foreach (MonoBehaviour c in root.GetComponentsInChildren<MonoBehaviour>(true))
                        {
                            if (c == null) continue;   // a missing script
                            Type type = c.GetType();
                            List<string> chain;
                            if (!chainCache.TryGetValue(type, out chain)) chainCache[type] = chain = BpdumpChain(type);
                            string objPath = BpdumpWalker.ScenePath(c.transform);
                            if (!filter.Matches(type.Namespace, chain, objPath)) continue;
                            var head = new StringBuilder(256);
                            head.Append("\"area\":").Append(Bpdump.Quote(area));
                            head.Append(",\"scene\":").Append(Bpdump.Quote(scene.name));
                            head.Append(",\"path\":").Append(Bpdump.Quote(objPath));
                            head.Append(",\"active\":").Append(c.gameObject.activeInHierarchy ? "true" : "false");
                            head.Append(",\"enabled\":").Append(c.enabled ? "true" : "false");
                            Vector3 p = c.transform.position;
                            head.Append(",\"pos\":").Append(Scenedump.Position(p.x, p.y, p.z));
                            string uid = ScenedumpUid(c);
                            if (uid != null) head.Append(",\"uid\":").Append(Bpdump.Quote(uid));
                            head.Append(",\"type\":").Append(Bpdump.Quote(chain[0]));
                            head.Append(",\"bases\":[");
                            for (int k = 1; k < chain.Count; k++) { if (k > 1) head.Append(','); head.Append(Bpdump.Quote(chain[k])); }
                            head.Append("],\"ns\":").Append(Bpdump.Quote(type.Namespace));
                            var walker = new BpdumpWalker { Limit = filter.Depth };
                            string text;
                            try { text = walker.SceneComponent(head.ToString(), c); }
                            catch (Exception ex) { text = "{" + head + ",\"error\":" + Bpdump.Quote(ex.GetType().Name + ": " + ex.Message) + "}"; }
                            if (!filter.TextMatches(text)) continue;
                            if (walker.Truncated) truncated++;
                            writer.WriteLine(text);
                            if (++lines >= filter.Max) break;
                        }
                        if (lines >= filter.Max) break;
                    }
                }
            }
            Log("Co-op: test bot: scene-dump wrote " + lines + " components of " + area + " to " + path);
        }

        /// <summary>The UniqueId of the entity view on the component's object, if any (read by name: no game type in a field).</summary>
        static string ScenedumpUid(MonoBehaviour c)
        {
            var view = c.GetComponent<Kingmaker.View.EntityViewBase>();
            return view != null ? view.UniqueId : null;
        }

        string ScenedumpTour(string folder, string file, SceneFilter filter)
        {
            // Third review pass: hundreds of area loads with their scripts running; any save the game makes meanwhile must
            // not land in the real save folder (as soak and load-other-save refuse).
            if (SaveFolderOverride == null) return "fail: only on a test copy (savefolder.txt): scene-tour loads every area with its scripts";
            string outPath = Path.Combine(folder, file);
            string resume = Path.Combine(folder, Scenedump.ResumeName(file));
            if (_tourFile != outPath) { _tourFile = outPath; _tourTarget = null; _tourStarted = -1f; _tourArrived = -1f; }
            if (filter.Restart && _tourTarget == null && _tourStarted < 0)
            {
                if (File.Exists(resume)) File.Delete(resume);
                if (File.Exists(outPath)) File.Delete(outPath);
                _tourStarted = 0f;   // "restart" acts once per run of the step, not on every retry
            }
            if (LoadingProcess.Instance != null && LoadingProcess.Instance.IsLoadingInProcess) return "fail: on the way: loading " + (_tourTargetName ?? "an area");

            string[] resumeLines = File.Exists(resume) ? File.ReadAllLines(resume) : null;
            if (_tourTarget == null)
            {
                // A load this tour started and that never finished (the game hung or crashed, and was started again):
                // note it as failed so the tour does not load it again.
                foreach (KeyValuePair<string, string> h in Scenedump.TourHung(resumeLines))
                {
                    File.AppendAllText(resume, Scenedump.TourLine(h.Key, h.Value, "fail: the load never finished (game hung or closed; skipped on restart)", 0, null) + "\n");
                    Log("Co-op: test bot: scene-tour skips " + h.Value + ": its load never finished last time");
                }
                resumeLines = File.Exists(resume) ? File.ReadAllLines(resume) : null;
            }
            int ok, failed;
            HashSet<string> done = Scenedump.TourDone(resumeLines, out ok, out failed);
            List<BlueprintArea> areas = ScenedumpAreas.Selected(filter);
            Game game = Game.Instance;
            BlueprintArea here = game.CurrentlyLoadedArea;
            float now = Time.realtimeSinceStartup;

            if (_tourTarget != null)
            {
                bool arrived = here != null && here.AssetGuid == _tourTarget;
                if (arrived)
                {
                    if (_tourArrived < 0) _tourArrived = now;
                    if (now - _tourArrived < TourSettle) return "fail: on the way: in " + here.name + ", letting it settle";
                    int lines, truncated;
                    ScenedumpWrite(outPath, filter, out lines, out truncated);
                    File.AppendAllText(resume, Scenedump.TourLine(here.AssetGuid, here.name, "ok", lines, ScenedumpScenes()) + "\n");
                    done.Add(here.AssetGuid); ok++;
                    _tourTarget = null; _tourArrived = -1f;
                }
                else if (now - _tourStarted > TourLoadLimit || (here != null && now - _tourStarted > 30f))
                {
                    // Never arrived, or a script moved the party on at once: note it and go on.
                    string why = here != null ? "fail: ended in " + here.name : "fail: did not load in " + (int)TourLoadLimit + " s";
                    File.AppendAllText(resume, Scenedump.TourLine(_tourTarget, _tourTargetName, why, 0, null) + "\n");
                    done.Add(_tourTarget); failed++;
                    _tourTarget = null; _tourArrived = -1f;
                }
                else return "fail: on the way: loading " + _tourTargetName;
            }

            var guids = new List<string>(); var names = new List<string>();
            foreach (BlueprintArea a in areas) { guids.Add(a.AssetGuid); names.Add(a.name); }
            int total = areas.Count, left = 0;
            foreach (string g in guids) if (!done.Contains(g)) left++;
            while (true)
            {
                int next = Scenedump.NextArea(guids, names, done);
                if (next < 0)
                {
                    Log("Co-op: test bot: scene-tour finished, " + ok + " areas dumped, " + failed + " failed, into " + outPath);
                    _tourFile = null;   // a later tour in this game session starts afresh ("restart" acts again)
                    return "ok: scene-tour finished: " + ok + " area(s) dumped, " + failed + " failed (" + total + " on the tour); bpdump/" + file + ", progress in bpdump/" + Scenedump.ResumeName(file);
                }
                BlueprintArea area = areas[next];
                BlueprintAreaEnterPoint enter = ScenedumpAreas.EnterPoint(area);
                if (enter == null)
                {
                    File.AppendAllText(resume, Scenedump.TourLine(area.AssetGuid, area.name, "fail: no enter point", 0, null) + "\n");
                    done.Add(area.AssetGuid); failed++;
                    continue;
                }
                if (here == area)
                {
                    // Already here (the save's own area, or a script brought the party): read it without a load.
                    _tourTarget = area.AssetGuid; _tourTargetName = area.name; _tourStarted = now; _tourArrived = now - TourSettle;
                    return "fail: on the way: reading " + area.name + " (" + (total - left + 1) + " of " + total + ")";
                }
                try { if (game.DialogController != null && game.DialogController.Dialog != null) game.DialogController.StopDialog(); } catch (Exception) { }
                _tourTarget = area.AssetGuid; _tourTargetName = area.name; _tourStarted = now; _tourArrived = -1f;
                File.AppendAllText(resume, Scenedump.TourLine(area.AssetGuid, area.name, Scenedump.Loading, 0, null) + "\n");
                Log("Co-op: test bot: scene-tour loads " + area.name + " by " + enter.name + " (" + (total - left + 1) + " of " + total + ")");
                game.LoadArea(enter, AutoSaveMode.None);
                return "fail: on the way: loading " + area.name + " (" + (total - left + 1) + " of " + total + ")";
            }
        }

        // In a nested class: lambdas over game types must not become delegate caches of GameBridge itself (tools/coretypes).
        static class ScenedumpAreas
        {
            static Dictionary<string, BlueprintAreaEnterPoint> _enter;

            internal static List<BlueprintArea> Selected(SceneFilter filter)
            {
                var list = new List<BlueprintArea>();
                foreach (BlueprintArea a in ResourcesLibrary.GetBlueprints<BlueprintArea>())
                {
                    if (a == null) continue;
                    bool dungeon = false;
                    for (Type t = a.GetType(); t != null; t = t.BaseType) if (t.Name == "BlueprintDungeonArea") { dungeon = true; break; }
                    if (filter.AreaWanted(a.name, dungeon)) list.Add(a);
                }
                return list;
            }

            /// <summary>The area's enter point that comes first by name (then guid), so every run takes the same one.</summary>
            internal static BlueprintAreaEnterPoint EnterPoint(BlueprintArea area)
            {
                if (_enter == null)
                {
                    _enter = new Dictionary<string, BlueprintAreaEnterPoint>(StringComparer.OrdinalIgnoreCase);
                    foreach (BlueprintAreaEnterPoint e in ResourcesLibrary.GetBlueprints<BlueprintAreaEnterPoint>()
                                 .Where(e => e != null && e.Area != null)
                                 .OrderBy(e => e.name, StringComparer.Ordinal).ThenBy(e => e.AssetGuid, StringComparer.Ordinal))
                        if (!_enter.ContainsKey(e.Area.AssetGuid)) _enter[e.Area.AssetGuid] = e;
                }
                BlueprintAreaEnterPoint found;
                return _enter.TryGetValue(area.AssetGuid, out found) ? found : null;
            }
        }
#endif
    }
}
