// src/Switchmemory.cs: the bot's memory of the switches a scenario changed. Nightly run 2026-12-13 (chunk q70d844631015):
// "feature safe on" then "feature all on" in the switches scenario left every switch off on both copies for the rest of the
// chunk (time-weather-leg: weather "switch off"; toggles: the toggle never reached the host).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;

static class SwitchmemoryTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[switchmemory] " + what); if (!ok) failed++; }

    static string Set(string name, bool on) { FeatureInfo f = FeatureSwitches.Find(name); if (f == null) return "fail: none"; f.On = on; FeatureSwitches.Save(); return "ok"; }

    static int OffOwn() { return SwitchMemory.Snapshot().Count(kv => kv.Value != FeatureSwitches.Find(kv.Key).Default); }   // away from the default

    public static int Run()
    {
        failed = 0;
        string saved = FeatureSwitches.FilePath;
        try
        {
            string dir = TestTemp.New("switchmemory"); Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "switches.txt");
            FeatureSwitches.ResetToDefaults();
            FeatureSwitches.Load(file);
            int total = SwitchMemory.Snapshot().Count;
            Check(total == FeatureSwitches.All.Count + FeatureSwitches.OptIn.Count && OffOwn() == 0, "the snapshot holds every switch, opt-ins too, each at its default (" + total + ")");

            // the switches scenario on one copy: safe mode, all on, then the next scenario's begin puts them back
            var m = new SwitchMemory();
            Check(m.Remember("feature safe on".Split(' ')), "feature safe on is remembered");
            Check(m.Count == total, "every switch is remembered at its default (the \"#~\" lines of switches.txt): " + m.Count + " of " + total);
            FeatureSwitches.SetAll(false);
            m.Remember("feature all on".Split(' '));
            FeatureSwitches.SetAll(true);
            Check(OffOwn() > 0, "\"all on\" leaves the opt-ins off (" + OffOwn() + " off)");
            List<string> back = m.Restore(Set);
            Check(OffOwn() == 0 && FeatureSwitches.On(FeatureSwitches.Weather) && FeatureSwitches.On(FeatureSwitches.Toggles),
                "after the put-back every switch is at its default again, weather and toggles included (" + string.Join(", ", back.Take(3).ToArray()) + "...)");
            Check(m.Count == 0 && !File.Exists(FeatureSwitches.BeforePath), "the memory and switches.txt.before are cleared");
            Check(FeatureSwitches.Load(file).Contains("all on"), "switches.txt says all on when read again");

            // a player's own off switch stays off
            Set("glide", false);
            m.Remember("feature safe on".Split(' '));
            FeatureSwitches.SetAll(false);
            m.Remember("feature all on".Split(' '));
            FeatureSwitches.SetAll(true);
            m.Restore(Set);
            Check(!FeatureSwitches.Find("glide").On && OffOwn() == 1, "a switch that was off before the scenario is off again after it");

            // one switch
            Set("glide", true);
            Check(m.Remember("feature motion off".Split(' ')) && m.Count == 1 && m.Before["motion"], "feature <name> off remembers that switch only, as on");
            Set("motion", false);
            Check(m.Restore(Set).Count == 1 && FeatureSwitches.Find("motion").On, "and puts it back on");
            Check(!m.Remember("features".Split(' ')) && !m.Remember("feature glide maybe".Split(' ')) && m.Count == 0, "other steps are not remembered");
        }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        finally { FeatureSwitches.ResetToDefaults(); FeatureSwitches.FilePath = saved; }
        Console.WriteLine(failed == 0 ? "SWITCHMEMORY PASSED" : "SWITCHMEMORY " + failed + " FAILED");
        return failed;
    }
}
