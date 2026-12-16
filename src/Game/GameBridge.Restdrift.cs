using System;
using System.Collections.Generic;
using System.Linq;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Items;
using UnityEngine;
using CultureInfo = System.Globalization.CultureInfo;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "restdrift" part (switch "restdrift", follow-up of PR 800). The rules, the texts and the
    // plans are game-free in src/Restdrift.cs (tested in tests/RestdriftTest.cs); this file reads and writes the game.
    //
    // What rests and time skips change besides the clock was compared by nothing and left to the host's save that a skip
    // of more than 3 hours loads. Now three story keys compare it and the repair part (GameBridge.Repair.cs) lists them
    // as correctable in place; the host's detail is the whole state and a joined copy writes it here. No game action,
    // no event and no reward runs: every value written is a plain data field the game itself only reads later.
    // - story.encounters: Player.REManager (RandomEncounterManager). Its three serialized fields are private and written
    //   only by OnGlobalMapEncounterStarted / OnCampEncounterStarted with the copy's own clock; read by the chance
    //   getters (RandomEncountersController.RollTravelEncounter, RestController.TryRollRandomEncounter). Written here by
    //   reflection.
    // - story.camp: Player.Camping (CampingState): ExtraEncounters (public List<BlueprintCampingEncounter>, changed by
    //   the AddCampingEncounter / RemoveCampingEncounter actions, tried in order by TryRollRandomEncounter), KnownRecipes
    //   (public List<BlueprintCookingRecipe>, UnlockRecipe adds), PlayedBanters (public Dictionary<BlueprintBarkBanter,
    //   int>, read by BlueprintBarkBanter.CanBePlayed and the BarkBanterPlayed condition). Written in place.
    // - story.compstories: Player.CompanionStories (CompanionStoriesManager): private m_Stories (Dictionary<BlueprintUnit,
    //   List<BlueprintCompanionStory>>). CompanionStoriesManager.Unlock only adds the story to its companion's list
    //   (IL: no event, no action), so it is used for a missing one; one this copy has and the host lacks is taken out
    //   of the list by reflection.
    // - info.vendors (report only): Player.SharedVendorTables, private m_Dictionary (table -> ItemsCollection), read by
    //   reflection every 10 s. A joined copy takes the host's whole list when trading opens (GameBridge.Vendor.cs).
    //
    // Game members used (2.1.7b IL, read in the cloud 2026-12-08 with Mono.Cecil; nothing here has run in the game):
    // Player.REManager, Player.Camping, Player.CompanionStories, Player.SharedVendorTables (public fields/properties);
    // RandomEncounterManager.m_LastEncounterInRegionTime (Dictionary<RegionId, TimeSpan>), m_SecuenceOfNormalEncountersLength
    // (int), m_LastCampEncounterTime (TimeSpan); RegionId (byte enum); CampingState.ExtraEncounters, KnownRecipes,
    // PlayedBanters; CompanionStoriesManager.m_Stories, Unlock(BlueprintCompanionStory); BlueprintCompanionStory.Companion;
    // SharedVendorTables.m_Dictionary; ItemsCollection.Items; ResourcesLibrary.TryGetBlueprint<T>(guid).
    //
    // Bot actions:
    //   restdrift-print [expect-host]   this copy's three values (and the host's, on a joined copy) and the vendors note;
    //                                   expect-host (joined copy): fail unless the three story values are the host's
    //   restdrift-break <encounters|camp|stories>   change this copy only, so the state check has a difference to
    //                                   correct: the run of normal encounters +1 / a banter's count +1 (or the first
    //                                   recipe taken away) / the first unlocked companion story taken away
    public partial class GameBridge
    {
#if !COOP_STUBS
        readonly Restdrift.Absent _restAbsent = new Restdrift.Absent();
        string _restVendors = "";
        float _restVendorsAt = -100f;
        /// <summary>The private fields this part reads and writes, looked up the first time they are needed (a nested class,
        /// so a game build without one of these types fails only this part, never GameBridge's own static constructor).</summary>
        static class RestF
        {
            const System.Reflection.BindingFlags Flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            public static readonly System.Reflection.FieldInfo ReRegions = typeof(RandomEncounterManager).GetField("m_LastEncounterInRegionTime", Flags);
            public static readonly System.Reflection.FieldInfo ReSeq = typeof(RandomEncounterManager).GetField("m_SecuenceOfNormalEncountersLength", Flags);
            public static readonly System.Reflection.FieldInfo ReCamp = typeof(RandomEncounterManager).GetField("m_LastCampEncounterTime", Flags);
            public static readonly System.Reflection.FieldInfo Stories = typeof(Kingmaker.AreaLogic.QuestSystem.CompanionStoriesManager).GetField("m_Stories", Flags);
            public static readonly System.Reflection.FieldInfo VendorTables = typeof(Kingmaker.UnitLogic.Parts.SharedVendorTables).GetField("m_Dictionary", Flags);
        }

        /// <summary>The digest keys of this part. The story keys are made on every copy; the client's switch decides
        /// whether they count (FeatureSwitches.KeyOff).</summary>
        void RestdriftDigest(Dictionary<string, string> d)
        {
            if (Session == null || Session.Mode != SessionMode.Client) { if (_restAbsent.Count > 0) _restAbsent.Clear(); }
            Player player = Game.Instance != null ? Game.Instance.Player : null;
            if (player == null) return;
            try { Restdrift.Encounters e = RestEncounters(player); if (e != null) d[Restdrift.EncountersKey] = Restdrift.EncountersText(e); } catch (Exception) { }
            try { Restdrift.Camp c = RestCamp(player); if (c != null) d[Restdrift.CampKey] = Restdrift.CampText(_restAbsent.Fold(c)); } catch (Exception) { }
            try { d[Restdrift.StoriesKey] = Restdrift.StoriesText(_restAbsent.FoldStories(RestStories(player))); } catch (Exception) { }
            float now = Time.realtimeSinceStartup;
            if (now - _restVendorsAt > 10f) { _restVendorsAt = now; try { _restVendors = RestVendors(player); } catch (Exception) { _restVendors = ""; } }
            if (_restVendors != "") d[Restdrift.VendorsKey] = _restVendors;
        }

        static Restdrift.Encounters RestEncounters(Player player)
        {
            RandomEncounterManager re = player.REManager;
            if (re == null || RestF.ReRegions == null || RestF.ReSeq == null || RestF.ReCamp == null) return null;
            var e = new Restdrift.Encounters { Seq = (int)RestF.ReSeq.GetValue(re), CampTicks = ((TimeSpan)RestF.ReCamp.GetValue(re)).Ticks };
            var regions = RestF.ReRegions.GetValue(re) as Dictionary<Kingmaker.Kingdom.Blueprints.RegionId, TimeSpan>;
            if (regions != null) foreach (var kv in regions) e.Regions[(int)kv.Key] = kv.Value.Ticks;
            return e;
        }

        static Restdrift.Camp RestCamp(Player player)
        {
            Kingmaker.Controllers.Rest.State.CampingState camp = player.Camping;
            if (camp == null) return null;
            var c = new Restdrift.Camp();
            if (camp.ExtraEncounters != null) foreach (var b in camp.ExtraEncounters) if (b != null) c.Extra.Add(b.AssetGuid);
            if (camp.KnownRecipes != null) foreach (var b in camp.KnownRecipes) if (b != null) c.Recipes.Add(b.AssetGuid);
            if (camp.PlayedBanters != null) foreach (var kv in camp.PlayedBanters) if (kv.Key != null) c.Banters[kv.Key.AssetGuid] = kv.Value;
            return c;
        }

        static List<string> RestStories(Player player)
        {
            var list = new List<string>();
            var stories = player.CompanionStories != null && RestF.Stories != null ? RestF.Stories.GetValue(player.CompanionStories) as Dictionary<BlueprintUnit, List<BlueprintCompanionStory>> : null;
            if (stories == null) return list;
            foreach (var kv in stories) if (kv.Value != null) foreach (var s in kv.Value) if (s != null) list.Add(s.AssetGuid);
            return list;
        }

        static string RestVendors(Player player)
        {
            var tables = player.SharedVendorTables != null && RestF.VendorTables != null ? RestF.VendorTables.GetValue(player.SharedVendorTables) as Dictionary<Kingmaker.Blueprints.Items.BlueprintSharedVendorTable, ItemsCollection> : null;
            if (tables == null) return "";
            var list = new List<KeyValuePair<string, IEnumerable<KeyValuePair<string, int>>>>();
            foreach (var t in tables)
            {
                if (t.Key == null) continue;
                var items = new List<KeyValuePair<string, int>>();
                if (t.Value != null) foreach (ItemEntity i in t.Value.Items) if (i != null && i.Blueprint != null) items.Add(new KeyValuePair<string, int>(i.Blueprint.AssetGuid, i.Count));
                list.Add(new KeyValuePair<string, IEnumerable<KeyValuePair<string, int>>>(t.Key.AssetGuid, items));
            }
            return Restdrift.VendorsText(list);
        }

        /// <summary>Host: the repair detail for the keys of this part.</summary>
        void RestdriftDetail(ICollection<string> keys, Dictionary<string, string> d)
        {
            Player player = Game.Instance.Player;
            if (keys.Contains(Restdrift.EncountersKey)) Restdrift.PutEncounters(d, RestEncounters(player));
            if (keys.Contains(Restdrift.CampKey)) Restdrift.PutCamp(d, RestCamp(player));
            if (keys.Contains(Restdrift.StoriesKey)) Restdrift.PutStories(d, RestStories(player));
        }

        /// <summary>Client: make this copy's state for one key the host's. Null when done, else why not.</summary>
        string RepairRestdrift(string key, Dictionary<string, string> v)
        {
            if (!FeatureSwitches.On(FeatureSwitches.RestDrift)) return "switched off (restdrift)";
            Player player = Game.Instance.Player;
            string why;
            switch (key)
            {
                case Restdrift.EncountersKey:
                {
                    Restdrift.Encounters host = Restdrift.ReadEncounters(v, out why);
                    if (host == null) return why;
                    RandomEncounterManager re = player.REManager;
                    if (re == null || RestF.ReRegions == null || RestF.ReSeq == null || RestF.ReCamp == null) return "the encounter manager's fields are not in this game";
                    var regions = RestF.ReRegions.GetValue(re) as Dictionary<Kingmaker.Kingdom.Blueprints.RegionId, TimeSpan>;
                    if (regions == null) { regions = new Dictionary<Kingmaker.Kingdom.Blueprints.RegionId, TimeSpan>(); RestF.ReRegions.SetValue(re, regions); }
                    Restdrift.Encounters here = RestEncounters(player);
                    regions.Clear();
                    foreach (var kv in host.Regions) regions[(Kingmaker.Kingdom.Blueprints.RegionId)kv.Key] = TimeSpan.FromTicks(kv.Value);
                    RestF.ReSeq.SetValue(re, host.Seq);
                    RestF.ReCamp.SetValue(re, TimeSpan.FromTicks(host.CampTicks));
                    Log(Restdrift.Line(key, new[] { "run of normal encounters " + here.Seq + " -> " + host.Seq, "regions " + here.Regions.Count + " -> " + host.Regions.Count,
                        "last camp encounter at " + TimeSpan.FromTicks(host.CampTicks).TotalHours.ToString("0.0", CultureInfo.InvariantCulture) + " h" }, 0));
                    return null;
                }
                case Restdrift.CampKey:
                {
                    Restdrift.Camp host = Restdrift.ReadCamp(v, out why);
                    if (host == null) return why;
                    Kingmaker.Controllers.Rest.State.CampingState camp = player.Camping;
                    if (camp == null) return "this copy has no camping state";
                    Restdrift.Camp here = RestCamp(player);
                    var parts = new List<string>();
                    _restAbsent.Clear("enc"); _restAbsent.Clear("rec"); _restAbsent.Clear("ban");
                    Restdrift.ListPlan plan = Restdrift.PlanList(host.Extra, here.Extra);
                    if (!plan.Nothing || !host.Extra.SequenceEqual(here.Extra))
                    {
                        var list = new List<Kingmaker.Globalmap.Blueprints.BlueprintCampingEncounter>();
                        foreach (string g in host.Extra)
                        {
                            var bp = ResourcesLibrary.TryGetBlueprint<Kingmaker.Globalmap.Blueprints.BlueprintCampingEncounter>(g);
                            if (bp == null) _restAbsent.Note("enc", g); else list.Add(bp);
                        }
                        camp.ExtraEncounters.Clear(); camp.ExtraEncounters.AddRange(list);
                        parts.Add("camp encounters " + plan);
                    }
                    plan = Restdrift.PlanList(host.Recipes, here.Recipes);
                    if (!plan.Nothing)
                    {
                        var list = new List<Kingmaker.Controllers.Rest.Cooking.BlueprintCookingRecipe>();
                        foreach (string g in host.Recipes)
                        {
                            var bp = ResourcesLibrary.TryGetBlueprint<Kingmaker.Controllers.Rest.Cooking.BlueprintCookingRecipe>(g);
                            if (bp == null) _restAbsent.Note("rec", g); else list.Add(bp);
                        }
                        camp.KnownRecipes.Clear(); camp.KnownRecipes.AddRange(list);
                        parts.Add("recipes " + plan);
                    }
                    if (!host.Banters.SequenceEqual(here.Banters))
                    {
                        int changed = host.Banters.Count(kv => { int n; return !here.Banters.TryGetValue(kv.Key, out n) || n != kv.Value; }) + here.Banters.Keys.Count(k => !host.Banters.ContainsKey(k));
                        camp.PlayedBanters.Clear();
                        foreach (var kv in host.Banters)
                        {
                            var bp = ResourcesLibrary.TryGetBlueprint<Kingmaker.BarkBanters.BlueprintBarkBanter>(kv.Key);
                            if (bp == null) _restAbsent.Note("ban", kv.Key, kv.Value); else camp.PlayedBanters[bp] = kv.Value;
                        }
                        parts.Add("banters played " + changed + " changed");
                    }
                    Log(Restdrift.Line(key, parts, _restAbsent.Of("enc").Count() + _restAbsent.Of("rec").Count() + _restAbsent.Of("ban").Count()));
                    return null;
                }
                case Restdrift.StoriesKey:
                {
                    List<string> host = Restdrift.ReadStories(v, out why);
                    if (host == null) return why;
                    var stories = player.CompanionStories != null && RestF.Stories != null ? RestF.Stories.GetValue(player.CompanionStories) as Dictionary<BlueprintUnit, List<BlueprintCompanionStory>> : null;
                    if (stories == null) return "the companion stories' list is not in this game";
                    _restAbsent.Clear("story");
                    Restdrift.ListPlan plan = Restdrift.PlanList(host, RestStories(player));
                    foreach (string g in plan.Remove)
                        foreach (var list in stories.Values) if (list != null) list.RemoveAll(s => s != null && s.AssetGuid == g);
                    foreach (string g in plan.Add)
                    {
                        var bp = ResourcesLibrary.TryGetBlueprint<BlueprintCompanionStory>(g);
                        if (bp == null || bp.Companion == null) { _restAbsent.Note("story", g); continue; }
                        player.CompanionStories.Unlock(bp);   // adds to the companion's list only (IL)
                    }
                    Log(Restdrift.Line(key, plan.Nothing ? null : new[] { "stories " + plan }, _restAbsent.Of("story").Count()));
                    return null;
                }
                default: return "not a key of this part";
            }
        }

        string BotRestdrift(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "restdrift-print" && w[0] != "restdrift-break")) return null;
            if (!InGame || Game.Instance.Player == null) return "fail: not in the game";
            Player player = Game.Instance.Player;
            if (w[0] == "restdrift-break")
            {
                string what = w.Length > 1 ? w[1] : "";
                if (what == "encounters")
                {
                    if (player.REManager == null || RestF.ReSeq == null) return "skip: no encounter manager here";
                    int seq = (int)RestF.ReSeq.GetValue(player.REManager);
                    RestF.ReSeq.SetValue(player.REManager, seq + 1);
                    return "ok: run of normal encounters " + seq + " -> " + (seq + 1) + " on this copy only";
                }
                if (what == "camp")
                {
                    var camp = player.Camping;
                    if (camp == null) return "skip: no camping state here";
                    if (camp.PlayedBanters != null && camp.PlayedBanters.Count > 0)
                    {
                        var first = camp.PlayedBanters.Keys.First();
                        camp.PlayedBanters[first] = camp.PlayedBanters[first] + 1;
                        return "ok: banter " + first.name + " played once more on this copy only";
                    }
                    if (camp.KnownRecipes != null && camp.KnownRecipes.Count > 0)
                    {
                        var r = camp.KnownRecipes[0]; camp.KnownRecipes.RemoveAt(0);
                        return "ok: recipe " + r.name + " forgotten on this copy only";
                    }
                    // PC job 2026-12-16 hollow68 (rest-drift): the early save had neither, and the skip ended the scenario. Then a
                    // recipe the host does not know is added here instead (the first cooking recipe by guid), the same kind of
                    // one-sided camp state the repair must take back.
                    if (camp.KnownRecipes != null)
                    {
                        Kingmaker.Controllers.Rest.Cooking.BlueprintCookingRecipe add = null;
                        foreach (Kingmaker.Controllers.Rest.Cooking.BlueprintCookingRecipe r in ResourcesLibrary.GetBlueprints<Kingmaker.Controllers.Rest.Cooking.BlueprintCookingRecipe>())
                            if (r != null && (add == null || string.CompareOrdinal(r.AssetGuid, add.AssetGuid) < 0)) add = r;
                        if (add != null) { camp.KnownRecipes.Add(add); return "ok: recipe " + add.name + " learnt on this copy only (none was known or played here)"; }
                    }
                    return "skip: no banter played and no recipe known here, nothing to change";
                }
                if (what == "stories")
                {
                    var stories = player.CompanionStories != null && RestF.Stories != null ? RestF.Stories.GetValue(player.CompanionStories) as Dictionary<BlueprintUnit, List<BlueprintCompanionStory>> : null;
                    if (stories != null)
                        foreach (var list in stories.Values)
                            if (list != null && list.Count > 0) { var s = list[0]; list.RemoveAt(0); return "ok: companion story " + s.name + " locked on this copy only"; }
                    // the same for stories: a story nobody has unlocked yet, on this copy only (first by guid)
                    if (stories != null)
                    {
                        BlueprintCompanionStory first = null;
                        foreach (BlueprintCompanionStory st in ResourcesLibrary.GetBlueprints<BlueprintCompanionStory>())
                            if (st != null && st.Companion != null && (first == null || string.CompareOrdinal(st.AssetGuid, first.AssetGuid) < 0)) first = st;
                        if (first != null)
                        {
                            List<BlueprintCompanionStory> list;
                            if (!stories.TryGetValue(first.Companion, out list) || list == null) { list = new List<BlueprintCompanionStory>(); stories[first.Companion] = list; }
                            list.Add(first);
                            return "ok: companion story " + first.name + " unlocked on this copy only (none was unlocked here)";
                        }
                    }
                    return "skip: no companion story unlocked here";
                }
                return "fail: restdrift-break <encounters|camp|stories>";
            }
            var d = new Dictionary<string, string>();
            _restVendorsAt = -100f;
            RestdriftDigest(d);
            Dictionary<string, string> host = session != null && session.Mode == SessionMode.Client ? session.LastHostDigest : null;
            var parts = new List<string>();
            foreach (string k in Restdrift.StoryKeys.Concat(new[] { Restdrift.VendorsKey }))
            {
                string mine, theirs = null;
                d.TryGetValue(k, out mine);
                if (host != null) host.TryGetValue(k, out theirs);
                parts.Add(k + "=[" + (mine ?? "") + "]" + (host != null ? " host=[" + (theirs ?? "") + "]" + (Restdrift.Same(k, theirs ?? "", mine ?? "") ? " same" : k == Restdrift.VendorsKey ? " differs (a note only)" : " DIFFERENT") : ""));
            }
            if (w.Length > 1 && w[1] == "expect-host")
            {
                if (host == null) return "fail: expect-host is for a joined copy that has the host's state check; " + string.Join("; ", parts.ToArray());
                if (parts.Any(p => p.EndsWith(" DIFFERENT"))) return "fail: not yet the host's: " + string.Join("; ", parts.ToArray());
            }
            return "ok: " + string.Join("; ", parts.ToArray()) + "; switch " + (FeatureSwitches.On(FeatureSwitches.RestDrift) ? "on" : "off") + (_restAbsent.Count > 0 ? "; " + _restAbsent.Count + " absent here" : "");
        }
#else
        void RestdriftDigest(Dictionary<string, string> d) { }
        void RestdriftDetail(ICollection<string> keys, Dictionary<string, string> d) { }
        string RepairRestdrift(string key, Dictionary<string, string> v) { return "no game"; }
        string BotRestdrift(string[] w, Session session) { return null; }
#endif
    }
}
