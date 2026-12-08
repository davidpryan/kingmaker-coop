using System;
using System.Collections.Generic;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Kingmaker.View.MapObjects;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "objcheck" part (weak-spot list 2026-12-08 item 8, switch "objcheck", report only). The
    // texts are made by the game-free src/Objcheck.cs (formats there). Game members used (2.1.7b, read in the cloud from
    // the test copy's Assembly-CSharp.dll; nothing here has run in the game): Game.State.MapObjects,
    // MapObjectEntityData.UniqueId, .IsInGame, .View (MapObjectView: name, Interactions), LootComponent.Loot
    // (ItemsCollection of ItemEntity: Blueprint.AssetGuid, Count), Player.SharedStash, Player.Inventory; the object
    // state text is GameBridge.Local.cs's ObjectState, the same one "local.objects" sends.
    // Breakable walls (DamageToMapObjectTrigger through InvisibleKittenComponent) have no state of their own: their
    // trigger's actions hide the object (HideMapObject -> IsInGame false), so they show in info.objects.out.
    // Cost: one pass over the area's map objects per state check (every 5 s).
    public partial class GameBridge
    {
#if !COOP_STUBS
        void ObjcheckRead(List<Objcheck.MapObject> objects, List<Objcheck.Container> containers)
        {
            Game game = Game.Instance;
            if (game == null || game.State == null) return;
            ItemsCollection stash = game.Player != null ? game.Player.SharedStash : null, inventory = game.Player != null ? game.Player.Inventory : null;
            foreach (MapObjectEntityData d in game.State.MapObjects)
            {
                if (d == null || string.IsNullOrEmpty(d.UniqueId) || d.UniqueId.StartsWith("_")) continue;   // "_": made by this copy (as local.objects)
                MapObjectView view = d.View;
                string state = null;
                if (d.IsInGame) { try { state = ObjectState(d); } catch (Exception) { } }
                objects.Add(new Objcheck.MapObject { Id = d.UniqueId, Name = view != null ? view.name : "", InGame = d.IsInGame, State = state });
                if (view == null || view.Interactions == null || containers == null) continue;
                InteractionComponent[] list = view.Interactions;
                for (int i = 0; i < list.Length; i++)
                {
                    var lc = list[i] as LootComponent;
                    if (lc == null) continue;
                    ItemsCollection c = null;
                    try { c = lc.Loot; } catch (Exception) { }
                    if (c == null || c == stash || c == inventory) continue;
                    var items = new Dictionary<string, int>();
                    foreach (ItemEntity item in c)
                    {
                        if (item == null || item.Blueprint == null) continue;
                        int n; items.TryGetValue(item.Blueprint.AssetGuid, out n);
                        items[item.Blueprint.AssetGuid] = n + item.Count;
                    }
                    containers.Add(new Objcheck.Container { Id = d.UniqueId + "#" + i, Name = view.name, Items = items });
                }
            }
        }

        /// <summary>The state summary's info.objects.* and info.loot keys (see src/Objcheck.cs). Nothing when the switch is off.</summary>
        void ObjcheckDigestKeys(Dictionary<string, string> d)
        {
            if (!FeatureSwitches.On(FeatureSwitches.ObjCheck)) return;
            try
            {
                var objects = new List<Objcheck.MapObject>(); var containers = new List<Objcheck.Container>();
                ObjcheckRead(objects, containers);
                d[Objcheck.OutKey] = Objcheck.Out(objects);
                d[Objcheck.StateKey] = Objcheck.State(objects);
                d[Objcheck.LootKey] = Objcheck.Loot(containers);
            }
            catch (Exception ex) { Once("objcheck", "Co-op: map objects and containers could not be read for the state check: " + ex.Message); }
        }

        /// <summary>Test bot: "objects-print" (ok: the three texts this copy puts in the state check, for expect-same).</summary>
        string ObjcheckBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "objects-print") return null;
            if (!InGame) return "fail: not in a game";
            var objects = new List<Objcheck.MapObject>(); var containers = new List<Objcheck.Container>();
            ObjcheckRead(objects, containers);
            return "ok: " + Objcheck.Line(objects, containers);
        }
#else
        void ObjcheckDigestKeys(Dictionary<string, string> d) { }
        string ObjcheckBotAction(string[] w, Session session) { return null; }
#endif
    }
}
