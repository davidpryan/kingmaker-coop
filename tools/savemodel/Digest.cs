// Thread "savemodel": runs the mod's own state-hash code (GameBridge.ShItems, ShQuick, ShCanonical in
// src/Game/GameBridge.StateHash.cs, called by reflection on the built KingmakerCoop.dll) on saves loaded by Load.cs,
// and compares two of them the way the host and a joined copy compare their sums in a game.
//   mono digest.exe <blueprint-names.tsv> <save folder A> [<save folder B>]
// A folder is an unzipped .zks or a "state-dump" folder (logs/state/<tag>-<role>-<pid>/: area.txt names the area,
// aliases.txt maps a joined copy's own unit ids to the host's). With one folder: the same save twice (determinism).
// With two: A is the host's side. Exit 0 in step, 1 when a section differs, 2 on an error.
// SM_DUMP=<folder>: each item's normalized (and raw) JSON is written there. SM_LINES=<n>: difference lines per item (8).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using Kingmaker;
using Kingmaker.EntitySystem;
using KingmakerCoop;

static class Digest
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly string[] Sections = { "player", "party", "area" };

    sealed class Side
    {
        public string Name;
        public readonly Dictionary<string, Dictionary<string, string>> Sums = new Dictionary<string, Dictionary<string, string>>();
        public readonly Dictionary<string, string> Canonical = new Dictionary<string, string>(StringComparer.Ordinal);   // "section/key" -> text
    }

    static void Set(object o, string name, object value)
    {
        for (Type t = o.GetType(); t != null; t = t.BaseType)
        {
            FieldInfo f = t.GetField(name, Any);
            if (f != null) { f.SetValue(o, value); return; }
            PropertyInfo p = t.GetProperty(name, Any);
            if (p != null && p.GetSetMethod(true) != null) { p.SetValue(o, value, null); return; }
            f = t.GetField("<" + name + ">k__BackingField", Any);
            if (f != null) { f.SetValue(o, value); return; }
        }
        throw new Exception("no field " + name + " on " + o.GetType());
    }

    /// <summary>A GameBridge with no game behind it: its collections made, nothing else (the state-hash part needs no more).</summary>
    static GameBridge Bridge()
    {
        object gb = FormatterServices.GetUninitializedObject(typeof(GameBridge));
        foreach (FieldInfo f in typeof(GameBridge).GetFields(Any).Where(f => !f.IsStatic && f.GetValue(gb) == null && !f.FieldType.IsAbstract))
            try { if (f.FieldType.GetConstructor(Type.EmptyTypes) != null && f.FieldType.Namespace != null && f.FieldType.Namespace.StartsWith("System.Collections")) f.SetValue(gb, Activator.CreateInstance(f.FieldType)); }
            catch { }
        return (GameBridge)gb;
    }

    /// <summary>Loads one save folder as the game would and makes it Game.Instance's state.</summary>
    static void Mount(string dir, GameBridge gb, StateHashRules rules)
    {
        Player player = Load.Read<Player>(Path.Combine(dir, "player.json"));
        SceneEntitiesState party = Load.Read<SceneEntitiesState>(Path.Combine(dir, "party.json"));
        Set(player, "CrossSceneState", party);
        // As Player.PostLoad does (IL): the party inventory is the main character's.
        var main = party.AllEntityData.OfType<Kingmaker.EntitySystem.Entities.UnitEntityData>().FirstOrDefault(u => u.UniqueId == player.MainCharacter.UniqueId);
        if (main != null) Set(player, "Inventory", main.Inventory);
        var game = (Game)FormatterServices.GetUninitializedObject(typeof(Game));
        var state = (PersistentState)FormatterServices.GetUninitializedObject(typeof(PersistentState));
        Set(state, "PlayerState", player);
        Set(game, "State", state);
        // The current area as the game loads it: its state, then each of its scene files (SetDeserializedSceneState).
        string areaGuid = File.Exists(Path.Combine(dir, "area.txt")) ? File.ReadAllText(Path.Combine(dir, "area.txt")).Trim() : null;
        if (string.IsNullOrEmpty(areaGuid))
        {
            var saved = (Kingmaker.Blueprints.BlueprintScriptableObject)typeof(Player).GetField("SavedInArea", Any).GetValue(player);
            areaGuid = saved != null ? saved.AssetGuid : null;
        }
        if (!string.IsNullOrEmpty(areaGuid) && File.Exists(Path.Combine(dir, areaGuid + ".json")))
        {
            var area = Load.Read<AreaPersistentState>(Path.Combine(dir, areaGuid + ".json"));
            foreach (string f in Directory.GetFiles(dir, areaGuid + "?*.json").OrderBy(x => x, StringComparer.Ordinal))
                typeof(AreaPersistentState).GetMethod("SetDeserializedSceneState", Any).Invoke(area, new object[] { Load.Read<SceneEntitiesState>(f) });
            Set(state, "LoadedAreaState", area);
        }
        Game.__Stand = game;
        // A joined copy's own unit ids -> the host's (the copy's alias table at the dump), as ShRules does in a game.
        var aliases = (Dictionary<string, string>)typeof(GameBridge).GetField("_aliasToHost", Any).GetValue(gb);
        aliases.Clear();
        string aliasFile = Path.Combine(dir, "aliases.txt");
        if (File.Exists(aliasFile))
            foreach (string line in File.ReadAllLines(aliasFile))
            {
                int eq = line.IndexOf('=');
                if (eq > 0 && line.Substring(0, eq) != line.Substring(eq + 1)) { aliases[line.Substring(0, eq)] = line.Substring(eq + 1); rules.IdMap[line.Substring(0, eq)] = line.Substring(eq + 1); }
            }
    }

    static Side Sums(string dir, GameBridge gb)
    {
        var sw = Stopwatch.StartNew();
        var rules = StateHashRules.Default();
        Mount(dir, gb, rules);
        var side = new Side { Name = Path.GetFileName(dir.TrimEnd('/')) };
        Console.WriteLine(side.Name + ": loaded in " + sw.ElapsedMilliseconds + " ms");
        MethodInfo items = typeof(GameBridge).GetMethod("ShItems", Any);
        MethodInfo quick = typeof(GameBridge).GetMethod("ShQuick", Any);
        MethodInfo canon = typeof(GameBridge).GetMethod("ShCanonical", Any);
        string dump = Environment.GetEnvironmentVariable("SM_DUMP");
        foreach (string section in Sections)
        {
            sw.Restart();
            var quickSums = new Dictionary<string, string>(StringComparer.Ordinal);
            var deepSums = new Dictionary<string, string>(StringComparer.Ordinal);
            int n = 0, failed = 0; long chars = 0; string firstFail = null;
            foreach (object item in (System.Collections.IEnumerable)items.Invoke(gb, new object[] { section }))
            {
                n++;
                string key = (string)item.GetType().GetField("Key").GetValue(item);
                // Quick sums read blueprint content in places (items' charges); the stand-ins are empty, so a few fail here.
                try { quickSums[key] = (string)quick.Invoke(gb, new[] { item }); }
                catch (Exception ex) { failed++; if (firstFail == null) firstFail = key + " quick: " + ex.GetBaseException().Message; }
                try
                {
                    var c = (string)canon.Invoke(gb, new[] { item, rules, null });
                    if (c == null) { failed++; continue; }
                    deepSums[key] = StateHash.Hash(c); side.Canonical[section + "/" + key] = c; chars += c.Length;
                    if (dump != null)
                    {
                        Directory.CreateDirectory(dump);
                        string stem = Path.Combine(dump, side.Name + "." + section + "." + key);
                        File.WriteAllText(stem + ".json", c);
                        File.WriteAllText(stem + ".raw.json", (string)typeof(GameBridge).GetMethod("ShSerialize", Any).Invoke(null, new[] { item.GetType().GetField("Obj").GetValue(item), item.GetType().GetField("Ext").GetValue(item) }));
                    }
                }
                catch (Exception ex) { failed++; if (firstFail == null) firstFail = key + " deep: " + ex.GetBaseException().Message; }
            }
            side.Sums[section + ".quick"] = quickSums; side.Sums[section + ".deep"] = deepSums;
            Console.WriteLine("  " + section + ": " + n + " items, " + (chars / 1024) + " KB normalized JSON, " + sw.ElapsedMilliseconds + " ms"
                + (failed > 0 ? ", " + failed + " not readable here (first: " + firstFail + ")" : ""));
        }
        return side;
    }

    static int Main(string[] a)
    {
        if (a.Length < 2) { Console.Error.WriteLine("usage: digest.exe <blueprint-names.tsv> <save folder A> [<save folder B>]"); return 2; }
        Standins.Init(a[0]);
        GameBridge gb = Bridge();
        Side host = Sums(a[1], gb);
        Side here = Sums(a.Length > 2 ? a[2] : a[1], gb);
        if (a.Length < 3) Console.WriteLine("same save twice (must be in step):");
        else Console.WriteLine(host.Name + " (host side) against " + here.Name + ":");
        int lines = int.Parse(Environment.GetEnvironmentVariable("SM_LINES") ?? "8");
        bool inStep = true;
        foreach (string key in host.Sums.Keys)
        {
            StateHashComparison cmp = StateHash.Compare(host.Sums[key], here.Sums[key]);
            Console.WriteLine("  " + key + ": " + cmp.Summary(5));
            inStep &= cmp.InStep;
            if (!key.EndsWith(".deep")) continue;
            string section = key.Substring(0, key.Length - 5);
            foreach (string item in cmp.Differ.Take(5))
            {
                Console.WriteLine("    " + section + "/" + item + ":");
                foreach (string d in StateHash.DiffText(host.Canonical[section + "/" + item], here.Canonical[section + "/" + item], lines)) Console.WriteLine("      " + d);
            }
        }
        return inStep ? 0 : 1;
    }
}
