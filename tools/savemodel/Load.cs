// Thread "game code in the cloud": loads a save's player.json and party.json with the game's own types and save
// reader, under plain Mono, using the dlls tools/savemodel/Prep.cs made. Blueprints are empty stand-ins of the right
// type (from blueprint-names.tsv), so anything that reads a blueprint's content sees defaults.
//   mono load.exe <blueprint-names.tsv> <unzipped save folder> [more folders...]
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem;
using Newtonsoft.Json;

static class Standins
{
    static readonly Dictionary<string, string> TypeOf = new Dictionary<string, string>(StringComparer.Ordinal);
    static readonly Dictionary<string, Type> Types = new Dictionary<string, Type>(StringComparer.Ordinal);
    static readonly Dictionary<string, BlueprintScriptableObject> Made = new Dictionary<string, BlueprintScriptableObject>(StringComparer.Ordinal);
    public static readonly Dictionary<string, int> Unknown = new Dictionary<string, int>(StringComparer.Ordinal);
    public static int Count { get { return Made.Count; } }
    static FieldInfo _guid, _ptr;

    public static void Init(string tsv)
    {
        foreach (string line in File.ReadLines(tsv))
        {
            string[] p = line.Split('\t');
            if (p.Length >= 2) TypeOf[p[0]] = p[1];
        }
        foreach (Type t in typeof(BlueprintScriptableObject).Assembly.GetTypes())
            if (typeof(BlueprintScriptableObject).IsAssignableFrom(t) && !t.IsAbstract && !Types.ContainsKey(t.Name)) Types[t.Name] = t;
        _guid = typeof(BlueprintScriptableObject).GetField("m_AssetGuid", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        _ptr = typeof(UnityEngine.Object).GetField("m_CachedPtr", BindingFlags.Instance | BindingFlags.NonPublic);
        ResourcesLibrary.__Hook = Get;
    }

    static Type Concrete(Type want)
    {
        if (want == null || !typeof(BlueprintScriptableObject).IsAssignableFrom(want)) return null;
        if (!want.IsAbstract && !want.ContainsGenericParameters) return want;
        return Types.Values.Where(want.IsAssignableFrom).OrderBy(t => t.Name).FirstOrDefault();
    }

    static BlueprintScriptableObject Get(string guid, Type want)
    {
        if (string.IsNullOrEmpty(guid)) return null;
        BlueprintScriptableObject bp;
        if (Made.TryGetValue(guid, out bp)) return bp;
        string name; Type t = null;
        if (TypeOf.TryGetValue(guid, out name)) Types.TryGetValue(name, out t);
        if (t == null)
        {
            t = Concrete(want);
            string key = (name ?? "?") + " as " + (want != null ? want.Name : "?");
            int n; Unknown.TryGetValue(key, out n); Unknown[key] = n + 1;
            if (t == null) return null;
        }
        bp = (BlueprintScriptableObject)FormatterServices.GetUninitializedObject(t);
        _guid.SetValue(bp, guid);
        _ptr.SetValue(bp, new IntPtr(1));
        Made[guid] = bp;
        return bp;
    }
}

static class Load
{
    public static JsonSerializer Serializer()
    {
        return JsonSerializer.Create(Kingmaker.EntitySystem.Persistence.JsonUtility.DefaultJsonSettings.DefaultSettings);
    }

    public static T Read<T>(string file)
    {
        using (var reader = new JsonTextReader(new StreamReader(file)))
            return Serializer().Deserialize<T>(reader);
    }

    static int Main(string[] a)
    {
        var sw = Stopwatch.StartNew();
        Standins.Init(a[0]);
        Console.WriteLine("names: " + sw.ElapsedMilliseconds + " ms");
        int bad = 0;
        foreach (string dir in a.Skip(1))
        {
            var parts = new List<string> { "player", "party" };
            if (Environment.GetEnvironmentVariable("SM_AREAS") == "1")
                parts.AddRange(Directory.GetFiles(dir, "*.json").Select(Path.GetFileNameWithoutExtension)
                    .Where(x => x.Length >= 32 && x.Substring(0, 32).All(Uri.IsHexDigit)).OrderBy(x => x));
            foreach (string part in parts)
            {
                sw.Restart();
                try
                {
                    string file = Path.Combine(dir, part + ".json");
                    object o = part == "player" ? (object)Read<Player>(file)
                        : part.Length == 32 ? Read<AreaPersistentState>(file) : (object)Read<SceneEntitiesState>(file);
                    long ms = sw.ElapsedMilliseconds;
                    Console.WriteLine(dir + " " + part + ": loaded " + (o == null ? "null" : o.GetType().Name) + " in " + ms + " ms, stand-ins " + Standins.Count);
                    // Round trip: the game's serializer writes the loaded objects again; compared with the file after the
                    // mod's own normalization (src/StateHash.cs), so only real differences show.
                    sw.Restart();
                    var w = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
                    Serializer().Serialize(w, o);
                    var rules = KingmakerCoop.StateHashRules.Default();
                    string again = KingmakerCoop.StateHash.NormalizeText(w.ToString(), rules);
                    string orig = KingmakerCoop.StateHash.NormalizeText(File.ReadAllText(Path.Combine(dir, part + ".json")), rules);
                    var diff = KingmakerCoop.StateHash.DiffText(orig, again, int.Parse(Environment.GetEnvironmentVariable("SM_DIFF") ?? "12"));
                    Console.WriteLine("  round trip (" + sw.ElapsedMilliseconds + " ms): " + (diff.Count == 0 ? "same after normalization" : diff.Count + "+ differences") + ", " + orig.Length / 1024 + " KB normalized");
                    foreach (string d in diff) Console.WriteLine("    " + d);
                }
                catch (Exception ex)
                {
                    bad++;
                    Console.WriteLine(dir + " " + part + ": FAILED after " + sw.ElapsedMilliseconds + " ms: " + ex.GetType().Name + ": " + ex.Message);
                    Console.WriteLine(string.Join("\n", ex.ToString().Split('\n').Take(25)));
                }
            }
        }
        foreach (var kv in Standins.Unknown.OrderByDescending(x => x.Value).Take(30)) Console.WriteLine("not in names: " + kv.Key + " x" + kv.Value);
        return bad == 0 ? 0 : 1;
    }
}
