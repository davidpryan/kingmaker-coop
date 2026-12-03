using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Thread "clog" (issue #91, step 1 of #41): the host's combat results for a joined player's combat log. Game-free part; LifeRig, no ports.</summary>
static class ClogTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[clog] " + what); if (!ok) failed++; }

    public static int Run() {
        try { RoundTrip(); Queue(); Wording(); Floating(); Gate(); Message(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.Clog, true); FeatureSwitches.Set(FeatureSwitches.ClogQuiet, true); }
        Console.WriteLine(failed == 0 ? "CLOG PASSED" : "CLOG: " + failed + " FAILED");
        return failed;
    }

    static List<ClogEntry> Sample()
    {
        return new List<ClogEntry>
        {
            new ClogEntry { Kind = Clog.Attack, From = "amiri-id", To = "bandit-id", Roll = 17, Bonus = 6, Against = 15, Result = "hit" },
            new ClogEntry { Kind = Clog.Damage, From = "amiri-id", To = "bandit-id", Amount = 9 },
            new ClogEntry { Kind = Clog.Heal, From = "tristian-id", To = "amiri-id", Amount = 7 },
            new ClogEntry { Kind = Clog.Save, From = "bandit-id", Roll = 12, Bonus = 4, Against = 17, Result = "fail", Stat = "Reflex" },
            new ClogEntry { Kind = Clog.Skill, From = "valerie-id", Roll = 12, Bonus = 8, Against = 25, Result = "fail", Stat = "SkillThievery" },
            new ClogEntry { Kind = Clog.Attack, From = "bandit-id", To = "valerie-id", Roll = 5, Bonus = -2, Against = 24, Result = "miss" },
        };
    }

    static string Flat(ClogEntry e) { return e.Kind + "/" + e.From + "/" + e.To + "/" + e.Roll + "/" + e.Bonus + "/" + e.Against + "/" + e.Result + "/" + e.Amount + "/" + e.Stat; }

    static void RoundTrip()
    {
        List<ClogEntry> sent = Sample();
        string text = Clog.Encode(sent);
        int skipped;
        List<ClogEntry> got = Clog.Decode(text, out skipped);
        Check(skipped == 0 && got.Count == sent.Count && got.Select(Flat).SequenceEqual(sent.Select(Flat)), "a batch survives encode and decode, every field (" + text.Length + " characters for " + sent.Count + " entries)");
        Check(text.IndexOf("amiri-id", StringComparison.Ordinal) == text.LastIndexOf("amiri-id", StringComparison.Ordinal), "each unit id is in the batch once");

        var full = new List<ClogEntry>();
        for (int i = 0; i < Clog.Cap; i++) full.Add(new ClogEntry { Kind = Clog.Attack, From = "3f2a9c1e-7b4d-4e7a-9c55-0a1b2c3d4e5" + (i % 6), To = "9d8c7b6a-1f2e-4d3c-8b7a-6f5e4d3c2b1" + (i % 8), Roll = 20, Bonus = 25, Against = 38, Result = "concealment" });
        string big = Clog.Encode(full);
        Check(big.Length < 2000, "a full batch of " + Clog.Cap + " entries stays small (" + big.Length + " characters; four a second at most)");
        Check(Clog.Decode(big, out skipped).Count == Clog.Cap && skipped == 0, "and is read back whole");

        Check(Clog.Decode("", out skipped).Count == 0 && skipped == 0 && Clog.Decode(null, out skipped).Count == 0 && Clog.Decode("|", out skipped).Count == 0 && skipped == 0, "an empty batch is empty");
        got = Clog.Decode("a,b|A,0,1,17,6,15,hit,0,;Z,0,1,1,1,1,x,0,;D,0,1,0,0,0,,9,;A,0,7,1,1,1,hit,0,;D,0,x,0,0,0,,9,;short", out skipped);
        Check(got.Count == 2 && skipped == 4 && got[0].Kind == Clog.Attack && got[1].Kind == Clog.Damage && got[1].Amount == 9,
            "an entry of an unknown kind (a newer host), with a unit number outside the list or unreadable is skipped and counted; the rest is kept (" + got.Count + " kept, " + skipped + " skipped)");
        Check(Clog.Decode("no bar here", out skipped).Count == 0 && skipped == 1, "text that is not a batch gives nothing");
        got = Clog.Decode(Clog.Encode(new List<ClogEntry> { new ClogEntry { Kind = Clog.Skill, From = "a,b;c|d", Stat = "Skill,Lore;Nature|", Result = "pa,ss" } }), out skipped);
        Check(got.Count == 1 && skipped == 0 && got[0].From == "abcd" && got[0].Stat == "SkillLoreNature" && got[0].Result == "pass", "separators inside a value cannot break the batch");
        got = Clog.Decode(Clog.Encode(new List<ClogEntry> { new ClogEntry { Kind = Clog.Damage, To = "x", Amount = 3 } }), out skipped);
        Check(got.Count == 1 && got[0].From == "" && got[0].To == "x", "an entry without an initiator keeps it empty");
    }

    static void Queue()
    {
        var q = new ClogQueue();
        Check(q.Take(0) == null, "nothing waits: no batch");
        q.Add(new ClogEntry { Kind = Clog.Damage, To = "a", Amount = 1 });
        List<ClogEntry> b = q.Take(10.0);
        Check(b != null && b.Count == 1 && q.Waiting == 0 && q.Batches == 1, "one entry: one batch");
        q.Add(new ClogEntry { Kind = Clog.Damage, To = "a", Amount = 2 });
        Check(q.Take(10.1) == null && q.Waiting == 1, "the next batch waits until " + Clog.FlushSeconds + " s after the last");
        b = q.Take(10.0 + Clog.FlushSeconds);
        Check(b != null && b.Count == 1 && b[0].Amount == 2, "then it goes");

        for (int i = 1; i <= Clog.Cap + 15; i++) q.Add(new ClogEntry { Kind = Clog.Damage, To = "a", Amount = i });
        Check(q.Waiting == Clog.Cap && q.Drops == 15, "more than " + Clog.Cap + " waiting: the oldest are dropped and counted (" + q.Drops + ")");
        b = q.Take(20);
        Check(b != null && b.Count == Clog.Cap && b[0].Amount == 16 && b[Clog.Cap - 1].Amount == Clog.Cap + 15, "the batch holds the newest " + Clog.Cap + ", in order");
        Check(q.Added == Clog.Cap + 17 && q.Drops == 15, "the counts are for the whole run (added " + q.Added + ", dropped " + q.Drops + ")");

        q.Add(new ClogEntry { Kind = 'Z' }); q.Add(null);
        Check(q.Waiting == 0, "an entry of an unknown kind is not queued");
        q.Add(new ClogEntry { Kind = Clog.Heal, To = "a", Amount = 1 });
        q.Clear();
        Check(q.Waiting == 0 && q.Drops == 15 && q.Take(30) == null, "nobody joined any more: nothing waits, and that is not a drop");
    }

    static void Wording()
    {
        List<ClogEntry> s = Sample();
        Check(Clog.Line(s[0], "Amiri", "Bandit") == "Amiri hits Bandit (17+6=23 vs AC 15) - on the host", "attack, hit: " + Clog.Line(s[0], "Amiri", "Bandit"));
        Check(Clog.Line(s[1], "Amiri", "Bandit") == "Bandit takes 9 damage from Amiri - on the host", "damage: " + Clog.Line(s[1], "Amiri", "Bandit"));
        Check(Clog.Line(new ClogEntry { Kind = Clog.Damage, To = "b", Amount = 9 }, "", "Bandit") == "Bandit takes 9 damage - on the host", "damage without an initiator");
        Check(Clog.Line(s[2], "Tristian", "Amiri") == "Amiri is healed for 7 by Tristian - on the host", "healing: " + Clog.Line(s[2], "Tristian", "Amiri"));
        Check(Clog.Line(new ClogEntry { Kind = Clog.Heal, From = "a", To = "a", Amount = 4 }, "Amiri", "Amiri") == "Amiri is healed for 4 - on the host", "healing oneself");
        Check(Clog.Line(s[3], "Bandit", "") == "Bandit: Reflex save 12+4=16 vs DC 17, failed - on the host", "saving throw: " + Clog.Line(s[3], "Bandit", ""));
        Check(Clog.Line(s[4], "Valerie", "") == "Valerie: Thievery 12+8=20 vs DC 25, failed - on the host", "skill check: " + Clog.Line(s[4], "Valerie", ""));
        Check(Clog.Line(s[5], "Bandit", "Valerie") == "Bandit misses Valerie (5-2=3 vs AC 24) - on the host", "attack, miss with a penalty: " + Clog.Line(s[5], "Bandit", "Valerie"));
        Check(Clog.Line(new ClogEntry { Kind = Clog.Attack, Roll = 20, Bonus = 9, Against = 21, Result = "crit" }, "Amiri", "Bandit") == "Amiri critically hits Bandit (20+9=29 vs AC 21) - on the host", "attack, critical hit");
        Check(Clog.Line(new ClogEntry { Kind = Clog.Attack, Roll = 15, Bonus = 9, Against = 21, Result = "concealment" }, "Amiri", "Bandit") == "Amiri misses Bandit (15+9=24 vs AC 21, concealment) - on the host"
            && Clog.Line(new ClogEntry { Kind = Clog.Attack, Roll = 15, Bonus = 9, Against = 21, Result = "mirror" }, "Amiri", "Bandit").Contains(", a mirror image)")
            && Clog.Line(new ClogEntry { Kind = Clog.Attack, Roll = 15, Bonus = 9, Against = 21, Result = "parried" }, "Amiri", "Bandit").Contains(", parried)"), "a miss that is not the roll's says why");
        Check(Clog.Line(new ClogEntry { Kind = Clog.Attack, From = "x", To = "y", Roll = 3, Bonus = 1, Against = 12, Result = "miss" }, "", null) == "Someone misses someone (3+1=4 vs AC 12) - on the host", "a unit this copy does not know is 'someone'");
        Check(Clog.Line(new ClogEntry { Kind = Clog.Skill, Roll = 9, Bonus = 11, Against = 18, Result = "pass", Stat = "SkillLoreNature" }, "Linzi", "") == "Linzi: Lore Nature 9+11=20 vs DC 18, passed - on the host", "a passed check, a two-word skill");
        Check(Clog.StatName("SkillUseMagicDevice") == "Use Magic Device" && Clog.StatName("Fortitude") == "Fortitude" && Clog.StatName("SaveWill") == "Will" && Clog.StatName("") == "Check" && Clog.StatName("Skill") == "Skill", "skill and save names are made readable");
        var conc = new ClogEntry { Kind = Clog.Concentration, From = "linzi-id", Roll = 4, Bonus = 7, Against = 17, Result = "fail", Stat = "MagicMissile" };
        Check(Clog.Line(conc, "Linzi", "") == "Linzi: concentration 4+7=11 vs DC 17, failed: Magic Missile is lost - on the host", "#324 item 3: a failed concentration check names the lost spell (" + Clog.Line(conc, "Linzi", "") + ")");
        conc.Result = "pass"; conc.Roll = 15;
        Check(Clog.Line(conc, "Linzi", "") == "Linzi: concentration 15+7=22 vs DC 17, passed - on the host", "a passed one");
        int sk;
        var back = Clog.Decode(Clog.Encode(new List<ClogEntry> { conc }), out sk);
        Check(sk == 0 && back.Count == 1 && back[0].Kind == Clog.Concentration && back[0].Stat == "MagicMissile" && back[0].Against == 17, "a concentration entry survives the batch");
        Check(Clog.Line(new ClogEntry { Kind = 'Z' }, "a", "b") == null && Clog.Line(null, "a", "b") == null, "an unknown kind has no line");
        Check(s.All(e => Clog.Line(e, "A", "B").EndsWith(Clog.Suffix, StringComparison.Ordinal)), "every line says it is the host's");
    }

    /// <summary>Step 2 of #41: which of the host's entries get a floating text over the target, and its text.</summary>
    static void Floating()
    {
        List<ClogEntry> s = Sample();
        Check(ClogFloat.KindOf(s[1]) == ClogFloat.Number && ClogFloat.Text(s[1]) == "9", "damage: the number over the target (" + ClogFloat.Text(s[1]) + ")");
        Check(ClogFloat.KindOf(s[2]) == ClogFloat.Healed && ClogFloat.Text(s[2]) == "+7", "healing: the number with a plus, the game's own form (" + ClogFloat.Text(s[2]) + ")");
        Check(ClogFloat.KindOf(new ClogEntry { Kind = Clog.Damage, Amount = 0 }) == ClogFloat.None && ClogFloat.KindOf(new ClogEntry { Kind = Clog.Heal, Amount = 0 }) == ClogFloat.None
            && ClogFloat.Text(new ClogEntry { Kind = Clog.Damage, Amount = 0 }) == null, "no damage or no healing: no number");
        Check(ClogFloat.KindOf(s[0]) == ClogFloat.None && ClogFloat.KindOf(new ClogEntry { Kind = Clog.Attack, Result = "crit" }) == ClogFloat.None && ClogFloat.KindOf(new ClogEntry { Kind = Clog.Attack }) == ClogFloat.None,
            "a hit has no text of its own (its damage entry brings the number)");
        Check(new[] { "miss", "concealment", "mirror", "parried" }.All(r => ClogFloat.KindOf(new ClogEntry { Kind = Clog.Attack, Result = r }) == ClogFloat.Avoid)
            && ClogFloat.Text(s[5]) == null, "a miss of any kind gets the game's own 'miss' text (taken from the game, not from here)");
        Check(ClogFloat.KindOf(s[3]) == ClogFloat.None && ClogFloat.KindOf(s[4]) == ClogFloat.None && ClogFloat.KindOf(null) == ClogFloat.None, "saves and skill checks: log line only");
        // CombatTextManager.SettingForbids in 2.1.7b: None forbids, Enemies allows enemies only, Party allows non-enemies only, the rest allows.
        Check(ClogFloat.Forbidden(0, true) && ClogFloat.Forbidden(0, false), "the game's option 'None': never");
        Check(!ClogFloat.Forbidden(1, true) && ClogFloat.Forbidden(1, false), "'Enemies': over enemies only");
        Check(ClogFloat.Forbidden(2, true) && !ClogFloat.Forbidden(2, false), "'Party': over non-enemies only");
        Check(!ClogFloat.Forbidden(3, true) && !ClogFloat.Forbidden(3, false) && !ClogFloat.Forbidden(9, true), "'All' and other values: always");
    }

    /// <summary>Step 3 of #41: a joined copy holds back its own attack and save texts only while the host is heard from.</summary>
    static void Gate()
    {
        Check(FeatureSwitches.On(FeatureSwitches.ClogQuiet) && FeatureSwitches.All.Any(f => f.Name == FeatureSwitches.ClogQuiet && f.Side == "client" && !f.OptIn),
            "the switch 'clogquiet' exists, for a joined copy, on by default");
        Check(HookOwners.Patches.ContainsKey("ClogLogAttackPrefix") && HookOwners.Patches["ClogLogAttackPrefix"] == FeatureSwitches.ClogQuiet
            && HookOwners.Patches["ClogTextAttackPrefix"] == FeatureSwitches.ClogQuiet && HookOwners.Patches["ClogTextSavePrefix"] == FeatureSwitches.ClogQuiet,
            "its three prefixes belong to it (a failed hook takes it off)");
        Check(ClogGate.HeartbeatSeconds * 2 < ClogGate.WindowSeconds, "the host's heartbeat comes at least twice within the window (" + ClogGate.HeartbeatSeconds + " s / " + ClogGate.WindowSeconds + " s)");
        var g = new ClogGate();
        Check(!g.HostSends(100) && !g.Hides(100, true, true) && g.LetThrough == 1 && g.LetThroughLogLines == 1 && g.Hidden == 0,
            "a host never heard from (no clog thread, or its switch off): the local attack line stays, and is counted");
        Check(!g.Hides(100, false, true) && g.LetThrough == 1, "not a joined copy, or the switch off: shown and not counted");
        g.Heard(100);
        Check(g.Hides(101, true, true) && g.Hides(101, true, false) && g.Hidden == 2 && g.HiddenLogLines == 1, "the host heard from: the local line and the local floating text are held back");
        Check(g.Hides(100 + ClogGate.WindowSeconds, true, true), "still at the end of the window");
        Check(!g.Hides(100 + ClogGate.WindowSeconds + 0.5, true, false) && g.LetThrough == 2 && g.LetThroughLogLines == 1, "after it (the host stopped sending): shown again");
        g.Heard(200);
        Check(!g.Hides(199, true, true), "a clock that went back (a new session's time) does not count as heard");
        g.Heard(300); g.Forget();
        Check(!g.Hides(301, true, true), "another area: the host must be heard from again");
        int skipped;
        Check(Clog.Decode(Clog.Encode(new List<ClogEntry>()), out skipped).Count == 0 && skipped == 0, "the heartbeat (an empty batch) is read as no entries, also by a client with step 1 only");
    }

    /// <summary>The batch as a game message over a session with lag: host to client, whole and in order.</summary>
    static void Message()
    {
        var r = new LifeRig();
        r.H.ReadySaveMinutes = 0;
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 20);
        Check(joined, "the client joined (" + r.C.Phase + ")");
        Check(FeatureSwitches.On(FeatureSwitches.Clog) && FeatureSwitches.All.Any(f => f.Name == FeatureSwitches.Clog && f.Side == "both" && !f.OptIn), "the switch 'clog' exists, for both sides, on by default");
        int before = r.CG.GameMessages.Count(m => m.Contains(":" + Clog.Topic + ":"));
        var q = new ClogQueue();
        foreach (ClogEntry e in Sample()) q.Add(e);
        r.H.SendGame(Clog.Topic, new Dictionary<string, string> { { "e", Clog.Encode(q.Take(1)) }, { "drops", q.Drops.ToString() }, { "_area", "Oleg" } });
        r.Step(1);
        string[] got = r.CG.GameMessages.Where(m => m.Contains(":" + Clog.Topic + ":")).ToArray();
        Check(got.Length == before + 1, "one batch sent by the host reaches the client's game once (" + (got.Length - before) + ")");
        if (got.Length == 0) return;
        string last = got[got.Length - 1];
        int at = last.IndexOf("e=", StringComparison.Ordinal), end = last.IndexOf(",drops=", StringComparison.Ordinal);
        int skipped = -1;
        List<ClogEntry> read = at >= 0 && end > at ? Clog.Decode(last.Substring(at + 2, end - at - 2), out skipped) : new List<ClogEntry>();
        Check(read.Count == Sample().Count && skipped == 0 && read.Select(Flat).SequenceEqual(Sample().Select(Flat)), "and its entries are read back as sent (" + read.Count + ")");
    }
}
