using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>
/// Thread "reward" (switch "rewardhost"): a conversation's reward runs on both copies; the joined copy must not report
/// it as a pick-up, or the host takes the same items and coins again from its loot. TCP ports 12961, 12962.
/// </summary>
static class RewardhostTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[rewardhost] " + what); if (!ok) failed++; }
    static void Spin(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { foreach (var x in s) x.Update(0.25f); Thread.Sleep(3); } }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); Thread.Sleep(3); } }

    public static int Run() {
        bool was = FeatureSwitches.On(FeatureSwitches.RewardHost);
        try { Rules(); Book(); Switch(); Flow(12961, false); Flow(12962, true); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.RewardHost, was); }
        Console.WriteLine(failed == 0 ? "REWARDHOST PASSED" : "REWARDHOST: " + failed + " FAILED");
        return failed;
    }

    static InventoryState Inv(long gold, params object[] items)
    {
        var s = new InventoryState { Gold = gold };
        for (int i = 0; i + 1 < items.Length; i += 2) s.Items[(string)items[i]] = (int)items[i + 1];
        return s;
    }

    static void Rules()
    {
        InventoryState g = Rewardhost.Gained(Inv(100, "potion", 3, "sword", 1), Inv(150, "potion", 4, "ring", 1));
        Check(g != null && g.Gold == 50 && g.Items.Count == 2 && g.Items["potion"] == 1 && g.Items["ring"] == 1 && g.Xp == 0, "a gain: more gold, more of a kind, a new kind; a kind that went away is no gain (" + Rewardhost.Describe(g) + ")");
        Check(Rewardhost.Gained(Inv(100, "potion", 3), Inv(60, "potion", 2)) == null, "only losses: nothing gained");
        Check(Rewardhost.Gained(Inv(100), Inv(100)) == null && Rewardhost.Gained(null, Inv(5)) == null && Rewardhost.Gained(Inv(5), null) == null, "nothing changed or nothing measured: null");
        Check(Rewardhost.Gained(Inv(0), Inv(Rewardhost.MaxGold + 1, "x", Rewardhost.MaxItems + 1)) == null, "a gain too big to be one action list's is not believed");

        var picked = Inv(70, "ring", 1, "gem", 2, "potion", 1);
        int items; long gold;
        Rewardhost.Discount(picked, Inv(50, "ring", 1, "potion", 3, "scroll", 1), out items, out gold);
        Check(items == 2 && gold == 50 && picked.Gold == 20 && picked.Items.Count == 1 && picked.Items["gem"] == 2, "a pick-up report loses the scripted part only; a real pick-up beside it stays (" + Rewardhost.Describe(picked) + ")");
        picked = Inv(30);
        Rewardhost.Discount(picked, Inv(50), out items, out gold);
        Check(picked.Gold == 0 && gold == 30 && items == 0, "never below zero");
        Rewardhost.Discount(null, Inv(5), out items, out gold);
        Check(items == 0 && gold == 0, "no report: nothing");
        Check(Rewardhost.Describe(Inv(5, "b", 1, "a", 2)) == "2 x a, 1 x b, gold 5" && Rewardhost.Describe(null) == "nothing", "the log text");
    }

    static void Book()
    {
        var b = new RewardBook();
        Check(b.Take(0) == null, "an empty book gives nothing");
        b.Note(Inv(10, "ring", 1), 1); b.Note(Inv(5, "ring", 2), 2);
        InventoryState t = b.Take(3);
        Check(t != null && t.Gold == 15 && t.Items["ring"] == 3 && b.Noted == 2, "gains since the last tick add up");
        Check(b.Take(3) == null, "taken once only");
        b.Note(Inv(10), 10);
        Check(b.Take(10 + RewardBook.MaxAgeSeconds + 1) == null && b.Take(100) == null, "a gain the belongings tick did not see in time is dropped");
        b.Kept(2, 10); b.Kept(0, 0);
        Check(b.ItemsKept == 2 && b.GoldKept == 10 && b.Reports == 1 && b.Line().Contains("scripted gains 3") && b.Line().Contains("2 item(s), gold 10"), "counters (" + b.Line() + ")");
        b.Reset();
        Check(b.Noted == 0 && b.ItemsKept == 0 && b.GoldKept == 0 && b.Reports == 0, "reset");
    }

    static void Switch()
    {
        var info = FeatureSwitches.Find(FeatureSwitches.RewardHost);
        Check(info != null && info.On && !info.OptIn && info.Side == "client", "the switch 'rewardhost' exists, on by default, joined copy only");
        Check(HookOwners.Patches["RewardListPrefix"] == FeatureSwitches.RewardHost && HookOwners.Patches["RewardListPostfix"] == FeatureSwitches.RewardHost, "its hooks belong to it");
    }

    static int Count(FakeGame g, string id) { int n; g.Inv.Items.TryGetValue(id, out n); return n; }

    /// <summary>The host and the joined copy each run the same conversation reward: +50 gold and a ring. The host's area has
    /// a ring and 50 coins lying in a container.</summary>
    static void Flow(int port, bool on)
    {
        FeatureSwitches.Set(FeatureSwitches.RewardHost, on);
        string tag = on ? "switch on: " : "switch off: ";
        var hg = new FakeGame("rw-host" + port); var cg = new FakeGame("rw-c" + port);
        var host = new Session(hg); var c = new Session(cg);
        try
        {
            host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
            Until(() => c.Welcomed, 20, host, c);
            Spin(3, host, c);
            hg.Chest["ring"] = 1; hg.ChestGold = 50;
            Check(c.Welcomed && cg.Inv.Gold == 100 && hg.Inv.Gold == 100 && Count(hg, "ring") == 0, tag + "joined, the same belongings on both copies");

            // the conversation: the host runs its reward first, the joined copy a moment later (it plays the host's answers)
            hg.Inv.Gold += 50; hg.Inv.Items["ring"] = Count(hg, "ring") + 1;
            Spin(0.25, host, c);
            InventoryState before = cg.GetInventory();
            cg.Inv.Gold += 50; cg.Inv.Items["ring"] = Count(cg, "ring") + 1;
            c.NoteScriptedGain(Rewardhost.Gained(before, cg.GetInventory()));   // what the game part's ActionList hook does
            Spin(8, host, c);

            if (!on)
            {
                Check(hg.Inv.Gold == 200 && Count(hg, "ring") == 2 && hg.ChestGold == 0 && hg.Chest["ring"] == 0,
                    tag + "the reward counts twice: the host takes the joined copy's reward again from its loot (gold " + hg.Inv.Gold + ", rings " + Count(hg, "ring") + ", chest gold " + hg.ChestGold + ")");
                Check(cg.Inv.Gold == 200 && Count(cg, "ring") == 2, tag + "and the joined copy gets the doubled totals too (gold " + cg.Inv.Gold + ", rings " + Count(cg, "ring") + ")");
                Check(hg.Logs.Any(l => l.StartsWith("Gold from Cleo: 50 -> found 50")), "the host's log shows the take");
                return;
            }

            Check(hg.Inv.Gold == 150 && Count(hg, "ring") == 1 && hg.ChestGold == 50 && hg.Chest["ring"] == 1,
                tag + "the host has the reward once and its loot is untouched (gold " + hg.Inv.Gold + ", rings " + Count(hg, "ring") + ", chest gold " + hg.ChestGold + ")");
            Check(cg.Inv.Gold == 150 && Count(cg, "ring") == 1, tag + "the joined copy has the same totals (gold " + cg.Inv.Gold + ", rings " + Count(cg, "ring") + ")");
            Check(!hg.Logs.Any(l => l.StartsWith("Gold from Cleo") || l.StartsWith("Loot from Cleo")) && cg.Logs.Any(l => l.Contains("not asked of the host's loot")), tag + "no take was asked; the joined copy says why");
            Check(c.Rewards.Noted == 1 && c.Rewards.ItemsKept == 1 && c.Rewards.GoldKept == 50, tag + "counted (" + c.Rewards.Line() + ")");

            // the host's totals came first this time: the joined copy's own run is a surplus for a few seconds, then the host's figure
            hg.Inv.Gold += 30; Spin(3, host, c);
            Check(cg.Inv.Gold == 180, tag + "the host's next reward reaches the joined copy through the totals (" + cg.Inv.Gold + ")");
            before = cg.GetInventory(); cg.Inv.Gold += 30; c.NoteScriptedGain(Rewardhost.Gained(before, cg.GetInventory()));
            Spin(8, host, c);
            Check(hg.Inv.Gold == 180 && hg.ChestGold == 50 && cg.Inv.Gold == 180, tag + "a late run here is not reported and settles to the host's figure (host " + hg.Inv.Gold + ", here " + cg.Inv.Gold + ")");

            // a real pick-up in the same second as a scripted gain is still reported
            hg.Chest["gem"] = 2; hg.Inv.Items["scroll"] = 1;
            before = cg.GetInventory();
            cg.Inv.Items["scroll"] = 1; c.NoteScriptedGain(Rewardhost.Gained(before, cg.GetInventory()));
            cg.Inv.Items["gem"] = 2;
            Spin(6, host, c);
            Check(Count(hg, "gem") == 2 && hg.Chest["gem"] == 0 && Count(hg, "scroll") == 1 && Count(cg, "gem") == 2 && Count(cg, "scroll") == 1 && hg.Chest["ring"] == 1,
                tag + "the loot picked up here beside it is taken from the host's chest as before; the scripted scroll is not looked for");

            // a scripted gain noted on the host does nothing
            host.NoteScriptedGain(Inv(5, "ring", 1));
            Check(host.Rewards.Noted == 0, tag + "the host notes nothing");
        }
        finally { c.Stop(); host.Stop(); }
    }
}
