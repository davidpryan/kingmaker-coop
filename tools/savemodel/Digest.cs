// Thread "game code in the cloud": runs the mod's own state-hash code (GameBridge.ShItems, ShQuick, ShCanonical in
// src/Game/GameBridge.StateHash.cs, called by reflection on the built KingmakerCoop.dll) on saves loaded by Load.cs,
// and compares two saves the way the host and a joined copy compare their sums in a game.
//   mono digest.exe <blueprint-names.tsv> <save folder A> [<save folder B>]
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

    static void Set(object o, string name, object value)
    {
        Type t = o.GetType();
        for (; t != null; t = t.BaseType)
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

    static object Bridge()
    {
        try { return Activator.CreateInstance(typeof(GameBridge), true); }
        catch (Exception ex)
        {
            Console.WriteLine("GameBridge constructor failed (" + ex.GetBaseException().Message + "); using an uninitialized one");
            object gb = FormatterServices.GetUninitializedObject(typeof(GameBridge));
            // readonly collections the state-hash part reads
            foreach (FieldInfo f in typeof(GameBridge).GetFields(Any).Where(f => !f.IsStatic && f.GetValue(gb) == null && !f.FieldType.IsAbstract))
                try { if (f.FieldType.GetConstructor(Type.EmptyTypes) != null && f.FieldType.Namespace != null && f.FieldType.Namespace.StartsWith("System.Collections")) f.SetValue(gb, Activator.CreateInstance(f.FieldType)); }
                catch { }
            return gb;
        }
    }

    /// <summary>One save: section -> item key -> (quick sum, deep hash).</summary>
    static Dictionary<string, Dictionary<string, string>> Sums(string dir, object gb, bool deep)
    {
        var sw = Stopwatch.StartNew();
        Player player = Load.Read<Player>(Path.Combine(dir, "player.json"));
        SceneEntitiesState party = Load.Read<SceneEntitiesState>(Path.Combine(dir, "party.json"));
        Set(player, "CrossSceneState", party);
        var game = (Game)FormatterServices.GetUninitializedObject(typeof(Game));
        var state = (PersistentState)FormatterServices.GetUninitializedObject(typeof(PersistentState));
        Set(state, "PlayerState", player);
        Set(game, "State", state);
        Game.__Stand = game;
        Console.WriteLine(Path.GetFileName(dir) + ": loaded in " + sw.ElapsedMilliseconds + " ms");

        MethodInfo items = typeof(GameBridge).GetMethod("ShItems", Any);
        MethodInfo quick = typeof(GameBridge).GetMethod("ShQuick", Any);
        MethodInfo canon = typeof(GameBridge).GetMethod("ShCanonical", Any);
        var rules = StateHashRules.Default();
        var all = new Dictionary<string, Dictionary<string, string>>();
        foreach (string section in new[] { "player", "party" })
        {
            sw.Restart();
            var list = (System.Collections.IEnumerable)items.Invoke(gb, new object[] { section });
            var quickSums = new Dictionary<string, string>(StringComparer.Ordinal);
            var deepSums = new Dictionary<string, string>(StringComparer.Ordinal);
            int n = 0, failed = 0; string firstFail = null;
            foreach (object item in list)
            {
                n++;
                string key = (string)item.GetType().GetField("Key").GetValue(item);
                try { quickSums[key] = (string)quick.Invoke(gb, new[] { item }); }
                catch (Exception ex) { failed++; if (firstFail == null) firstFail = key + " quick: " + ex.GetBaseException().Message; }
                if (!deep) continue;
                try { var c = (string)canon.Invoke(gb, new[] { item, rules, null }); if (c != null) deepSums[key] = StateHash.Hash(c); else failed++;
                    if (c != null && Environment.GetEnvironmentVariable("SM_DUMP") != null) { Directory.CreateDirectory(Environment.GetEnvironmentVariable("SM_DUMP")); File.WriteAllText(Path.Combine(Environment.GetEnvironmentVariable("SM_DUMP"), Path.GetFileName(dir) + "." + section + "." + key + ".json"), c); } }
                catch (Exception ex) { failed++; if (firstFail == null) firstFail = key + " deep: " + ex.GetBaseException().Message; }
            }
            all[section + ".quick"] = quickSums; all[section + ".deep"] = deepSums;
            Console.WriteLine("  " + section + ": " + n + " items, " + quickSums.Count + " quick sums, " + deepSums.Count + " deep hashes in " + sw.ElapsedMilliseconds + " ms"
                + (failed > 0 ? ", " + failed + " failed (first: " + firstFail + ")" : ""));
        }
        return all;
    }

    static int Main(string[] a)
    {
        Standins.Init(a[0]);
        object gb = Bridge();
        var first = Sums(a[1], gb, true);
        if (a.Length < 3)
        {
            // determinism: the same save twice must give the same sums
            var again = Sums(a[1], gb, true);
            foreach (var kv in first) Console.WriteLine("  same save twice, " + kv.Key + ": " + StateHash.Compare(kv.Value, again[kv.Key]).Summary(3));
            return 0;
        }
        var second = Sums(a[2], gb, true);
        foreach (var kv in first) Console.WriteLine("  " + kv.Key + ": " + StateHash.Compare(kv.Value, second[kv.Key]).Summary(5));
        return 0;
    }
}
