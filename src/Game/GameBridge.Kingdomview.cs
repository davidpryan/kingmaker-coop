using System;
using Kingmaker;
using KingmakerCoop.Net;
#if !COOP_STUBS
using Kingmaker.Kingdom;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "kingdomview" part (#269). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // Player 2 may open the kingdom screen on their own copy and look; every change there is refused (OnKingdomAction).
    // Three changes were not hooked and are now (src/Main.cs, kingdom block; 2.1.7b, member lists and IL):
    // - KingdomRegionUIView.StartClaimProject() (UI only; it starts the region's claim event with
    //   KingdomTimelineManager.StartEventInRegion and keeps the event it returns);
    // - KingdomEventUIView.UnignoreTask(bool) (UI only: KingdomUIEventWindowFooter.OnUnignore and the console view
    //   model; it calls KingdomTimelineManager.StartEventTask, then sets KingdomEvent.IgnoredOn and the history entry's
    //   WasIgnored, so the UI method is refused, not StartEventTask, which the kingdom's day and Resolve also call);
    // - SettlementState.set_Name(string) (KingdomNameDialogue.OnOkClick and the console rename; also RegionState's
    //   constructor and FoundSettlement, so it is refused only in the kingdom screen and outside a loading process).
    // When a joined copy goes into the kingdom screen, one line says it is view only.
    public partial class GameBridge
    {
        bool _kingdomViewWas;
#if COOP_STUBS
        static bool KingdomScreenOpen { get { return false; } }
#endif
        /// <summary>#269: times the view-only line was offered on this copy.</summary>
        public int KingdomViewsShown;

        /// <summary>Every frame: a joined copy that has just gone into the kingdom screen by itself is told it is view only.</summary>
        void KingdomViewTick(Session session)
        {
            bool open = session != null && session.Mode == SessionMode.Client && session.Welcomed && InGame && KingdomScreenOpen;
            if (open && !_kingdomViewWas)
            {
                SessionPhase phase = session.Phase;
                if (phase != SessionPhase.LoadingHostSave && phase != SessionPhase.ReceivingSave)
                {
                    KingdomViewsShown++;
                    Log("Co-op: the kingdom screen on this copy is view only (the host's kingdom as of its last save; only the host changes it)");
                    LocalRefuseShow("kingdom-view", LocalRefusals.KingdomViewLine, LocalRefusals.KingdomViewSeconds);
                }
            }
            _kingdomViewWas = open;
        }

#if !COOP_STUBS
        /// <summary>
        /// Bot (client, #269): "kingdom-try claim|unignore|rename". claim and unignore call the hooked UI method on an
        /// empty view object: the hook must refuse it before the body runs (the body, if it ran, would stop at the first
        /// missing field and change nothing). rename renames the first settlement, in the kingdom screen only.
        /// "ok: refused" when the refusal counter went up; "fail: ..." when it did not.
        /// </summary>
        string KingdomviewBotAction(string[] w, Session session)
        {
            if (w[0] != "kingdom-try") return null;
            if (session == null || session.Mode != SessionMode.Client || !session.Welcomed) return "fail: kingdom-try is for a joined client";
            if (w.Length < 2) return "fail: kingdom-try claim|unignore|rename|screen";
            if (!KingdomState.Founded) return "skip: no kingdom founded on this copy";
            // "kingdom-try screen": for "retry" after "C kingdom-enter view": ok once this copy is in the kingdom screens
            if (w[1] == "screen") return KingdomScreenOpen ? "ok: in the kingdom screens (" + AreaId + ")" : "fail: not yet in the kingdom screens (mode " + Game.Instance.CurrentMode + ")";
            int before = KingdomActionsCancelled;
            string what = w[1];
            try
            {
                if (what == "claim")
                {
                    var view = (Kingmaker.Kingdom.UI.KingdomRegionUIView)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Kingmaker.Kingdom.UI.KingdomRegionUIView));
                    try { view.StartClaimProject(); } catch (NullReferenceException) { }
                }
                else if (what == "unignore")
                {
                    var view = (Kingmaker.Kingdom.UI.KingdomEventUIView)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Kingmaker.Kingdom.UI.KingdomEventUIView));
                    try { view.UnignoreTask(true); } catch (NullReferenceException) { }
                }
                else if (what == "rename")
                {
                    if (!KingdomScreenOpen) return "skip: a settlement's name is refused only in the kingdom screen (this copy is in mode " + Game.Instance.CurrentMode + ")";
                    Kingmaker.Kingdom.Settlements.SettlementState s = null;
                    foreach (RegionState r in KingdomState.Instance.Regions)
                        if (r != null && r.Settlement != null) { s = r.Settlement; break; }
                    if (s == null) return "skip: no settlement in this kingdom";
                    string old = s.Name;
                    s.Name = (old ?? "") + " test";
                    if (s.Name != old) { s.Name = old; return "fail: the settlement's name changed here (put back)"; }
                }
                else return "fail: kingdom-try claim|unignore|rename";
            }
            catch (Exception ex) { return "fail: " + what + " threw " + ex.GetType().Name + ": " + ex.Message; }
            return KingdomActionsCancelled > before ? "ok: refused (" + what + "; refusals here " + KingdomActionsCancelled + ", view-only lines " + KingdomViewsShown + ")"
                : "fail: " + what + " was not refused (no refusal counted)";
        }
#else
        string KingdomviewBotAction(string[] w, Session session) { return null; }
#endif
    }
}
