using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace KingmakerCoop
{
    /// <summary>
    /// Game-free rules of the test bot's scene reader (src/Game/GameBridge.Scenedump.cs, docs/scenedump.md): which
    /// components of the loaded level scenes are written, the filter words, the tour's area order and its resume file.
    ///
    /// The blueprint dump (bp-dump, src/Bpdump.cs) cannot see what designers placed in a level: script zones, spawners,
    /// map objects with their interaction parts, perception checks, flag triggers and the hand-written map scripts
    /// (Kingmaker.Designers.TempMapCode and a few classes with no namespace). Those live in the area's scene files, which
    /// need Unity 2018.4 type trees to read offline. So the bot reads them from the scenes the game has loaded.
    ///
    /// Filter words (all must match; each takes alternatives separated by '|'):
    ///   type T     T equals (case ignored) the component's class name or one of its base class names, or the class name
    ///              contains T. Given, it replaces the default set (DefaultKeep); "all" keeps every component.
    ///   name N     the object's path in its scene ("Root/Triggers/Zone_01") contains N (case ignored)
    ///   has X      the written line contains X (case ignored)
    ///   all        every MonoBehaviour, renderers, sound and UI parts included (large)
    ///   max N      stop after N lines (default 20000 for scene-dump, per area for scene-tour)
    ///   depth N    nesting depth of a component's own parts (default 12)
    /// scene-tour also takes:
    ///   area A     only areas whose blueprint name contains A
    ///   skip A     leave out areas whose name contains A
    ///   dungeons   include the Beneath the Stolen Lands levels (BlueprintDungeonArea; left out by default: they are made
    ///              at run time from a seed, so their scenes say little)
    ///   restart    forget the resume file and start again
    /// Developer test areas (Scenedump.IsTestArea) are left out unless "area" names them.
    /// </summary>
    public class SceneFilter
    {
        public List<string> Types = new List<string>();
        public List<string> Names = new List<string>();
        public List<string> Has = new List<string>();
        public List<string> Areas = new List<string>();
        public List<string> Skips = new List<string>();
        public bool All, Dungeons, Restart;
        public int Max = 20000;
        public int Depth = 12;

        static List<string> Alternatives(string word)
        {
            var list = new List<string>();
            foreach (string part in word.Split('|')) { string p = part.Trim(); if (p.Length > 0) list.Add(p); }
            return list;
        }

        /// <summary>Reads the filter words from <paramref name="w"/> starting at <paramref name="from"/>. <paramref name="tour"/>
        /// allows the scene-tour words. Null and an error text when a word is unknown or lacks its value.</summary>
        public static SceneFilter Parse(string[] w, int from, bool tour, out string error)
        {
            error = null;
            var f = new SceneFilter();
            int i = from;
            while (i < w.Length)
            {
                string key = w[i].ToLowerInvariant();
                if (key == "all") { f.All = true; i++; continue; }
                if (tour && key == "dungeons") { f.Dungeons = true; i++; continue; }
                if (tour && key == "restart") { f.Restart = true; i++; continue; }
                if (i + 1 >= w.Length) { error = "'" + w[i] + "' needs a value"; return null; }
                string value = w[i + 1];
                i += 2;
                switch (key)
                {
                    case "type": f.Types.AddRange(Alternatives(value)); break;
                    case "name": f.Names.AddRange(Alternatives(value)); break;
                    case "has": f.Has.AddRange(Alternatives(value)); break;
                    case "area": if (!tour) goto default; f.Areas.AddRange(Alternatives(value)); break;
                    case "skip": if (!tour) goto default; f.Skips.AddRange(Alternatives(value)); break;
                    case "max":
                        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out f.Max) || f.Max < 1 || f.Max > 1000000) { error = "max must be 1 to 1000000"; return null; }
                        break;
                    case "depth":
                        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out f.Depth) || f.Depth < 1 || f.Depth > 40) { error = "depth must be 1 to 40"; return null; }
                        break;
                    default:
                        error = "unknown filter word '" + w[i - 2] + "' (type, name, has, all, max, depth" + (tour ? ", area, skip, dungeons, restart" : "") + ")";
                        return null;
                }
            }
            return f;
        }

        /// <summary>The cheap part: the component's class (<paramref name="ns"/> its namespace, null for none;
        /// <paramref name="chain"/> its class name and then its base class names) and its object's path.</summary>
        public bool Matches(string ns, IList<string> chain, string path)
        {
            if (Types.Count > 0)
            {
                bool any = false;
                foreach (string t in Types)
                {
                    for (int k = 0; k < chain.Count && !any; k++)
                        if (string.Equals(chain[k], t, StringComparison.OrdinalIgnoreCase) || (k == 0 && Contains(chain[k], t))) any = true;
                    if (any) break;
                }
                if (!any) return false;
            }
            else if (!All && !Scenedump.DefaultKeep(ns, chain)) return false;
            if (Names.Count > 0)
            {
                bool any = false;
                foreach (string n in Names) if (Contains(path, n)) { any = true; break; }
                if (!any) return false;
            }
            return true;
        }

        /// <summary>The expensive part: the written line holds one of the "has" words (true when there are none).</summary>
        public bool TextMatches(string text)
        {
            if (Has.Count == 0) return true;
            foreach (string h in Has) if (Contains(text, h)) return true;
            return false;
        }

        /// <summary>scene-tour: whether an area (its blueprint name; <paramref name="dungeon"/> a BlueprintDungeonArea) is on the tour.</summary>
        public bool AreaWanted(string name, bool dungeon)
        {
            if (dungeon && !Dungeons) return false;
            foreach (string s in Skips) if (Contains(name, s)) return false;
            if (Areas.Count == 0) return !Scenedump.IsTestArea(name);
            foreach (string a in Areas) if (Contains(name, a)) return true;
            return false;
        }

        internal static bool Contains(string s, string part)
        {
            return s != null && s.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    public static class Scenedump
    {
        /// <summary>Namespaces of the game's own components that are drawing, sound, menus or tooling, not level logic.</summary>
        static readonly string[] SkippedNamespaces =
        {
            "Kingmaker.UI", "Kingmaker.Visual", "Kingmaker.Assets.UI", "Kingmaker.Assets.Visual", "Kingmaker.Assets.Console",
            "Kingmaker.Kingdom.UI", "Kingmaker.Test", "Kingmaker.QA", "Kingmaker.Console", "Kingmaker.Achievements",
            "Kingmaker.Localization", "Kingmaker.Stores", "Kingmaker.Cheats", "Kingmaker.UIConsole", "Kingmaker.UIDesignTool",
        };

        /// <summary>Kingmaker components that every unit or camera carries and that hold no level logic.</summary>
        static readonly string[] SkippedClasses =
        {
            "UnitMovementAgent", "UnitMovementAgentContinious", "EquipmentOffsets", "LocatorPositionTracker", "UnitDecoratorBehaviour",
            "CameraRig", "CameraZoom", "ListenerZoom", "GridGizmo", "EntityFader", "StopAnimationsOnDestroy", "PathVisualizer",
            "SeekerWithClearance", "LibraryReference", "ShaderVariantCollectionReference", "LocalizedUIText", "AutoDestroy",
            "ParticleSystemDestroyer", "MaterialsForFixup", "LightmapBakerSettings", "PrefabArtLinkValidator",
        };

        /// <summary>Base classes whose subclasses are always level logic, whatever their namespace.</summary>
        static readonly string[] LogicBases =
        {
            "EntityViewBase", "MapObjectComponent", "InteractionComponent", "InteractionRestriction", "GameBehaviourBase", "SpawnerInteraction",
        };

        /// <summary>Hand-written map scripts of 2.1.7b with no namespace (listed from Assembly-CSharp; the sound and debug
        /// classes with no namespace are left out).</summary>
        static readonly string[] GlobalScripts =
        {
            "BanditAmbush", "TestPlayerEmpowerTrigger", "TrollhoundVsWolves", "TVSW_SetFactions", "WolfTrigger", "WolfTriggerGreet",
            "CapitalDisappear_ScriptZone", "Trigger_LoserAmbush", "NobleFromRiverKingdomEvents", "SadistMageZones",
            "TrollLairLevel1HragulkaScriptZone", "Backdoor", "Entrance", "ImpactsOnSpawn", "LanternKingExpressionsRandom",
        };

        /// <summary>The default set when no "type" word is given: the game's own level logic. <paramref name="ns"/> is the
        /// class's namespace (null for none), <paramref name="chain"/> its class name and then its base class names.</summary>
        public static bool DefaultKeep(string ns, IList<string> chain)
        {
            if (chain == null || chain.Count == 0) return false;
            string name = chain[0];
            for (int k = 1; k < chain.Count; k++)
                foreach (string b in LogicBases) if (chain[k] == b) return Array.IndexOf(SkippedClasses, name) < 0;
            if (string.IsNullOrEmpty(ns)) return Array.IndexOf(GlobalScripts, name) >= 0;
            if (ns != "Kingmaker" && !ns.StartsWith("Kingmaker.", StringComparison.Ordinal)) return false;
            foreach (string s in SkippedNamespaces)
                if (ns == s || ns.StartsWith(s + ".", StringComparison.Ordinal)) return false;
            return Array.IndexOf(SkippedClasses, name) < 0;
        }

        /// <summary>An object's path in its scene from its own name and its parents' names, root first.</summary>
        public static string PathOf(IList<string> namesLeafFirst)
        {
            var sb = new StringBuilder();
            for (int i = namesLeafFirst.Count - 1; i >= 0; i--)
            {
                if (sb.Length > 0) sb.Append('/');
                sb.Append(namesLeafFirst[i]);
            }
            return sb.ToString();
        }

        /// <summary>One line of the tour's resume file: area guid, area name, status ("ok" or "fail: ..."), lines written, scene names.</summary>
        public static string TourLine(string guid, string name, string status, int lines, IList<string> scenes)
        {
            return Clean(guid) + "\t" + Clean(name) + "\t" + Clean(status) + "\t" + lines.ToString(CultureInfo.InvariantCulture) + "\t" + Clean(string.Join(",", ToArray(scenes)));
        }

        static string[] ToArray(IList<string> l)
        {
            if (l == null) return new string[0];
            var a = new string[l.Count];
            l.CopyTo(a, 0);
            return a;
        }

        static string Clean(string s) { return (s ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' '); }

        /// <summary>The status written to the resume file just before an area's load starts. A game that hangs on that
        /// load (seen on the PC: developer test areas never finish loading) or crashes leaves it as the area's last line,
        /// so the next start counts the area as failed and goes on instead of loading it again.</summary>
        public const string Loading = "loading";

        /// <summary>The area guids a resume file has finished (ok, failed, or a load that never finished), and the
        /// counts of each. The last line of an area wins.</summary>
        public static HashSet<string> TourDone(IEnumerable<string> lines, out int ok, out int failed)
        {
            ok = 0; failed = 0;
            var last = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (lines != null)
                foreach (string line in lines)
                {
                    if (string.IsNullOrEmpty(line) || line[0] == '#') continue;
                    string[] p = line.Split('\t');
                    if (p.Length < 3 || p[0].Length == 0) continue;
                    last[p[0]] = p[2];
                }
            foreach (string status in last.Values) if (status == "ok") ok++; else failed++;
            return new HashSet<string>(last.Keys, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>The areas a resume file left at "loading" (their load never finished): guid and name.</summary>
        public static List<KeyValuePair<string, string>> TourHung(IEnumerable<string> lines)
        {
            var last = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            var order = new List<string>();
            if (lines != null)
                foreach (string line in lines)
                {
                    if (string.IsNullOrEmpty(line) || line[0] == '#') continue;
                    string[] p = line.Split('\t');
                    if (p.Length < 3 || p[0].Length == 0) continue;
                    if (!last.ContainsKey(p[0])) order.Add(p[0]);
                    last[p[0]] = p;
                }
            var hung = new List<KeyValuePair<string, string>>();
            foreach (string g in order) if (last[g][2] == Loading) hung.Add(new KeyValuePair<string, string>(g, last[g][1]));
            return hung;
        }

        /// <summary>Developer test areas, left off the tour unless named with "area" (two of them never finish loading).</summary>
        public static bool IsTestArea(string name)
        {
            if (name == null) return false;
            return name.IndexOf("Test", StringComparison.Ordinal) >= 0 || name == "Area 52" || name == "Area512" || name.EndsWith("_ToRemove", StringComparison.Ordinal);
        }

        /// <summary>The next area of the tour: the first of <paramref name="names"/> (sorted by name, then guid) whose guid is
        /// not done; -1 when all are. <paramref name="guids"/> and <paramref name="names"/> are parallel.</summary>
        public static int NextArea(IList<string> guids, IList<string> names, HashSet<string> done)
        {
            int best = -1;
            for (int i = 0; i < guids.Count; i++)
            {
                if (done.Contains(guids[i])) continue;
                if (best < 0) { best = i; continue; }
                int c = string.CompareOrdinal(names[i], names[best]);
                if (c < 0 || (c == 0 && string.CompareOrdinal(guids[i], guids[best]) < 0)) best = i;
            }
            return best;
        }

        /// <summary>The tour's resume file beside its output: "areas.jsonl" -> "areas.tour.tsv".</summary>
        public static string ResumeName(string file)
        {
            int dot = file.LastIndexOf('.');
            return (dot > 0 ? file.Substring(0, dot) : file) + ".tour.tsv";
        }

        /// <summary>A position as a JSON array, two decimals, invariant culture.</summary>
        public static string Position(float x, float y, float z)
        {
            return "[" + Num(x) + "," + Num(y) + "," + Num(z) + "]";
        }

        static string Num(float f)
        {
            if (float.IsNaN(f) || float.IsInfinity(f)) return "null";
            return Math.Round(f, 2).ToString("0.##", CultureInfo.InvariantCulture);
        }
    }
}
