using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
#if !COOP_STUBS
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.UnitLogic.Class.LevelUp;
#endif
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;
using Kingmaker.View.MapObjects;
using KingmakerCoop.Net;
using UnityEngine;
using UnityModManagerNet;
#if !COOP_STUBS
using Kingmaker.AreaLogic.Cutscenes;
using Kingmaker.Controllers.Rest;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using CultureInfo = System.Globalization.CultureInfo;
using NumberStyles = System.Globalization.NumberStyles;
#endif

namespace KingmakerCoop
{
    // Issue #54: the bot's "needs <kind> <radius>" question. A scenario file says what it needs from the save in a
    // "# needs:" line; the test bot asks the host's game before the scenario's first step and skips the scenario
    // when the answer is "fail:". Bot-only; it reads the game, it changes nothing. (The field-trip scenarios' own
    // "need <trip|enemy|talker|trap>" steps, GameBridge.Fieldtrip.cs, are counted steps that answer "skip:"; this one
    // is asked from a header line, takes a radius, and is not counted when met.)
    public partial class GameBridge
    {
#if !COOP_STUBS
        /// <summary>needs &lt;vendor|talker|enemy|trap|container|stairs&gt; &lt;radius m&gt;: "ok: N found", or "fail: no ... within R m".
        /// Counted around the party (the nearest member), with the same tests the people, units, trap-* and loot-chest actions use.</summary>
        string BotNeeds(string[] w)
        {
            if (w[0] != "needs") return null;
            var inv = CultureInfo.InvariantCulture;
            float radius;
            if (w.Length < 3 || !float.TryParse(w[2], NumberStyles.Float, inv, out radius) || radius <= 0) return "ok: 'needs' wants a kind and a radius in metres; not checked";
            Game game = Game.Instance;
            List<UnitEntityData> party = game.Player.ControllableCharacters.Where(u => u != null && u.IsInGame).ToList();
            if (party.Count == 0) return "ok: no party member in the area to measure from; not checked";
            Func<Vector3, bool> near = p => party.Any(m => (p - m.Position).magnitude <= radius);
            UnitEntityData me = game.Player.MainCharacter.Value ?? party[0];
            var partyHere = new HashSet<UnitEntityData>(party);
            int n;
            string what;
            switch (w[1])
            {
                case "vendor":
                    what = "vendor with goods";
                    n = game.State.Units.Count(u => u.IsInGame && !u.Descriptor.State.IsDead && !partyHere.Contains(u) && u.VendorInventory != null && u.VendorInventory.Count() > 0 && near(u.Position));
                    break;
                case "talker":
                    what = "one with a conversation to offer";
                    n = 0;
                    foreach (UnitEntityData u in game.State.Units.Where(x => x.IsInGame && !x.Descriptor.State.IsDead && !partyHere.Contains(x) && near(x.Position)))
                    {
                        // the same test as "need talker" and the bot's "talk": not an enemy, and the click starts a conversation
                        if (me.IsEnemy(u)) continue;
                        var part = u.Get<Kingmaker.UnitLogic.Parts.UnitPartInteractions>();
                        var click = part == null ? null : part.SelectClickInteraction(me);
                        if (click != null && click.GetType().Name.Contains("Dialog")) n++;
                    }
                    break;
                case "enemy":
                    what = "living enemy";
                    n = game.State.Units.Count(u => u.IsInGame && !u.Descriptor.State.IsDead && !partyHere.Contains(u) && me.IsEnemy(u) && near(u.Position));
                    break;
                case "trap":
                    what = "trap";
                    n = 0;
                    foreach (MapObjectEntityData d in game.State.MapObjects)
                    {
                        var trap = d == null || !d.IsInGame ? null : d.View as TrapObjectView;
                        if (trap != null && near(trap.transform.position)) n++;
                    }
                    break;
                case "container":
                    what = "container with anything in it";
                    n = 0;
                    foreach (LootComponent chest in UnityEngine.Object.FindObjectsOfType<LootComponent>())
                    {
                        if (chest == null || !chest.isActiveAndEnabled || chest.Loot == null || chest.Loot == game.Player.SharedStash || chest.Loot.Items.Count == 0) continue;
                        if (near(chest.transform.position)) n++;
                    }
                    break;
                default:
                    // "stairs" and anything newer: this build cannot count it, so it is taken as met (the scenario runs)
                    return "ok: this build does not count '" + w[1] + "'; not checked";
            }
            string r = radius.ToString("0.#", inv);
            return n > 0 ? "ok: " + n + " found (" + what + " within " + r + " m of the party)" : "fail: no " + what + " within " + r + " m of the party";
        }
#endif
    }
}
