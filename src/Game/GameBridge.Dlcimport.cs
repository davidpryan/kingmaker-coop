using System;
using System.Collections.Generic;
using KingmakerCoop.Net;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.PubSubSystem;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "dlcimport" part (issue #374, switch "dlcimporthost", default on, side client). Game-facing
    // code lives in src/Game/ and src/Main.cs; the rule and the wording are in the game-free src/Dlcimport.cs.
    //
    // What the game does (2.1.7b, read from IL):
    // - In play: Game.AreaLoadingComplete (its only caller) runs Game.MaybeSuggestDLCImport after every area load. Per
    //   DLC it skips the running campaign and those in Player.ImportedCampaignSaves, needs DlcData.Enabled,
    //   ImportIntoMainCampaign.CanImport and ImportCondition.Check, then DlcSaveImporter.GetBestSaveForDLC(dlc) (this
    //   copy's save list); with any save it raises ICampaignImportHandler.HandleImportFromDLC(dlc, saves). On PC the
    //   handler is SaveInjectorInGameViewModel (it opens the import window); the console UI's InGameUiStaticPartContext
    //   implements it too. The window's Accept runs DlcImportSettings.DoImport(save) (ImportedCampaignSaves.Add,
    //   DlcSaveImporter.ImportPlayerState, summon pool, SpawnedUnitData, OnImport actions); Decline runs CancelImport
    //   (ImportedCampaignSaves.Add only).
    // - From the main menu: only when a new game starts. Character creation's SaveInjectorCharGenViewModel offers
    //   importing a main-campaign save into a DLC campaign (ImportFromMainCampaign) and stores it in Game.ImportSave;
    //   Game.LoadNewGame then runs ImportFromMainCampaign.DoImport, or DlcSaveImporter.ImportDLC3Save for Beneath the
    //   Stolen Lands. A joined copy never starts a new game in co-op (it loads the host's saves); DoImport is refused
    //   on a joined copy from that path too, ImportDLC3Save is not touched.
    // - The story action ImportSaveFromDLCCampaign.RunAction imports from this copy's best save without a window. Not
    //   changed here (issue #374 step 2, left open).
    //
    // With the switch on, a joined copy: skips the handler (no window; one line on screen and in the log per DLC in
    // Dlcimport.LineSeconds), and skips DoImport and CancelImport (one line each), so ImportedCampaignSaves, the
    // imported character and the flags stay the host's. The host and a copy playing alone are not touched.
    // Hooks: SaveInjectorInGameViewModel.HandleImportFromDLC(DlcType dlc, List<SaveInfo> saves),
    // InGameUiStaticPartContext.HandleImportFromDLC(DlcType dlc, List<SaveInfo> possibleSaves) (quiet if missing),
    // DlcRoot.DlcImportSettings.DoImport(SaveInfo save), DlcRoot.DlcImportSettings.CancelImport(). No reflection lookups.
    public partial class GameBridge
    {
        int _dlcimportOffers, _dlcimportImports, _dlcimportDeclines;

        /// <summary>From the hooks: false skips the game's step on this copy (see the top of this file).</summary>
        public bool DlcimportAllow(Dlcimport.Step step, string dlc)
        {
            Session session = Session;
            bool joined = session != null && session.Mode == SessionMode.Client && session.Welcomed;
            string why = Dlcimport.Refuse(step, joined, FeatureSwitches.On(FeatureSwitches.DlcImportHost), dlc);
            if (why == null) return true;
            if (step == Dlcimport.Step.Offer) _dlcimportOffers++;
            else if (step == Dlcimport.Step.Import) _dlcimportImports++;
            else _dlcimportDeclines++;
            Once(Dlcimport.Key(step, dlc), "Co-op: " + why + " (first time)");
            LocalRefuseShow(Dlcimport.Key(step, dlc), why, Dlcimport.LineSeconds);
            return false;
        }

#if !COOP_STUBS
        /// <summary>
        /// Test-bot actions (in a game):
        ///   dlc-import-state     ok: imported &lt;list or -&gt; &lt;dlc&gt;:on|off,can|cannot,cond|nocond,saves=N ... | refused offers N imports N declines N
        ///                        (this copy's Player.ImportedCampaignSaves and, per DLC, what MaybeSuggestDLCImport checks)
        ///   dlc-import-offer [dlc]  joined copy only: raises the game's own import event (HandleImportFromDLC) with an
        ///                        empty save list, as MaybeSuggestDLCImport would; ok when the window was refused here
        /// </summary>
        string DlcimportBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "dlc-import-state" && w[0] != "dlc-import-offer")) return null;
            if (!InGame) return "fail: not in a game";
            string counts = " | refused offers " + _dlcimportOffers + " imports " + _dlcimportImports + " declines " + _dlcimportDeclines;
            if (w[0] == "dlc-import-state")
            {
                var imported = new List<string>();
                foreach (DlcType t in Game.Instance.Player.ImportedCampaignSaves) imported.Add(t.ToString());
                var entries = new List<Dlcimport.Entry>();
                foreach (DlcType t in Enum.GetValues(typeof(DlcType)))
                {
                    if (t == DlcType.None) continue;
                    var e = new Dlcimport.Entry { Dlc = t.ToString() };
                    try
                    {
                        DlcRoot.DlcData data = BlueprintRoot.Instance.DlcSettings.Get(t);
                        if (data == null) continue;
                        e.Enabled = data.Enabled;
                        DlcRoot.DlcImportSettings into = data.ImportIntoMainCampaign;
                        e.CanImport = into != null && into.CanImport;
                        e.Condition = into != null && (into.ImportCondition == null || into.ImportCondition.Check(null));
                        if (e.Enabled && e.CanImport) { List<SaveInfo> saves = DlcSaveImporter.GetBestSaveForDLC(t); e.Saves = saves == null ? 0 : saves.Count; }
                    }
                    catch (Exception ex) { Once("dlcimport-state-" + t, "Co-op: could not read the " + t + " import state: " + ex.Message); }
                    entries.Add(e);
                }
                return "ok: " + Dlcimport.State(imported, entries) + counts;
            }
            if (session == null || session.Mode != SessionMode.Client || !session.Welcomed) return "fail: dlc-import-offer is for a joined copy only (on the host it would open the game's import window)";
            if (!FeatureSwitches.On(FeatureSwitches.DlcImportHost)) return "skip: switch dlcimporthost is off here (the game's window would open)";
            DlcType dlc = DlcType.Varnhold;
            if (w.Length > 1)
                try { dlc = (DlcType)Enum.Parse(typeof(DlcType), w[1], true); }
                catch (Exception) { return "fail: no DLC " + w[1]; }
            int before = _dlcimportOffers;
            DlcimportRaise(dlc);
            return _dlcimportOffers > before ? "ok: the " + dlc + " import window was refused here" + counts : "fail: the " + dlc + " import event reached no hook (the window may be open)" + counts;
        }

        /// <summary>Raises the game's import event as Game.MaybeSuggestDLCImport does (an empty save list).</summary>
        static void DlcimportRaise(DlcType dlc)
        {
            var saves = new List<SaveInfo>();
            EventBus.RaiseEvent<ICampaignImportHandler>(h => h.HandleImportFromDLC(dlc, saves));   // captures dlc and saves: no class-level delegate cache
        }
#else
        string DlcimportBotAction(string[] w, Session session) { return null; }
#endif
    }
}
