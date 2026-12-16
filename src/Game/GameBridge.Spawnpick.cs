using System;
#if !COOP_STUBS
using Kingmaker.View.Spawners;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "spawnpick" part (scene scan row 3, switch "spawnpicks", every copy). The rule is game-free
    // in src/Spawnpick.cs; the pairing is the scripted rolls' (GameBridge.Scriptroll.cs, ScriptSiteFor in
    // GameBridge.Arearound.cs). Checked in the 2.1.7b IL (nothing here has run in the game): public UnitEntityData
    // UnitSpawner.Spawn() makes the unit, invokes OnSpawned, then runs SpawnActions.Actions under a SpawnedUnitData
    // context, synchronously. A prefix opens a scope with the spawner's scene id (EntityViewBase.Data.UniqueId, from the
    // level) for this frame, the postfix closes it; a RandomAction or skill-check roll inside it is keyed by that id.
    public partial class GameBridge
    {
        readonly RoundScopes _spawnScopes = new RoundScopes();
        int _spawnpickKeyed, _spawnpickPlain;

        static bool SpawnpickOn { get { return FeatureSwitches.On(FeatureSwitches.SpawnPicks); } }

#if !COOP_STUBS
        /// <summary>Hook, prefix on UnitSpawner.Spawn.</summary>
        public static void SpawnpickBegin(UnitSpawner spawner)
        {
            GameBridge bridge = Main.Bridge;
            if (bridge == null) return;
            string id = spawner != null && spawner.Data != null ? spawner.Data.UniqueId : null;
            bridge._spawnScopes.Push(id, 0, UnityEngine.Time.frameCount);   // always one entry, for the postfix's pop
        }

        /// <summary>Hook, postfix on UnitSpawner.Spawn.</summary>
        public static void SpawnpickEnd()
        {
            GameBridge bridge = Main.Bridge;
            if (bridge != null) bridge._spawnScopes.Pop();
        }

        /// <summary>From ScriptSiteFor, outside an area round: inside a spawner's actions, the subject names the spawner.</summary>
        void SpawnpickSite(ScriptSite site)
        {
            RoundScopes.Scope scope = _spawnScopes.Current(UnityEngine.Time.frameCount);
            if (scope == null || scope.Tag == null || !SpawnpickOn) return;
            string subject = Spawnpick.Subject(site.Subject, scope.Tag);
            if (subject == null) { _spawnpickPlain++; return; }
            _spawnpickKeyed++;
            site.Subject = subject;
        }

        object _spawnpickMadeBox;   // Dictionary<string, UnitEntityData>: spawner id -> the unit spawnpick-run made (typed object for coretypes)

        /// <summary>Test bot (scenario lostlarn-illusion):
        ///   spawnpick-state                    the switch and how many rolls inside spawners were keyed by the spawner
        ///   spawnpick-run &lt;name part&gt; [reverse] [max N]
        ///                                      this copy: the game's own UnitSpawner.Spawn() on the area's spawners named
        ///                                      like the part, by scene id (reverse: the other way round, as a wave that
        ///                                      came in another order); run it on the host first
        ///   spawnpick-buffs [part]             this copy: the buffs (named like the part, default "Illusion") on each unit
        ///                                      spawnpick-run made, by spawner id; "buffs &lt;hash&gt;" for expect-same</summary>
        string SpawnpickBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || !w[0].StartsWith("spawnpick-")) return null;
            var made = _spawnpickMadeBox as System.Collections.Generic.Dictionary<string, Kingmaker.EntitySystem.Entities.UnitEntityData>;
            if (made == null) { made = new System.Collections.Generic.Dictionary<string, Kingmaker.EntitySystem.Entities.UnitEntityData>(); _spawnpickMadeBox = made; }
            if (w[0] == "spawnpick-run" && w.Length > 1)
            {
                if (!InGame) return "fail: not in a game";
                bool reverse = Array.IndexOf(w, "reverse") > 0;
                int max = int.MaxValue, at = Array.IndexOf(w, "max");
                if (at > 0 && at + 1 < w.Length) int.TryParse(w[at + 1], out max);
                var list = new System.Collections.Generic.List<UnitSpawner>();
                foreach (UnitSpawner sp in UnityEngine.Object.FindObjectsOfType<UnitSpawner>())
                    if (sp != null && sp.Data != null && Spawnpick.PathMatches(SpawnpickPath(sp.transform), w[1])) list.Add(sp);   // the spawner or a parent (src/Spawnpick.cs PathMatches)
                list.Sort(SpawnpickById.Instance);
                if (list.Count > max) list.RemoveRange(max, list.Count - max);
                if (reverse) list.Reverse();
                if (list.Count == 0) return "skip: no spawner named like '" + w[1] + "' in this area";
                int keyed0 = _spawnpickKeyed, ok = 0;
                foreach (UnitSpawner sp in list)
                {
                    Kingmaker.EntitySystem.Entities.UnitEntityData u = sp.Spawn();
                    if (u != null) { made[sp.Data.UniqueId] = u; ok++; }
                }
                return "ok: " + ok + " of " + list.Count + " spawner(s) made a unit" + (reverse ? " (reverse order)" : "") + "; rolls keyed by spawner " + (_spawnpickKeyed - keyed0);
            }
            if (w[0] == "spawnpick-buffs")
            {
                string part = w.Length > 1 ? w[1] : "Illusion";
                var ids = new System.Collections.Generic.List<string>(made.Keys);
                ids.Sort(StringComparer.Ordinal);
                var lines = new System.Collections.Generic.List<string>();
                foreach (string id in ids)
                {
                    var names = new System.Collections.Generic.List<string>();
                    foreach (Kingmaker.UnitLogic.Buffs.Buff b in made[id].Descriptor.Buffs.Enumerable)
                        if (b != null && b.Blueprint != null && b.Blueprint.name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0) names.Add(b.Blueprint.name);
                    names.Sort(StringComparer.Ordinal);
                    lines.Add((id.Length > 8 ? id.Substring(0, 8) : id) + "=" + (names.Count == 0 ? "-" : string.Join("+", names.ToArray())));
                }
                if (lines.Count == 0) return "fail: spawnpick-run made no unit here";
                string all = string.Join(" ", lines.ToArray());
                uint hash = 2166136261;
                foreach (char ch in all) { hash ^= ch; hash *= 16777619; }
                return "ok: units " + lines.Count + " buffs " + hash.ToString("x8") + " (" + all + ")";
            }
            if (w[0] != "spawnpick-state") return null;
            return "ok: switch " + (SpawnpickOn ? "on" : "off") + ", keyed " + _spawnpickKeyed + ", plain " + _spawnpickPlain + ", open " + _spawnScopes.Count;
        }
        /// <summary>"Parent/.../Name" of a scene object (Unity Transform.parent and .name), at most 8 levels up.</summary>
        static string SpawnpickPath(UnityEngine.Transform t)
        {
            string path = "";
            for (int i = 0; t != null && i < 8; i++, t = t.parent) path = path.Length == 0 ? t.name : t.name + "/" + path;
            return path;
        }
        /// <summary>Spawners by scene id (a class of its own: a lambda over UnitSpawner would be a GameBridge field, see tools/coretypes).</summary>
        sealed class SpawnpickById : System.Collections.Generic.IComparer<UnitSpawner>
        {
            public static readonly SpawnpickById Instance = new SpawnpickById();
            public int Compare(UnitSpawner a, UnitSpawner b) { return string.CompareOrdinal(a.Data.UniqueId, b.Data.UniqueId); }
        }
#else
        string SpawnpickBotAction(string[] w, Session session) { return null; }
#endif
    }
}
