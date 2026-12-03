using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Issue #374 (switch "dlcimporthost"): DLC import offers and imports are the host's. No network.</summary>
static class DlcimportTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[dlcimport] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rule(); Wording(); State(); Offer(); Switch(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "DLCIMPORT PASSED" : "DLCIMPORT: " + failed + " FAILED");
        return failed;
    }

    static readonly Dlcimport.Step[] Steps = { Dlcimport.Step.Offer, Dlcimport.Step.Import, Dlcimport.Step.Decline };

    static void Rule()
    {
        Check(Steps.All(s => Dlcimport.Refuse(s, true, true, "Varnhold") != null), "a joined copy with the switch on skips the offer, the import and the decline");
        Check(Steps.All(s => Dlcimport.Refuse(s, false, true, "Varnhold") == null), "the host (or a copy playing alone) runs every step itself");
        Check(Steps.All(s => Dlcimport.Refuse(s, true, false, "Varnhold") == null), "with the switch off a joined copy runs the game's own steps, as before");
        Check(Dlcimport.Refuse(Dlcimport.Step.Offer, true, true, null) != null && Dlcimport.Refuse(Dlcimport.Step.Import, true, true, "") != null, "a DLC with no name is still refused on a joined copy");
    }

    static void Wording()
    {
        string offer = Dlcimport.Refuse(Dlcimport.Step.Offer, true, true, "Varnhold");
        Check(offer.StartsWith("the host decides DLC imports") && offer.Contains("Varnhold's Lot") && offer.Contains("its save brings"), "the offer line says the host decides, names Varnhold's Lot and that the host's save brings the import (\"its save\"): " + offer);
        Check(Steps.Select(s => Dlcimport.Refuse(s, true, true, "Varnhold")).Distinct().Count() == 3, "each step has its own line");
        Check(Steps.All(s => Dlcimport.Refuse(s, true, true, "Varnhold").Length + "Co-op: ".Length <= 160), "every line fits the warning line (160 characters with the prefix)");
        Check(Dlcimport.DlcName("Endless") == "Beneath the Stolen Lands" && Dlcimport.DlcName("Tieflings") == "Tieflings" && Dlcimport.DlcName(null) == "DLC", "DLC names for players");
        Check(Dlcimport.Key(Dlcimport.Step.Offer, "Varnhold") != Dlcimport.Key(Dlcimport.Step.Import, "Varnhold") && Dlcimport.Key(Dlcimport.Step.Offer, "Varnhold") != Dlcimport.Key(Dlcimport.Step.Offer, "Endless"), "one screen key per step and DLC");
        Check(Dlcimport.LineSeconds >= 60, "the offer line is not repeated at every area load");
    }

    static void State()
    {
        var a = new[] { new Dlcimport.Entry { Dlc = "Varnhold", Enabled = true, CanImport = true, Condition = false, Saves = 2 }, new Dlcimport.Entry { Dlc = "Endless", Enabled = false } };
        string one = Dlcimport.State(new[] { "Varnhold" }, a);
        string two = Dlcimport.State(new List<string> { "Varnhold" }, a.Reverse());
        Check(one == two, "the state text does not depend on the order the game lists DLC in");
        Check(one == "imported Varnhold Endless:off,cannot,nocond,saves=? Varnhold:on,can,nocond,saves=2", "the state text: " + one);
        Check(Dlcimport.State(null, null) == "imported -", "nothing imported, no DLC: imported -");
    }

    static void Offer()
    {
        var e = new Dlcimport.Entry { Dlc = "Varnhold", Enabled = true, CanImport = true, Condition = true, Saves = 1 };
        Check(Dlcimport.WouldOffer(e, false, false), "a DLC that is on, importable, its condition met and with a save would be offered");
        Check(!Dlcimport.WouldOffer(e, true, false) && !Dlcimport.WouldOffer(e, false, true), "not when already imported (or declined) or while playing that DLC's campaign");
        Check(!Dlcimport.WouldOffer(new Dlcimport.Entry { Dlc = "Varnhold", Enabled = true, CanImport = true, Condition = true, Saves = 0 }, false, false), "not without a save of that DLC on this copy");
        Check(!Dlcimport.WouldOffer(new Dlcimport.Entry { Dlc = "Varnhold", Enabled = false, CanImport = true, Condition = true, Saves = 1 }, false, false), "not without the DLC");
    }

    static void Switch()
    {
        var f = FeatureSwitches.All.FirstOrDefault(x => x.Name == FeatureSwitches.DlcImportHost);
        Check(f != null && f.On && !f.OptIn, "the switch dlcimporthost is on by default");
        Check(new[] { "DlcOfferPrefix", "DlcDoImportPrefix", "DlcCancelImportPrefix" }.All(p => HookOwners.Patches[p] == FeatureSwitches.DlcImportHost), "its three patches belong to it");
    }
}
