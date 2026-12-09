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
    //       hp <n> = the host sets the new unit to n hit points: lowers them (clients get the damage through the usual copy), or
    //                raises its base hit points when the blueprint has fewer (sent as "hpraise" with "botspawn": the corrections
    //                copy damage, not maximum hit points, so a joined copy without the raise saw the unit die early, 2026-12-08)
    //   find-unit-bp <name part> [vendor]     up to 15 "name guid faction" entries; vendor: only vendor blueprints
    //   spawn-stock                           the goods of the unit last spawned, on this copy (fingerprint as vendor-stock)
    //   spawn-check                           where the unit last spawned is on this copy and on the others (#179): "state
    //                                         here|waiting|hidden|gone"; fails when it is missing on a copy (naming "one copy
    //                                         only"), skips while every copy still waits to add it (the game is paused)
    //
    // #179: the game adds a new unit to the area only on a tick of the entity creator, which the pause mode does not
    // run. A unit spawned while paused is "made" but not among the area's units until the game is unpaused. Each copy
    // watches its last spawned unit once a second (BotspawnTick), logs one line when it enters, is hidden or goes, and
    // tells the others (game message "botspawn.state": id, state), so spawn-check can name a unit that is on one copy only.
    // `spawn vendor` now takes the plainest vendor blueprint (Spawnwatch.Unsuitable / Extras), not the first by name.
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
        string _botspawnLastId = "", _botspawnPrevId = "";   // the unit spawned last and the one before it ("spawned-prev")
        int _botspawnMade, _botspawnIgnored;

        /// <summary>Bot actions of this part; null when the words are not one of them.</summary>
        string BotspawnAction(string[] w, Session session)
        {
            if (w[0] == "find-unit-bp") return BotspawnLib.Find(w);
            if (w[0] == "spawn-stock") return BotspawnStock(session);
            if (w[0] == "spawn-check") return BotspawnCheck(session);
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
                else if (w[i] == "enemy" || w[i] == "neutral" || w[i] == "asis" || w[i] == "friend") side = w[i];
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
            int hpRaise = hp > 0 ? Hpgap.BaseRaise(hp, made.MaxHP) : 0;
            if (hp > 0 && made.MaxHP > hp) made.Damage = made.MaxHP - hp;
            // A tougher target than the blueprint's (sr-wait: the party's own swings killed the enemy before the second
            // cast): raise the base hit points. The joined copies make the same raise ("hpraise" below): damage is the
            // host's, but each copy's game decides death against its own maximum (src/Hpgap.cs).
            else if (hpRaise > 0) made.Descriptor.Stats.HitPoints.BaseValue += hpRaise;
            _botspawnPrevId = _botspawnLastId; _botspawnLastId = made.UniqueId; _botspawnMade++;
            BotspawnWatch(made, made.UniqueId);
            BotcleanupSpawned(made);   // #427: "cleanup" kills it if still alive

            if (session.Mode == SessionMode.Host)
            {
                var spawned = new Dictionary<string, string>
                {
                    { "id", made.UniqueId }, { "bp", bp.AssetGuid }, { "side", side }, { "area", AreaId },
                    { "x", pos.x.ToString("R", inv) }, { "y", pos.y.ToString("R", inv) }, { "z", pos.z.ToString("R", inv) },
                    { "hpraise", hpRaise.ToString(inv) }
                };
                Session.SendGame("botspawn", spawned);
                RejoinunitsNote(made, "botspawn", spawned);   // switch "rejoinunits"
            }
            Log("Co-op: test bot: spawned " + bp.name + " (" + bp.AssetGuid + ") as " + made.UniqueId + ", side " + side);
            return "ok: spawned " + bp.name + " id " + made.UniqueId + " enemy=" + (made.IsPlayersEnemy ? "yes" : "no") + " hp " + made.HPLeft + "/" + made.MaxHP + " cr " + bp.CR
                + " vendor-stock=" + BotspawnStockCount(made) + " loot=" + BotspawnLootCount(made) + " stack(s), "
                + (member.Position - pos).magnitude.ToString("0.0", inv) + " m from " + member.CharacterName
                + (session.Mode == SessionMode.Host ? "; clients were told" : "") + (BotspawnLib.LastChoice != "" && w[1] == "vendor" ? "; " + BotspawnLib.LastChoice : "")
                + (ConfirmWaitingToEnter(made) ? (ConfirmPaused ? " (NOT in the area yet: the game is paused, mode " + game.CurrentMode + "; it enters when unpaused)" : " (the game adds it to the area on its next unpaused tick)") : "");
        }

        /// <summary>The spawn itself, the same on the host and on a client: the cheat's call, then the side.</summary>
        static UnitEntityData BotspawnMake(BlueprintUnit bp, Vector3 pos, string side)
        {
            Game game = Game.Instance;
            UnitEntityData made = game.EntityCreator.SpawnUnit(bp, pos, Quaternion.identity, game.State.LoadedAreaState.MainState);
            if (made == null) return null;
            SystemMechanicsRoot mechanics = BlueprintRoot.Instance.SystemMechanics;
            BlueprintFaction faction = side == "enemy" ? mechanics.FactionMobs : side == "neutral" ? mechanics.FactionNeutrals : null;
            if (side == "friend" && game.Player.MainCharacter.Value != null) faction = game.Player.MainCharacter.Value.Descriptor.Faction;   // "friend": the party's own side (allies under AI)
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

            /// <summary>What `spawn vendor` last said about its choice (for the answer of spawn).</summary>
            internal static string LastChoice = "";

            /// <summary>Class names of the components on the blueprint and on the facts it adds.</summary>
            internal static List<string> ComponentNames(BlueprintUnit bp)
            {
                var names = new List<string>();
                if (bp == null) return names;
                if (bp.ComponentsArray != null) foreach (BlueprintComponent c in bp.ComponentsArray) if (c != null) names.Add(c.GetType().Name);
                if (bp.AddFacts != null)
                    foreach (var fact in bp.AddFacts)
                        if (fact != null && fact.ComponentsArray != null) foreach (BlueprintComponent c in fact.ComponentsArray) if (c != null) names.Add(c.GetType().Name);
                return names;
            }

            /// <summary>Why this blueprint is a poor test unit (a component that can remove or hide it, a brain that runs away, no model); null: nothing known against it.</summary>
            internal static string Unsuitable(BlueprintUnit bp)
            {
                var brain = new List<string>();
                if (bp.Brain != null && bp.Brain.Actions != null) foreach (var action in bp.Brain.Actions) if (action != null) brain.Add(action.GetType().Name);
                bool body = bp.CustomizationPreset != null || (bp.Prefab != null && !string.IsNullOrEmpty(bp.Prefab.AssetId));
                return Spawnwatch.Unsuitable(ComponentNames(bp), brain, body);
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
                    if (exact.Count == 0) { why = "skip: no unit blueprint carries AddVendorItems with a loot table"; return null; }
                    // #179: the plainest one that nothing speaks against (the same on every run and every copy), not the first by name
                    var rated = exact.Select(b => new KeyValuePair<BlueprintUnit, string>(b, Unsuitable(b))).ToList();
                    rated.Sort((x, y) => Spawnwatch.Compare(x.Value == null, Spawnwatch.Extras(ComponentNames(x.Key)), x.Key.name, x.Key.AssetGuid, y.Value == null, Spawnwatch.Extras(ComponentNames(y.Key)), y.Key.name, y.Key.AssetGuid));
                    int poor = rated.Count(r => r.Value != null);
                    LastChoice = "chosen among " + rated.Count + " vendor blueprint(s) as the plainest (" + Spawnwatch.Extras(ComponentNames(rated[0].Key)) + " other component(s)); " + poor + " passed over"
                        + (rated[0].Value != null ? "; none is free of doubt, this one: " + rated[0].Value : "");
                    return rated[0].Key;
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
                if (vendorsOnly)   // #179: in the order `spawn vendor` chooses (plainest first)
                    found.Sort((x, y) => Spawnwatch.Compare(Unsuitable(x) == null, Spawnwatch.Extras(ComponentNames(x)), x.name, x.AssetGuid, Unsuitable(y) == null, Spawnwatch.Extras(ComponentNames(y)), y.name, y.AssetGuid));
                return "ok: " + found.Count + (vendorsOnly ? " vendor" : "") + " unit blueprint(s) named like '" + part + "'" + (found.Count == 0 ? "" : ": "
                    + string.Join("; ", found.Take(15).Select(b => b.name + " " + b.AssetGuid + " " + (b.Faction != null ? b.Faction.name : "no-faction") + " cr" + b.CR
                        + (IsVendor(b, true) ? " own-stock" : IsVendor(b, false) ? " shared-stock" : "")
                        + (vendorsOnly ? " extras=" + Spawnwatch.Extras(ComponentNames(b)) + (Unsuitable(b) != null ? " (poor test unit: " + Unsuitable(b) + ")" : "") : "")).ToArray()) + (found.Count > 15 ? "; ..." : ""));
            }
        }

        /// <summary>spawn-stock: what the unit last spawned sells on this copy.</summary>
        string BotspawnStock(Session session)
        {
            if (_botspawnLastId == "") return "fail: nothing was spawned on this copy";
            UnitEntityData unit = FindUnit(_botspawnLastId);
            if (unit == null || !unit.IsInGame || BotspawnStateNow() != Spawnwatch.Here)
            {
                // #179: say which of "never entered (paused)", "switched out of the game" and "destroyed" it is
                string state = BotspawnStateNow();
                if (state == Spawnwatch.Waiting) return "skip: " + BotspawnWhy(state) + " (spawned unit " + _botspawnLastId + ")";
                if (state != Spawnwatch.Here && state != Spawnwatch.None) return "fail: " + BotspawnWhy(state) + " (spawned unit " + _botspawnLastId + ")";
                if (unit == null) return "fail: the spawned unit " + _botspawnLastId + " is not in this area";
            }
            if (VendorPart(unit) == null) return "skip: " + unit.CharacterName + " (" + unit.Blueprint.name + ") is not a vendor";
            Dictionary<string, int> counts = VendorCounts(unit, true);
            var shown = counts.OrderBy(kv => kv.Key, StringComparer.Ordinal).Take(12).Select(kv => kv.Value + " x " + VendorBlueprintName(kv.Key)).ToArray();
            return "ok: " + unit.CharacterName + " (" + unit.Blueprint.name + ") on the " + session.Mode.ToString().ToLowerInvariant() + ": " + counts.Count + " kind(s), " + counts.Values.Sum()
                + " item(s), fingerprint " + VendorFingerprint(counts) + (shown.Length > 0 ? "; " + string.Join(", ", shown) + (counts.Count > shown.Length ? ", ..." : "") : "");
        }

        // ---------------------------------------------------------------- #179: where the spawned unit is, on every copy

        UnitEntityData _botspawnUnit;          // the unit last spawned on this copy (kept as an object: it may not be in the area)
        string _botspawnHostId = "", _botspawnArea = "", _botspawnState = "";
        float _botspawnMadeAt, _botspawnNextLook;
        readonly Dictionary<int, string> _botspawnPeers = new Dictionary<int, string>();   // player -> its last reported state for _botspawnHostId

        void BotspawnWatch(UnitEntityData made, string hostId)
        {
            _botspawnUnit = made; _botspawnHostId = hostId ?? ""; _botspawnArea = AreaId; _botspawnState = "";
            _botspawnMadeAt = Time.realtimeSinceStartup; _botspawnNextLook = 0f;
            _botspawnPeers.Clear();
            BotspawnLook(true);
        }

        /// <summary>This copy's state of its last spawned unit (Spawnwatch words).</summary>
        string BotspawnStateNow()
        {
            UnitEntityData u = _botspawnUnit;
            if (u == null || Game.Instance == null || AreaId != _botspawnArea) return Spawnwatch.None;
            bool inArea = false;
            foreach (UnitEntityData x in Game.Instance.State.Units) if (ReferenceEquals(x, u)) { inArea = true; break; }
            return Spawnwatch.State(true, ConfirmWaitingToEnter(u), inArea, u.IsInGame, u.Destroyed || u.ShouldBeDestroyed || u.ShouldFadeOutViewAndDestroy);
        }

        string BotspawnWhy(string state)
        {
            UnitEntityData u = _botspawnUnit;
            Game game = Game.Instance;
            string name = u == null ? "the unit" : u.CharacterName + " (" + (u.Blueprint != null ? u.Blueprint.name : "?") + ")";
            return Spawnwatch.Explain(state, name, ConfirmPaused, game != null ? game.CurrentMode.ToString() : "?", u != null && (u.Destroyed || u.ShouldBeDestroyed || u.ShouldFadeOutViewAndDestroy));
        }

        /// <summary>Looks at the spawned unit; on a change logs one line and tells the other copies.</summary>
        void BotspawnLook(bool tell)
        {
            if (_botspawnUnit == null) return;
            if (AreaId != _botspawnArea) { _botspawnUnit = null; _botspawnState = ""; _botspawnPeers.Clear(); return; }   // left the area: nothing to watch
            string now = BotspawnStateNow();
            bool changed = now != _botspawnState;
            if (changed)
            {
                string line = Spawnwatch.Change(_botspawnState, now, _botspawnHostId, BotspawnWhy(now), Time.realtimeSinceStartup - _botspawnMadeAt);
                if (line != null) Log("Co-op: test bot: " + line);
                _botspawnState = now;
            }
            if ((changed || tell) && Session != null && Session.Mode != SessionMode.Offline && _botspawnHostId != "")
                Session.SendGame("botspawn.state", new Dictionary<string, string> { { "id", _botspawnHostId }, { "state", now } });
        }

        /// <summary>Called from the game tick (one line there). Nothing to do unless this copy's bot spawned a unit.</summary>
        void BotspawnTick()
        {
            if (_botspawnUnit == null) return;
            float t = Time.realtimeSinceStartup;
            if (t < _botspawnNextLook) return;
            _botspawnNextLook = t + 1f;
            BotspawnLook(false);
        }

        /// <summary>Another copy says where the unit is there. Kept only for the unit this copy watches.</summary>
        void OnBotspawnState(Dictionary<string, string> v, int fromPlayer)
        {
            if (_botspawnUnit == null || Value(v, "id") != _botspawnHostId) return;
            string state = Value(v, "state"), before;
            _botspawnPeers.TryGetValue(fromPlayer, out before);
            _botspawnPeers[fromPlayer] = state;
            if (before == state || Session == null) return;
            bool hereNow = _botspawnState == Spawnwatch.Here || _botspawnState == Spawnwatch.Waiting;
            if ((state == Spawnwatch.Gone || state == Spawnwatch.Hidden) && hereNow)
                Log("Co-op: test bot: the spawned unit " + _botspawnHostId + " is " + state + " on " + (fromPlayer == Session.HostId ? "the host" : "player " + fromPlayer) + "'s copy but " + _botspawnState + " on this one (on one copy only)");
        }

        /// <summary>spawn-check: where the unit last spawned is, here and on the other copies.</summary>
        string BotspawnCheck(Session session)
        {
            if (_botspawnLastId == "" || _botspawnUnit == null) return "fail: state none: nothing was spawned on this copy in this area";
            BotspawnLook(true);   // the others hear this copy's state now, for their own spawn-check
            string me = session.Mode == SessionMode.Host ? "the host" : session.Mode == SessionMode.Client ? "this client" : "this copy";
            var others = new List<KeyValuePair<string, string>>();
            foreach (var kv in _botspawnPeers) others.Add(new KeyValuePair<string, string>(kv.Key == Session.HostId ? "the host" : "player " + kv.Key, kv.Value));
            return Spawnwatch.Check(me, _botspawnState, BotspawnWhy(_botspawnState), others);
        }

        /// <summary>For the vendor search's "no vendor" answer: a spawned unit that is made but not in the game explains itself.</summary>
        string BotspawnNote()
        {
            string state = BotspawnStateNow();
            return state == Spawnwatch.None || state == Spawnwatch.Here ? "" : "; the bot's spawned unit: " + BotspawnWhy(state);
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

            if (AreaId != _aliasArea) { _aliasToLocal.Clear(); _aliasToHost.Clear(); _aliasMadeAt.Clear(); _aliasArea = AreaId; }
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
            // #435: made a few per frame (GameBridge.Spawnpace.cs), not all sixty of a crowd in this message's frame
            if (SpawnpaceAdd(Value(v, "id"), new PaceItem { Bot = v })) return;
            BotspawnMakeNow(v);
        }

        /// <summary>Client: make the host's test unit now (from the pacer, or at once with switch "spawnpace" off).</summary>
        bool BotspawnMakeNow(Dictionary<string, string> v)
        {
            if (Session == null || Session.Mode != SessionMode.Client || !InGame) return false;
            if (Value(v, "area") != AreaId) return false;
            string hostId = Value(v, "id");
            if (hostId == "" || _aliasToLocal.ContainsKey(hostId) || Game.Instance.State.Units.Any(u => u.UniqueId == hostId) || !ConfirmFirstSummonSeen(hostId)) return false;
            var bp = ResourcesLibrary.TryGetBlueprint<BlueprintUnit>(Value(v, "bp"));
            if (bp == null) { Log("Co-op: test bot: the host spawned " + Value(v, "bp") + " (" + hostId + ") but this copy lacks that blueprint"); return false; }
            if (LoadingProcess.Instance.IsLoadingInProcess) { Log("Co-op: test bot: the host spawned " + bp.name + " while this copy was loading; not made here"); return false; }
            var inv = CultureInfo.InvariantCulture;
            float x, y, z;
            if (!float.TryParse(Value(v, "x"), NumberStyles.Float, inv, out x) | !float.TryParse(Value(v, "y"), NumberStyles.Float, inv, out y) | !float.TryParse(Value(v, "z"), NumberStyles.Float, inv, out z))
            { Log("Co-op: test bot: the host's spawn of " + bp.name + " came without a position; not made here"); return false; }

            string why;
            UnitEntityData made = MakeHostUnit(hostId, bp, new Vector3(x, y, z), Value(v, "side"), out why);
            if (made == null) { Log("Co-op: test bot: " + why); return false; }
            int hpRaise;   // the host's "hp <n>" raise (absent from an older host: 0)
            if (int.TryParse(Value(v, "hpraise"), NumberStyles.Integer, inv, out hpRaise) && hpRaise > 0) made.Descriptor.Stats.HitPoints.BaseValue += hpRaise;
            _botspawnPrevId = _botspawnLastId; _botspawnLastId = made.UniqueId; _botspawnMade++;
            BotspawnWatch(made, hostId);
            Log("Co-op: test bot: made the host's test unit " + bp.name + " (host id " + hostId + ", here " + made.UniqueId + ", side " + Value(v, "side") + (hpRaise > 0 ? ", base hit points +" + hpRaise.ToString(inv) + " as on the host" : "") + ")");
            return true;
        }
#else
        void BotspawnTick() { }
#endif
    }
}
