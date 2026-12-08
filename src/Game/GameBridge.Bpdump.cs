#if !COOP_STUBS
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Kingmaker.Blueprints;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "bpdump" part. Test bot only; nothing here runs for players, and nothing here writes
    // outside the mod's own folder.
    //
    // The game's blueprints (units, areas, flags, quests, cutscenes, ...) are Unity ScriptableObjects in its asset bundles
    // and resources. Reading them outside the game needs the type trees of Unity 2018.4, which the files do not carry
    // (tools/game-data-scan/unityscan.py reads only the object tables). So this action asks the game's own loader and
    // walks each blueprint with reflection:
    //
    //   bp-dump <file> [guid A|B] [type T|U] [name N] [has X] [max n] [depth n]    (any copy; no game needed, only the menu)
    //     writes <mod folder>/bpdump/<file> (one JSON object per line) and answers with the count and the path. The
    //     filter words and their meaning are in src/Bpdump.cs. A line is
    //       {"guid":..,"type":..,"bases":[..],"name":..,"components":[..],"fields":{..}}
    //     where a part of the blueprint (a component, an action, a condition) is inline as {"$type":..,...}, a reference
    //     to another blueprint is {"$ref":guid,"$type":..,"$name":..}, a Unity asset (sprite, prefab, ...) is
    //     {"$asset":name,"$type":..}, and a localized string is {"$text":..,"$key":..}.
    //   bp-types [file]    one line per blueprint class: count (written as bpdump/<file>, default types.tsv)
    //
    // Game members used (2.1.7b; none of this has run in the game): ResourcesLibrary.GetBlueprints<T>() and
    // TryGetBlueprint<T>(guid) (both used by the other bot parts), BlueprintScriptableObject.AssetGuid and .name,
    // ComponentsArray (found by reflection: property or field, a missing one only drops the "components" entry).
    // Reflection reads every public instance field and every [SerializeField] one, base classes included.
    public partial class GameBridge
    {
#if !COOP_STUBS
        const int BpdumpNodeLimit = 40000;
        const int BpdumpListLimit = 400;

        /// <summary>Bot action of this part; null when the words are not it.</summary>
        string BpdumpAction(string[] w)
        {
            if (w[0] != "bp-dump" && w[0] != "bp-types") return null;
            try
            {
                string mod = LeaveModFolder ?? (LogFolder != null ? Path.GetDirectoryName(LogFolder.TrimEnd('/', '\\')) : null);
                if (string.IsNullOrEmpty(mod)) return "fail: the mod folder is not known yet";
                string folder = Path.Combine(mod, "bpdump");
                Directory.CreateDirectory(folder);
                if (w[0] == "bp-types") return BpdumpTypes(folder, w.Length > 1 ? w[1] : "types.tsv");
                if (w.Length < 2) return "fail: bp-dump <file> [guid A|B] [type T|U] [name N] [has X] [max n] [depth n]";
                string file = Bpdump.SafeFileName(w[1]);
                if (file.Length == 0) return "fail: bp-dump needs a file name (letters, digits, - _ .)";
                string error;
                BpFilter filter = BpFilter.Parse(w, 2, out error);
                if (filter == null) return "fail: " + error;
                return BpdumpRun(Path.Combine(folder, file), filter);
            }
            catch (Exception ex) { return "fail: " + w[0] + ": " + ex.GetType().Name + ": " + ex.Message; }
        }

        string BpdumpTypes(string folder, string name)
        {
            string file = Bpdump.SafeFileName(name);
            if (file.Length == 0) file = "types.tsv";
            var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
            int total = 0;
            foreach (BlueprintScriptableObject bp in ResourcesLibrary.GetBlueprints<BlueprintScriptableObject>())
            {
                if (bp == null) continue;
                string t = bp.GetType().Name;
                int n; counts.TryGetValue(t, out n); counts[t] = n + 1; total++;
            }
            string path = Path.Combine(folder, file);
            File.WriteAllLines(path, counts.Select(c => c.Key + "\t" + c.Value).ToArray());
            Log("Co-op: test bot: bp-types wrote " + counts.Count + " classes, " + total + " blueprints to " + path);
            return "ok: " + total + " blueprints in " + counts.Count + " classes written to bpdump/" + file;
        }

        string BpdumpRun(string path, BpFilter filter)
        {
            int written = 0, seen = 0, truncated = 0;
            var chainCache = new Dictionary<Type, List<string>>();
            using (var writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                Action<BlueprintScriptableObject> consider = bp =>
                {
                    if (bp == null) return;
                    seen++;
                    Type type = bp.GetType();
                    List<string> chain;
                    if (!chainCache.TryGetValue(type, out chain)) chainCache[type] = chain = BpdumpChain(type);
                    if (!filter.Matches(bp.AssetGuid, chain, bp.name)) return;
                    var node = new BpdumpWalker { Limit = filter.Depth };
                    string text = node.Blueprint(bp, chain);
                    if (!filter.TextMatches(text)) return;
                    if (node.Truncated) truncated++;
                    writer.WriteLine(text);
                    written++;
                };
                if (filter.ByGuidOnly)
                {
                    foreach (string g in filter.Guids) { seen++; consider(ResourcesLibrary.TryGetBlueprint<BlueprintScriptableObject>(g)); if (written >= filter.Max) break; }
                }
                else
                {
                    foreach (BlueprintScriptableObject bp in ResourcesLibrary.GetBlueprints<BlueprintScriptableObject>())
                    {
                        consider(bp);
                        if (written >= filter.Max) break;
                    }
                }
            }
            Log("Co-op: test bot: bp-dump wrote " + written + " of " + seen + " blueprints to " + path);
            return "ok: " + written + " blueprint(s) of " + seen + " looked at, written to " + path + (truncated > 0 ? "; " + truncated + " cut short by depth or size (raise depth)" : "") + (written >= filter.Max ? "; stopped at max " + filter.Max : "");
        }

        static List<string> BpdumpChain(Type type)
        {
            var chain = new List<string>();
            for (Type t = type; t != null && t != typeof(object); t = t.BaseType) chain.Add(t.Name);
            return chain;
        }

        /// <summary>Walks one blueprint into JSON text. One instance per blueprint.</summary>
        internal sealed class BpdumpWalker
        {
            public int Limit = 14;
            public bool Truncated;
            int _nodes;
            readonly List<object> _path = new List<object>();
            StringBuilder _sb;

            public string Blueprint(BlueprintScriptableObject bp, List<string> chain)
            {
                _sb = new StringBuilder(2048);
                _sb.Append("{\"guid\":").Append(Bpdump.Quote(bp.AssetGuid));
                _sb.Append(",\"type\":").Append(Bpdump.Quote(chain[0]));
                _sb.Append(",\"bases\":[");
                for (int i = 1; i < chain.Count; i++) { if (i > 1) _sb.Append(','); _sb.Append(Bpdump.Quote(chain[i])); }
                _sb.Append("],\"name\":").Append(Bpdump.Quote(bp.name));
                _path.Add(bp);
                object comps = Member(bp, "ComponentsArray");
                bool haveComps = comps != null;
                if (haveComps) { _sb.Append(",\"components\":"); Value(comps, 1); }
                _sb.Append(",\"fields\":");
                Fields(bp, 1, haveComps ? "Components" : null);
                _path.Clear();
                if (Truncated) _sb.Append(",\"truncated\":true");
                return _sb.Append('}').ToString();
            }

            /// <summary>One component of a level scene (GameBridge.Scenedump.cs): <paramref name="head"/> is the line's
            /// first members, already JSON ("\"area\":..,\"path\":.."), then "fields".</summary>
            public string SceneComponent(string head, UnityEngine.Component c)
            {
                _sb = new StringBuilder(1024);
                _sb.Append('{').Append(head).Append(",\"fields\":");
                _path.Add(c);
                Fields(c, 1, null);
                _path.Clear();
                if (Truncated) _sb.Append(",\"truncated\":true");
                return _sb.Append('}').ToString();
            }

            /// <summary>An object's path in its scene, root first ("Root/Triggers/Zone_01").</summary>
            public static string ScenePath(UnityEngine.Transform t)
            {
                var names = new List<string>();
                for (; t != null; t = t.parent) names.Add(t.name);
                return Scenedump.PathOf(names);
            }

            static object Member(object o, string name)
            {
                try
                {
                    const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy;
                    PropertyInfo p = o.GetType().GetProperty(name, f);
                    if (p != null && p.GetIndexParameters().Length == 0) return p.GetValue(o, null);
                    FieldInfo fi = o.GetType().GetField(name, f);
                    if (fi != null) return fi.GetValue(o);
                }
                catch (Exception) { }
                return null;
            }

            static bool IsUnityObject(Type t) { return typeof(UnityEngine.Object).IsAssignableFrom(t); }

            static bool Skipped(Type t)
            {
                return typeof(Delegate).IsAssignableFrom(t) || typeof(Type).IsAssignableFrom(t) || typeof(MemberInfo).IsAssignableFrom(t)
                    || t == typeof(IntPtr) || t == typeof(UIntPtr);
            }

            void Fields(object o, int depth, string skipName, string tag = null, string tagName = null)
            {
                _sb.Append('{');
                bool first = true;
                if (tag != null)
                {
                    _sb.Append("\"$type\":").Append(Bpdump.Quote(tag));
                    if (!string.IsNullOrEmpty(tagName)) _sb.Append(",\"$name\":").Append(Bpdump.Quote(tagName));
                    first = false;
                }
                var types = new List<Type>();
                for (Type t = o.GetType(); t != null && t != typeof(object) && t != typeof(UnityEngine.Object) && t != typeof(UnityEngine.ScriptableObject) && t != typeof(ValueType)
                    && t != typeof(UnityEngine.MonoBehaviour) && t != typeof(UnityEngine.Behaviour) && t != typeof(UnityEngine.Component); t = t.BaseType) types.Add(t);
                types.Reverse();
                foreach (Type t in types)
                {
                    foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        if (f.IsStatic || f.IsNotSerialized || f.Name == skipName || f.Name == "hideFlags" || Skipped(f.FieldType)) continue;
                        if (!f.IsPublic && !f.GetCustomAttributes(typeof(UnityEngine.SerializeField), true).Any()) continue;
                        if (f.Name.IndexOf('<') >= 0) continue;
                        object v;
                        try { v = f.GetValue(o); } catch (Exception) { continue; }
                        if (!first) _sb.Append(',');
                        first = false;
                        _sb.Append(Bpdump.Quote(f.Name)).Append(':');
                        Value(v, depth);
                    }
                }
                _sb.Append('}');
            }

            void Value(object v, int depth)
            {
                if (v == null) { _sb.Append("null"); return; }
                Type type = v.GetType();
                if (v is string) { _sb.Append(Bpdump.Quote((string)v)); return; }
                if (v is bool) { _sb.Append((bool)v ? "true" : "false"); return; }
                if (type.IsEnum) { _sb.Append(Bpdump.Quote(v.ToString())); return; }
                if (type.IsPrimitive)
                {
                    if (v is char) _sb.Append(Bpdump.Quote(v.ToString()));
                    else if (v is float || v is double) _sb.Append(Bpdump.Number(Convert.ToDouble(v, CultureInfo.InvariantCulture)));
                    else _sb.Append(Convert.ToString(v, CultureInfo.InvariantCulture));
                    return;
                }
                if (v is decimal) { _sb.Append(Convert.ToString(v, CultureInfo.InvariantCulture)); return; }
                if (Skipped(type)) { _sb.Append("null"); return; }
                if (++_nodes > BpdumpNodeLimit) { Truncated = true; _sb.Append("\"...size limit\""); return; }

                var unity = v as UnityEngine.Object;
                if (!ReferenceEquals(unity, null))
                {
                    if (unity == null) { _sb.Append("{\"$missing\":").Append(Bpdump.Quote(type.Name)).Append('}'); return; }   // destroyed
                    var other = v as BlueprintScriptableObject;
                    if (other != null)
                    {
                        Ref(other);
                        return;
                    }
                    // An object placed in a loaded scene (not a prefab asset): its path there, for the scene reader.
                    UnityEngine.GameObject go = v as UnityEngine.GameObject;
                    if (go == null && v is UnityEngine.Component) go = ((UnityEngine.Component)v).gameObject;
                    if (go != null && go.scene.IsValid())
                    {
                        _sb.Append("{\"$obj\":").Append(Bpdump.Quote(ScenePath(go.transform))).Append(",\"$scene\":").Append(Bpdump.Quote(go.scene.name)).Append(",\"$type\":").Append(Bpdump.Quote(type.Name)).Append('}');
                        return;
                    }
                    if (!(v is UnityEngine.ScriptableObject))
                    {
                        _sb.Append("{\"$asset\":").Append(Bpdump.Quote(unity.name)).Append(",\"$type\":").Append(Bpdump.Quote(type.Name)).Append('}');
                        return;
                    }
                    if (_path.Any(p => ReferenceEquals(p, v))) { _sb.Append("{\"$cycle\":").Append(Bpdump.Quote(type.Name)).Append('}'); return; }
                    if (depth > Limit) { Truncated = true; _sb.Append("{\"$cut\":").Append(Bpdump.Quote(type.Name)).Append('}'); return; }
                    _path.Add(v);
                    Fields(v, depth + 1, null, type.Name, unity.name);
                    _path.RemoveAt(_path.Count - 1);
                    return;
                }
                if (type.Name == "LocalizedString")
                {
                    object key = Member(v, "Key");
                    string text = null;
                    try { text = v.ToString(); } catch (Exception) { }
                    _sb.Append("{\"$text\":").Append(Bpdump.Quote(text)).Append(",\"$key\":").Append(Bpdump.Quote(key as string)).Append('}');
                    return;
                }
                var dict = v as IDictionary;
                if (dict != null)
                {
                    _sb.Append('[');
                    int n = 0;
                    foreach (DictionaryEntry e in dict)
                    {
                        if (n++ >= BpdumpListLimit) { Truncated = true; break; }
                        if (n > 1) _sb.Append(',');
                        _sb.Append("{\"key\":"); Value(e.Key, depth + 1); _sb.Append(",\"value\":"); Value(e.Value, depth + 1); _sb.Append('}');
                    }
                    _sb.Append(']');
                    return;
                }
                var list = v as IEnumerable;
                if (list != null)
                {
                    _sb.Append('[');
                    int n = 0;
                    foreach (object item in list)
                    {
                        if (n++ >= BpdumpListLimit) { Truncated = true; break; }
                        if (n > 1) _sb.Append(',');
                        Value(item, depth + 1);
                    }
                    _sb.Append(']');
                    return;
                }
                if (depth > Limit) { Truncated = true; _sb.Append("{\"$cut\":").Append(Bpdump.Quote(type.Name)).Append('}'); return; }
                if (type.IsClass && _path.Any(p => ReferenceEquals(p, v))) { _sb.Append("{\"$cycle\":").Append(Bpdump.Quote(type.Name)).Append('}'); return; }
                if (type.IsClass) _path.Add(v);
                Fields(v, depth + 1, null, type.IsClass ? type.Name : null, null);
                if (type.IsClass) _path.RemoveAt(_path.Count - 1);
            }

            void Ref(BlueprintScriptableObject bp)
            {
                _sb.Append("{\"$ref\":").Append(Bpdump.Quote(bp.AssetGuid)).Append(",\"$type\":").Append(Bpdump.Quote(bp.GetType().Name)).Append(",\"$name\":").Append(Bpdump.Quote(bp.name)).Append('}');
            }
        }
#endif
    }
}
