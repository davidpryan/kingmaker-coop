using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the heap census (#1115). With switch "loadprobe", after each load the session's heap probe has
    // read, count what can hold memory across loads and log what grew (src/Heapcensus.cs):
    //   eventbus.*      the game's EventBus (GlobalSubscribers, UnitSubscribers and how many of its units are not in the
    //                   game now) and every static collection of RulebookEventBus;
    //   static.*        every static collection field of every class of the mod;
    //   bridge.* / session.*  every collection one level inside the objects GameBridge and the session hold;
    //   unity.*         Unity objects alive, by type (Resources.FindObjectsOfTypeAll).
    // Logged as "Co-op: heap after a collection, census ..." so the soak's bring-back keeps it. Costs a few hundred ms
    // once per load, outside play (the probe itself already forces a collection). Written 2026-12-18 in a cloud
    // container; NOT RUN IN THE GAME. Game members by reflection where not public: EventBus.UnitSubscribers
    // (PooledDictionary, its inner dictionary found by type), SubscriptionManager (its list found by type).
    public partial class GameBridge
    {
        readonly HeapCensus _census = new HeapCensus();
        int _censusLoads;

        void CensusTick(Session session)
        {
            if (session == null || !FeatureSwitches.On(FeatureSwitches.LoadProbe) || !InGame) return;
            int loads = session.Probe.Loads;
            if (loads == _censusLoads) return;
            _censusLoads = loads;
            var counts = new Dictionary<string, long>(StringComparer.Ordinal);
            var t = System.Diagnostics.Stopwatch.StartNew();
            try { CensusEventBus(counts); } catch (Exception ex) { counts["census.eventbus.failed"] = 1; Once("census-eventbus", "Co-op: census: the event bus could not be read (" + ex.Message + ")"); }
            try { CensusStatics(counts); } catch (Exception ex) { counts["census.static.failed"] = 1; Once("census-static", "Co-op: census: the mod's statics could not be read (" + ex.Message + ")"); }
            try { CensusNested("bridge", this, counts); CensusNested("session", session, counts); } catch (Exception ex) { Once("census-nested", "Co-op: census: nested tables could not be read (" + ex.Message + ")"); }
            try { CensusUnity(counts); } catch (Exception ex) { Once("census-unity", "Co-op: census: Unity objects could not be counted (" + ex.Message + ")"); }
            string line = _census.Step(counts);
            Log("Co-op: heap after a collection, census after load " + loads + " (" + session.Mode + ", " + t.ElapsedMilliseconds + " ms): " + line);
        }

        const BindingFlags CensusAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        /// <summary>Count of a collection-like object: ICollection, a Count property, or the first ICollection field inside; -1 if none.</summary>
        static long CensusCount(object o)
        {
            if (o == null || o is string || o is Array) return o is Array ? ((Array)o).LongLength : -1;
            var c = o as ICollection;
            if (c != null) return c.Count;
            PropertyInfo p = o.GetType().GetProperty("Count", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (p != null && p.PropertyType == typeof(int) && p.GetIndexParameters().Length == 0) return (int)p.GetValue(o, null);
            for (Type ty = o.GetType(); ty != null && ty != typeof(object); ty = ty.BaseType)
                foreach (FieldInfo f in ty.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    var inner = f.GetValue(o) as ICollection;
                    if (inner != null) return inner.Count;
                }
            return -1;
        }

        static void CensusEventBus(Dictionary<string, long> counts)
        {
            counts["eventbus.global"] = CensusCount(Kingmaker.PubSubSystem.EventBus.GlobalSubscribers);
            object units = Kingmaker.PubSubSystem.EventBus.UnitSubscribers;
            counts["eventbus.units"] = CensusCount(units);
            // units in the table that are not in the game now (an old area's, kept by a subscriber that never left)
            var now = new HashSet<UnitEntityData>();
            foreach (UnitEntityData u in Game.Instance.State.Units) if (u != null) now.Add(u);
            foreach (UnitEntityData u in Game.Instance.Player.AllCharacters) if (u != null) now.Add(u);
            long stale = 0, keys = 0;
            for (Type ty = units.GetType(); ty != null && ty != typeof(object); ty = ty.BaseType)
                foreach (FieldInfo f in ty.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    var d = f.GetValue(units) as IDictionary;
                    if (d == null) continue;
                    foreach (object k in d.Keys) { keys++; var u = k as UnitEntityData; if (u == null || !now.Contains(u)) stale++; }
                }
            counts["eventbus.units.notingame"] = stale;
            counts["game.units"] = now.Count;
            foreach (FieldInfo f in typeof(Kingmaker.PubSubSystem.RulebookEventBus).GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                long n = CensusCount(f.GetValue(null));
                if (n >= 0) counts["eventbus.rulebook." + f.Name] = n;
            }
        }

        static void CensusStatics(Dictionary<string, long> counts)
        {
            Type[] types;
            try { types = typeof(GameBridge).Assembly.GetTypes(); } catch (ReflectionTypeLoadException ex) { types = ex.Types; }
            foreach (Type ty in types)
            {
                if (ty == null || ty.ContainsGenericParameters) continue;
                FieldInfo[] fields;
                try { fields = ty.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly); } catch (Exception) { continue; }
                foreach (FieldInfo f in fields)
                {
                    if (f.IsLiteral) continue;
                    object v;
                    try { v = f.GetValue(null); } catch (Exception) { continue; }
                    if (v == null || v is string || !(v is IEnumerable)) continue;
                    long n;
                    try { n = CensusCount(v); } catch (Exception) { continue; }
                    if (n > 0) counts["static." + ty.Name + "." + f.Name] = n;
                }
            }
        }

        /// <summary>Collections inside the objects the owner holds (one level): the tables a nested class keeps.</summary>
        static void CensusNested(string prefix, object owner, Dictionary<string, long> counts)
        {
            Assembly mod = typeof(GameBridge).Assembly;
            foreach (FieldInfo f in owner.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                object v;
                try { v = f.GetValue(owner); } catch (Exception) { continue; }
                if (v == null || v is string) continue;
                if (v is IEnumerable) { long n = CensusCount(v); if (n > 0) counts[prefix + "." + f.Name] = n; continue; }
                if (v.GetType().Assembly != mod || ReferenceEquals(v, owner)) continue;
                foreach (FieldInfo g in v.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    object w;
                    try { w = g.GetValue(v); } catch (Exception) { continue; }
                    if (w == null || w is string || !(w is IEnumerable)) continue;
                    long n;
                    try { n = CensusCount(w); } catch (Exception) { continue; }
                    if (n > 0) counts[prefix + "." + f.Name + "." + g.Name] = n;
                }
            }
        }

        static void CensusUnity(Dictionary<string, long> counts)
        {
            var byType = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (UnityEngine.Object o in Resources.FindObjectsOfTypeAll(typeof(UnityEngine.Object)))
            {
                if ((object)o == null) continue;
                string name = o.GetType().Name;
                long n; byType.TryGetValue(name, out n); byType[name] = n + 1;
            }
            foreach (var kv in byType) counts["unity." + kv.Key] = kv.Value;
        }
    }
}
