using System;
#if !COOP_STUBS
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.GameModes;
using Kingmaker.Utility;
using KingmakerCoop.Net;
using UnityEngine;
using CultureInfo = System.Globalization.CultureInfo;
using NumberStyles = System.Globalization.NumberStyles;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botspawn" part (issue #141). Test bot only; nothing here runs for players.
    //
    // The early test save has no enemy and no vendor, so the fight, combat-log, kill, body-loot and vendor scenarios
    // were skipped in every game run. Here the host's bot makes a unit from a blueprint next to a party member with
    // the call the game's own "spawn enemy" cheat uses, and tells the clients, which make the same unit under the
    // host's unit id through the summon-id path of the "ids" part (IdsSpawnAs + the SpawnEntityWithView prefix).
    //
    // Bot actions:
    //   spawn <blueprint name|guid|enemy|vendor> [near <member>] [dist <m>] [enemy|neutral|asis] [hp <n>]     (host)
    //       enemy  = BlueprintRoot.Cheats.Enemy (the game's own test enemy), side "enemy" unless another is given
    //       vendor = the first unit blueprint (by name) that carries AddVendorItems with a loot table, side "neutral"
    //       hp <n> = the host lowers the new unit to n hit points (clients get it through the usual copy)
    //   find-unit-bp <name part> [vendor]     up to 15 "name guid faction" entries; vendor: only vendor blueprints
    //   spawn-stock                           the goods of the unit last spawned, on this copy (fingerprint as vendor-stock)
    //
    // Game message "botspawn" (host -> clients): id, bp, x, y, z, side, area. A client acts on it ONLY while its own
    // test bot is running a run (GameBridge.BotRunning, set by Main from the TestBot); a normal player's copy logs
    // one line and ignores it.
    //
    // Game members used (2.1.7b, signatures read from the member lists; nothing here has run in the game):
    //   Game.EntityCreator (public field) . SpawnUnit(BlueprintUnit unit, Vector3 position, Quaternion rotation,
    //   SceneEntitiesState state) -> UnitEntityData; Game.State.LoadedAreaState.MainState; BlueprintRoot.Instance.Cheats
    //   (CheatRoot, public field Enemy : BlueprintUnit); BlueprintRoot.SystemMechanics.FactionMobs / FactionNeutrals;
    //   UnitDescriptor.SwitchFactions(BlueprintFaction faction, bool resetAttackFactions); UnitEntityData.IsPlayersEnemy,
    //   OrientationDirection, MaxHP, HPLeft, Damage; ResourcesLibrary.GetBlueprints<BlueprintUnit>() and
    //   TryGetBlueprint<BlueprintUnit>(guid); BlueprintScriptableObject.ComponentsArray; AddVendorItems.m_Loot (public),
    //   AddSharedVendor; ObstacleAnalyzer.GetDeepNavmeshPoint(Vector3, float).
    // No new hook and no reflection lookup: the id is set by the existing SpawnEntityWithView prefix.
    public partial class GameBridge
    {
        /// <summary>Set by Main: true while this copy's test bot is running a run. Null (never set) counts as false.</summary>
        public static Func<bool> BotRunning;

        static bool BotspawnBotIsRunning()
        {
            try { return BotRunning != null && BotRunning(); }
            catch (Exception) { return false; }
        }

#if !COOP_STUBS
        string _botspawnLastId = "";
        int _botspawnMade, _botspawnIgnored;

        /// <summary>Bot actions of this part; null when the words are not one of them.</summary>
        string BotspawnAction(string[] w, Session session)
        {
            if (w[0] == "find-unit-bp") return BotspawnLib.Find(w);
            if (w[0] == "spawn-stock") return BotspawnStock(session);
            if (w[0] != "spawn") return null;
            if (w.Length < 2) return "fail: spawn <blueprint name|guid|enemy|vendor> [near <member>] [dist <m>] [enemy|neutral|asis] [hp <n>]";
            if (session.Mode == SessionMode.Client) return "fail: only the host spawns (clients make the host's unit under its id)";
            Game game = Game.Instance;
            if (LoadingProcess.Instance.IsLoadingInProcess) return "fail: still loading";
            if (game.CurrentMode != GameModeType.Default && game.CurrentMode != GameModeType.Pause) return "fail: cannot spawn in mode " + game.CurrentMode;

            // words after the blueprint
            var inv = CultureInfo.InvariantCulture;
            string near = "0", side = null; float dist = 6f; int hp = 0;
            for (int i = 2; i < w.Length; i++)
            {
                if (w[i] == "near" && i + 1 < w.Length) near = w[++i];
                else if (w[i] == "dist" && i + 1 < w.Length) { if (!float.TryParse(w[++i], NumberStyles.Float, inv, out dist) || dist < 1f || dist > 60f) return "fail: dist must be 1 to 60 (metres)"; }
                else if (w[i] == "hp" && i + 1 < w.Length) { if (!int.TryParse(w[++i], NumberStyles.Integer, inv, out hp) || hp < 1) return "fail: hp must be 1 or more"; }
                else if (w[i] == "enemy" || w[i] == "neutral" || w[i] == "asis") side = w[i];
                else return "fail: spawn does not know '" + w[i] + "' (near <member>, dist <m>, enemy|neutral|asis, hp <n>)";
            }
            UnitEntityData member = BotUnit(near);
            if (member == null) return "fail: no party member '" + near + "'";

            string why;
            BlueprintUnit bp = BotspawnLib.Blueprint(w[1], out why);
            if (bp == null) return why;
            if (side == null) side = w[1] == "enemy" ? "enemy" : w[1] == "vendor" ? "neutral" : "asis";

            Vector3 facing = member.OrientationDirection; facing.y = 0;
            if (facing.sqrMagnitude < 0.01f) facing = Vector3.forward;
            Vector3 pos = Kingmaker.View.ObstacleAnalyzer.GetDeepNavmeshPoint(member.Position + facing.normalized * dist, 1.5f);

            UnitEntityData made;
            try { made = BotspawnMake(bp, pos, side); }
            catch (Exception ex) { return "fail: the game could not make " + bp.name + ": " + ex.Message; }
            if (made == null) return "fail: the game made no unit for " + bp.name;
            if (hp > 0 && made.MaxHP > hp) made.Damage = made.MaxHP - hp;
            _botspawnLastId = made.UniqueId; _botspawnMade++;

            if (session.Mode == SessionMode.Host)
                Session.SendGame("botspawn", new Dictionary<string, string>
                {
                    { "id", made.UniqueId }, { "bp", bp.AssetGuid }, { "side", side }, { "area", AreaId },
                    { "x", pos.x.ToString("R", inv) }, { "y", pos.y.ToString("R", inv) }, { "z", pos.z.ToString("R", inv) }
                });
            Log("Co-op: test bot: spawned " + bp.name + " (" + bp.AssetGuid + ") as " + made.UniqueId + ", side " + side);
            return "ok: spawned " + bp.name + " id " + made.UniqueId + " enemy=" + (made.IsPlayersEnemy ? "yes" : "no") + " hp " + made.HPLeft + "/" + made.MaxHP + " cr " + bp.CR
                + " vendor-stock=" + BotspawnStockCount(made) + " loot=" + BotspawnLootCount(made) + " stack(s), "
                + (member.Position - pos).magnitude.ToString("0.0", inv) + " m from " + member.CharacterName
                + (session.Mode == SessionMode.Host ? "; clients were told" : "") + (ConfirmWaitingToEnter(made) ? " (the game adds it to the area on its next unpaused tick)" : "");
        }

        /// <summary>The spawn itself, the same on the host and on a client: the cheat's call, then the side.</summary>
        static UnitEntityData BotspawnMake(BlueprintUnit bp, Vector3 pos, string side)
        {
            Game game = Game.Instance;
            UnitEntityData made = game.EntityCreator.SpawnUnit(bp, pos, Quaternion.identity, game.State.LoadedAreaState.MainState);
            if (made == null) return null;
            SystemMechanicsRoot mechanics = BlueprintRoot.Instance.SystemMechanics;
            BlueprintFaction faction = side == "enemy" ? mechanics.FactionMobs : side == "neutral" ? mechanics.FactionNeutrals : null;
            if (faction != null && made.Descriptor.Faction != faction) made.Descriptor.SwitchFactions(faction, true);
            return made;
        }

        static int BotspawnStockCount(UnitEntityData unit)
        {
            var part = VendorPart(unit);   // asks for the part first: reading VendorInventory would add one
            return part == null || part.Inventory == null ? 0 : part.Inventory.Count();
        }

        static int BotspawnLootCount(UnitEntityData unit)
        {
            return unit.Descriptor.Inventory == null ? 0 : unit.Descriptor.Inventory.Items.Count;
        }

        // In a nested class: its lambdas over BlueprintUnit must not become delegate caches of GameBridge itself (tools/coretypes).
        static class BotspawnLib
        {
            internal static bool IsVendor(BlueprintUnit bp, bool ownStockOnly)
            {
                if (bp == null || bp.ComponentsArray == null) return false;
                foreach (BlueprintComponent c in bp.ComponentsArray)
                {
                    var items = c as Kingmaker.UnitLogic.FactLogic.AddVendorItems;
                    if (items != null && (!ownStockOnly || items.m_Loot != null)) return true;
                    if (!ownStockOnly && c is Kingmaker.UnitLogic.FactLogic.AddSharedVendor) return true;
                }
                return false;
            }

            /// <summary>The blueprint a word names: "enemy", "vendor", a guid, an exact name, or the only name containing it. Never a guess.</summary>
            internal static BlueprintUnit Blueprint(string word, out string why)
            {
                why = null;
                if (word == "enemy")
                {
                    BlueprintUnit enemy = BlueprintRoot.Instance.Cheats != null ? BlueprintRoot.Instance.Cheats.Enemy : null;
                    if (enemy == null) why = "skip: the game's data names no test enemy (BlueprintRoot.Cheats.Enemy is empty); name a blueprint (find-unit-bp <part>)";
                    return enemy;
                }
                if (word.Length == 32 && word.All(Uri.IsHexDigit))
                {
                    BlueprintUnit byGuid = ResourcesLibrary.TryGetBlueprint<BlueprintUnit>(word.ToLowerInvariant());
                    if (byGuid == null) why = "fail: no unit blueprint with guid " + word;
                    return byGuid;
                }
                var exact = new List<BlueprintUnit>(); var partial = new List<BlueprintUnit>();
                foreach (BlueprintUnit bp in ResourcesLibrary.GetBlueprints<BlueprintUnit>())
                {
                    if (bp == null || bp.name == null) continue;
                    if (word == "vendor") { if (IsVendor(bp, true)) exact.Add(bp); continue; }
                    if (string.Equals(bp.name, word, StringComparison.OrdinalIgnoreCase)) exact.Add(bp);
                    else if (bp.name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) partial.Add(bp);
                }
                Comparison<BlueprintUnit> order = (a, b) => { int c = string.CompareOrdinal(a.name, b.name); return c != 0 ? c : string.CompareOrdinal(a.AssetGuid, b.AssetGuid); };
                exact.Sort(order); partial.Sort(order);
                if (word == "vendor")
                {
                    if (exact.Count == 0) why = "skip: no unit blueprint carries AddVendorItems with a loot table";
                    return exact.Count == 0 ? null : exact[0];   // the same on every run: first by name, then guid
                }
                if (exact.Count == 1) return exact[0];
                List<BlueprintUnit> many = exact.Count > 1 ? exact : partial;
                if (many.Count == 1) return many[0];
                if (many.Count == 0) { why = "fail: no unit blueprint named like '" + word + "'"; return null; }
                why = "fail: " + many.Count + " unit blueprints " + (exact.Count > 1 ? "are named '" : "have names containing '") + word + "'; give the full name or the guid: "
                    + string.Join(", ", many.Take(10).Select(b => b.name + " " + b.AssetGuid).ToArray()) + (many.Count > 10 ? ", ..." : "");
                return null;
            }

            /// <summary>find-unit-bp &lt;name part&gt; [vendor]</summary>
            internal static string Find(string[] w)
            {
                if (w.Length < 2) return "fail: find-unit-bp <name part> [vendor]   (name part 'any' with vendor lists every vendor blueprint)";
                bool vendorsOnly = w.Length > 2 && w[2] == "vendor";
                string part = w[1] == "any" && vendorsOnly ? "" : w[1];
                var found = new List<BlueprintUnit>();
                foreach (BlueprintUnit bp in ResourcesLibrary.GetBlueprints<BlueprintUnit>())
                {
                    if (bp == null || bp.name == null || bp.name.IndexOf(part, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (vendorsOnly && !IsVendor(bp, false)) continue;
                    found.Add(bp);
                }
                found.Sort((a, b) => { int c = string.CompareOrdinal(a.name, b.name); return c != 0 ? c : string.CompareOrdinal(a.AssetGuid, b.AssetGuid); });
                return "ok: " + found.Count + (vendorsOnly ? " vendor" : "") + " unit blueprint(s) named like '" + part + "'" + (found.Count == 0 ? "" : ": "
                    + string.Join("; ", found.Take(15).Select(b => b.name + " " + b.AssetGuid + " " + (b.Faction != null ? b.Faction.name : "no-faction") + " cr" + b.CR
                        + (IsVendor(b, true) ? " own-stock" : IsVendor(b, false) ? " shared-stock" : "")).ToArray()) + (found.Count > 15 ? "; ..." : ""));
            }
        }

        /// <summary>spawn-stock: what the unit last spawned sells on this copy.</summary>
        string BotspawnStock(Session session)
        {
            if (_botspawnLastId == "") return "fail: nothing was spawned on this copy";
            UnitEntityData unit = FindUnit(_botspawnLastId);
            if (unit == null) return "fail: the spawned unit " + _botspawnLastId + " is not in this area";
            if (VendorPart(unit) == null) return "skip: " + unit.CharacterName + " (" + unit.Blueprint.name + ") is not a vendor";
            Dictionary<string, int> counts = VendorCounts(unit, true);
            var shown = counts.OrderBy(kv => kv.Key, StringComparer.Ordinal).Take(12).Select(kv => kv.Value + " x " + VendorBlueprintName(kv.Key)).ToArray();
            return "ok: " + unit.CharacterName + " (" + unit.Blueprint.name + ") on the " + session.Mode.ToString().ToLowerInvariant() + ": " + counts.Count + " kind(s), " + counts.Values.Sum()
                + " item(s), fingerprint " + VendorFingerprint(counts) + (shown.Length > 0 ? "; " + string.Join(", ", shown) + (counts.Count > shown.Length ? ", ..." : "") : "");
        }

        /// <summary>
        /// Client: make a unit the host made by itself (the bot's test unit, #141; a camp attacker, #211) here under
        /// the host's id: the summon-id path of the "ids" part (IdsSpawnAs + the SpawnEntityWithView prefix), the
        /// same SpawnUnit call the game's cheat and its camp encounter use, then the pair in the alias tables and the
        /// "added when unpaused" note. Null with the reason when the game made none. The caller has checked that the
        /// unit is not here yet and that this copy is in the host's area and not loading.
        /// </summary>
        UnitEntityData MakeHostUnit(string hostId, BlueprintUnit bp, Vector3 pos, string side, out string why)
        {
            why = "";
            UnitEntityData made;
            SpawningForHost = true;
            IdsSpawnAs(hostId, bp.AssetGuid);   // the unit gets the host's id here too (part "ids")
            try { made = BotspawnMake(bp, pos, side); }
            catch (Exception ex) { why = "could not make the host's unit " + bp.name + ": " + ex.Message; return null; }
            finally { SpawningForHost = false; IdsSpawnDone(); }
            if (made == null) { why = "the game made no unit for the host's unit " + bp.name; return null; }

            if (AreaId != _aliasArea) { _aliasToLocal.Clear(); _aliasToHost.Clear(); _aliasArea = AreaId; }
            IdsMadeWithHostId(made, hostId, bp.name);   // counts "made with the host's id" (ids-expect-same) or notes the alias
            _aliasToLocal[hostId] = made;
            _aliasToHost[made.UniqueId] = hostId;
            _summonsMade++;
            ConfirmSummonMade(made, bp.name);
            return made;
        }

        /// <summary>Client: the host's bot spawned a unit; make it here under the host's id. Only while this copy's bot runs.</summary>
        void OnBotspawn(Dictionary<string, string> v)
        {
            if (Session == null || Session.Mode != SessionMode.Client || !InGame) return;
            if (!BotspawnBotIsRunning())
            {
                _botspawnIgnored++;
                IdsNote("botspawn-ignored", "Co-op: the host's test bot spawned a unit; ignored here, this copy's test bot is not running", 60f);
                return;
            }
            if (Value(v, "area") != AreaId) return;   // the host is elsewhere; its save will bring the unit
            string hostId = Value(v, "id");
            if (hostId == "" || _aliasToLocal.ContainsKey(hostId) || Game.Instance.State.Units.Any(u => u.UniqueId == hostId) || !ConfirmFirstSummonSeen(hostId)) return;
            var bp = ResourcesLibrary.TryGetBlueprint<BlueprintUnit>(Value(v, "bp"));
            if (bp == null) { Log("Co-op: test bot: the host spawned " + Value(v, "bp") + " (" + hostId + ") but this copy lacks that blueprint"); return; }
            if (LoadingProcess.Instance.IsLoadingInProcess) { Log("Co-op: test bot: the host spawned " + bp.name + " while this copy was loading; not made here"); return; }
            var inv = CultureInfo.InvariantCulture;
            float x, y, z;
            if (!float.TryParse(Value(v, "x"), NumberStyles.Float, inv, out x) | !float.TryParse(Value(v, "y"), NumberStyles.Float, inv, out y) | !float.TryParse(Value(v, "z"), NumberStyles.Float, inv, out z))
            { Log("Co-op: test bot: the host's spawn of " + bp.name + " came without a position; not made here"); return; }

            string why;
            UnitEntityData made = MakeHostUnit(hostId, bp, new Vector3(x, y, z), Value(v, "side"), out why);
            if (made == null) { Log("Co-op: test bot: " + why); return; }
            _botspawnLastId = made.UniqueId; _botspawnMade++;
            Log("Co-op: test bot: made the host's test unit " + bp.name + " (host id " + hostId + ", here " + made.UniqueId + ", side " + Value(v, "side") + ")");
        }
#endif
    }
}
