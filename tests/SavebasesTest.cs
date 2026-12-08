// Risk sweep F, finding U2: each joined copy keeps its last few host saves and says all their hashes; the host builds
// the parts against the newest save every recipient keeps. TCP ports 13412, 13413.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class SavebasesTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[savebases] " + what); if (!ok) failed++; }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }

    public static int Run()
    {
        failed = 0;
        var sw = FeatureSwitches.Find(FeatureSwitches.SaveParts);
        bool was = sw.On;
        sw.On = true;
        var carry = FeatureSwitches.Find(FeatureSwitches.SaveCarry); bool carryWas = carry.On;
        carry.On = false;   // U2 within one session; SavecarryTest covers kept saves past it
        try
        {
            foreach (Action step in new Action[] { Have, Common, Disk, () => Flow(13412), () => WorkerFlow(13413) })
            {
                try { step(); }
                catch (Exception ex) { Check(false, "unexpected exception " + ex); }
            }
        }
        finally { sw.On = was; carry.On = carryWas; }
        Console.WriteLine(failed == 0 ? "SAVEBASES PASSED" : "SAVEBASES: " + failed + " FAILED");
        return failed;
    }

    static byte[] Sha(int n) { return SaveDelta.Sha256(new[] { (byte)n }); }

    static void Have()
    {
        var v = Savebases.HaveValues(new List<byte[]> { Sha(1), Sha(2) });
        Check(v["sha"] == SaveDelta.Hex(Sha(1)) && v["shas"] == SaveDelta.Hex(Sha(1)) + "," + SaveDelta.Hex(Sha(2)), "the 'have' names the newest as 'sha' (older builds read only that) and all kept saves as 'shas'");
        Check(Savebases.HaveValues(new List<byte[]>())["sha"] == "" && !Savebases.HaveValues(new List<byte[]>()).ContainsKey("shas"), "nothing kept: 'sha' is empty, as before");
        Check(!Savebases.HaveValues(new List<byte[]> { Sha(1) }).ContainsKey("shas"), "one kept save: the message is what an older build sends");
        var old = Savebases.ParseHave(new Dictionary<string, string> { { "sha", SaveDelta.Hex(Sha(3)).ToUpperInvariant() } });
        Check(old.Count == 1 && old[0] == SaveDelta.Hex(Sha(3)), "an older build's 'have' (only 'sha') counts as one kept save");
        var many = Savebases.ParseHave(new Dictionary<string, string> { { "sha", SaveDelta.Hex(Sha(1)) }, { "shas", SaveDelta.Hex(Sha(1)) + ",nothex," + SaveDelta.Hex(Sha(2)) + "," + SaveDelta.Hex(Sha(1)) + ",abc" } });
        Check(many.Count == 2 && many[0] == SaveDelta.Hex(Sha(1)) && many[1] == SaveDelta.Hex(Sha(2)), "'shas' is read newest first; repeats and values that are not hashes are left out");
        string longList = string.Join(",", Enumerable.Range(0, 20).Select(i => SaveDelta.Hex(Sha(i))).ToArray());
        Check(Savebases.ParseHave(new Dictionary<string, string> { { "shas", longList } }).Count == Savebases.MaxReported, "at most " + Savebases.MaxReported + " hashes are read from one 'have'");
        Check(Savebases.ParseHave(null).Count == 0 && Savebases.ParseHave(new Dictionary<string, string> { { "sha", "" } }).Count == 0, "no value or '': nothing kept");
    }

    sealed class B { public string K; public long Seq; }

    static void Common()
    {
        Func<string, long, B> b = (k, s) => new B { K = k, Seq = s };
        Func<List<List<B>>, B> pick = sets => Savebases.NewestCommon(sets, x => x.K, x => x.Seq);
        var r = pick(new List<List<B>> { new List<B> { b("C", 3), b("B", 2), b("A", 1) }, new List<B> { b("B", 2), b("A", 1) }, new List<B> { b("B", 2), b("A", 1) } });
        Check(r != null && r.K == "B", "one player was sent a save of its own: the newest save all keep is the one before (B)");
        r = pick(new List<List<B>> { new List<B> { b("A", 1) }, new List<B> { b("C", 3), b("A", 1) }, new List<B> { b("D", 4), b("B", 2), b("A", 1) } });
        Check(r != null && r.K == "A", "each player was sent its own: the oldest save they all still keep (A)");
        Check(pick(new List<List<B>> { new List<B> { b("A", 1) }, new List<B> { b("B", 2) } }) == null, "no save all keep: none (the whole file goes)");
        Check(pick(new List<List<B>> { new List<B> { b("A", 1) }, new List<B>() }) == null && pick(new List<List<B>>()) == null, "a player keeping none, or no players: none");
        var trimmed = Savebases.BeforePush(new List<B> { b("A", 1), b("C", 3), b("B", 2) }, x => x.Seq);
        Check(trimmed.Count == Savebases.Keep - 1 && trimmed[0].K == "C" && trimmed[1].K == "B", "a save going to a player: its oldest kept save stops counting (the joined copy drops it to make room)");
    }

    static void Disk()
    {
        string folder = TestTemp.New("savebases-disk");
        string name = Session.SaveBaseFile;
        var shas = new List<byte[]>();
        var data = new Dictionary<int, byte[]>();
        for (int i = 1; i <= 5; i++)
        {
            data[i] = SaveDeltaTest.Filler(1000 + i, i);
            shas = Savebases.Push(folder, name, data[i], SaveDelta.Sha256(data[i]), shas);
        }
        Check(shas.Count == Savebases.Keep && shas[0].SequenceEqual(SaveDelta.Sha256(data[5])) && shas[2].SequenceEqual(SaveDelta.Sha256(data[3])), "five saves kept: the newest three, newest first");
        string[] files = Directory.GetFiles(folder);
        Check(files.Length == Savebases.Keep && File.ReadAllBytes(Path.Combine(folder, name)).SequenceEqual(data[5]), "on disk: the newest under the usual name, " + (Savebases.Keep - 1) + " older by hash, nothing more (" + files.Length + " files)");
        byte[] sha;
        string p = Savebases.Find(folder, name, shas, SaveDelta.Sha256(data[4]), out sha);
        Check(p != null && File.ReadAllBytes(p).SequenceEqual(data[4]) && sha.SequenceEqual(SaveDelta.Sha256(data[4])), "an older kept save is found by the hash a payload names");
        Check(Savebases.Find(folder, name, shas, SaveDelta.Sha256(data[1]), out sha) == null, "a save dropped from the list is not found");
        // the same save again: not kept twice
        shas = Savebases.Push(folder, name, data[4], SaveDelta.Sha256(data[4]), shas);
        Check(shas.Count == 3 && shas[0].SequenceEqual(SaveDelta.Sha256(data[4])) && shas[1].SequenceEqual(SaveDelta.Sha256(data[5])) && shas[2].SequenceEqual(SaveDelta.Sha256(data[3])) && Directory.GetFiles(folder).Length == 3, "a save kept already becomes the newest and is not kept twice (" + Directory.GetFiles(folder).Length + " files)");
        // a stray file of the pattern (a crash between two steps) goes at the next push
        File.WriteAllBytes(Path.Combine(folder, "kept-host-save-" + SaveDelta.Hex(Sha(99)) + ".bin"), new byte[] { 1 });
        shas = Savebases.Push(folder, name, data[1], SaveDelta.Sha256(data[1]), shas);
        Check(Directory.GetFiles(folder).Length == Savebases.Keep && shas.Count == Savebases.Keep, "a stray kept file is removed at the next push");
        foreach (string f in Savebases.AllFiles(folder, name)) if (File.Exists(f)) File.Delete(f);
        Check(Directory.GetFiles(folder).Length == 0, "AllFiles names every kept file (the session's end removes them all)");
        // an older build's single file, newest hash unknown: it is not kept as an older save
        File.WriteAllBytes(Path.Combine(folder, name), data[2]);
        shas = Savebases.Push(folder, name, data[3], SaveDelta.Sha256(data[3]), new List<byte[]>());
        Check(shas.Count == 1 && Directory.GetFiles(folder).Length == 1, "a newest file whose hash is not remembered is replaced, not kept");
    }

    /// <summary>A host and three joined copies. Saves go to one player alone (a resync) between hand-overs to all.</summary>
    static void Flow(int port)
    {
        var hg = new FakeGame("sb-host");
        var host = new Session(hg);
        var games = new[] { new FakeGame("sb-b"), new FakeGame("sb-c"), new FakeGame("sb-d") };
        var joined = games.Select((g, i) => new Session(g) { SaveBaseFolder = TestTemp.New("sb-keep" + i) }).ToArray();
        var all = new[] { host }.Concat(joined).ToArray();
        host.StartHost(port, "Hosty");
        foreach (Session j in joined) { j.Join("127.0.0.1", port, "P"); Until(() => j.Welcomed, 20, all); }
        Until(() => host.Players.Count == 4, 20, all);
        Check(host.Players.Count == 4, "four copies in the session");
        string path = Path.Combine(hg.SaveFolder, "Coop 1.zks");
        int stamp = 0, seed = 0;
        Func<int[], byte[]> send = idx => {
            byte[] bytes = SaveDeltaTest.DeflateZip(Save(++seed));
            File.WriteAllBytes(path, bytes); File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(stamp += 5));
            foreach (int i in idx) { games[i].Loaded = null; games[i].LoadedBytes = null; }
            if (idx.Length == joined.Length) host.SendLatestSave(); else host.SendLatestSaveToForTest(idx.Select(i => joined[i].LocalId));
            Until(() => idx.All(i => games[i].LoadedBytes != null) && host.SaveNotice.StartsWith("Sent"), 30, all);
            for (int k = 0; k < 10; k++) { foreach (var s in all) s.Update(0.25f); TW.Nap(3); }   // the "have"s reach the host
            return idx.All(i => games[i].LoadedBytes != null && games[i].LoadedBytes.SequenceEqual(bytes)) ? bytes : null;
        };
        int[] everyone = { 0, 1, 2 };

        Check(send(everyone) != null && host.PartsFallbacks == 1, "the first save goes whole to all three (" + host.LastPartsNote + ")");
        Check(send(everyone) != null && host.PartsSends == 1, "the second goes as parts to all three (" + host.LastPartsNote + ")");
        Check(send(new[] { 0 }) != null && host.PartsSends == 2 && joined[0].PartsBasesKept == 3, "a resync of player B alone: parts; B now keeps three saves (" + joined[0].PartsBasesKept + ")");
        int fb = host.PartsFallbacks, ps = host.PartsSends;
        Check(send(everyone) != null && host.PartsSends == ps + 1 && host.PartsFallbacks == fb && host.LastPartsNote.StartsWith("parts"),
            "U2: the next hand-over to all goes as parts against the save all three keep, not whole (" + host.LastPartsNote + ")");
        Check(joined.All(j => j.PartsRebuilt >= 2), "every joined copy rebuilt it from parts (" + string.Join(", ", joined.Select(j => j.PartsRebuilt.ToString()).ToArray()) + ")");

        // B and C each get saves of their own, B two of them: they still keep the last save all three got
        send(new[] { 0 }); send(new[] { 0 }); send(new[] { 1 });
        fb = host.PartsFallbacks; ps = host.PartsSends;
        Check(send(everyone) != null && host.PartsSends == ps + 1 && host.PartsFallbacks == fb, "two saves to B and one to C alone: the next hand-over to all is still parts (" + host.LastPartsNote + ")");
        Check(joined.All(j => j.PartsBasesKept <= Savebases.Keep && Directory.GetFiles(j.SaveBaseFolder).Length == j.PartsBasesKept),
            "no joined copy keeps more than " + Savebases.Keep + " saves on disk (" + string.Join(", ", joined.Select(j => Directory.GetFiles(j.SaveBaseFolder).Length.ToString()).ToArray()) + ")");

        // three saves to B alone: the save all got is gone from B; the next one to all is whole, and parts again after it
        send(new[] { 0 }); send(new[] { 0 }); send(new[] { 0 });
        fb = host.PartsFallbacks;
        Check(send(everyone) != null && host.PartsFallbacks == fb + 1 && host.LastPartsNote.Contains("different earlier saves"), "B was sent more saves of its own than it keeps: whole, as before (" + host.LastPartsNote + ")");
        ps = host.PartsSends;
        Check(send(everyone) != null && host.PartsSends == ps + 1, "and parts again after it");

        // an older build says only the newest: the host takes that one; B's own save after it does not cost the next hand-over
        joined[2].SendGame(Session.PartsHaveTopic, new Dictionary<string, string> { { "sha", SaveDelta.Hex(SaveDelta.Sha256(File.ReadAllBytes(Path.Combine(joined[2].SaveBaseFolder, Session.SaveBaseFile)))) } });
        for (int k = 0; k < 8; k++) { foreach (var s in all) s.Update(0.25f); TW.Nap(3); }
        send(new[] { 0 });
        ps = host.PartsSends;
        Check(send(everyone) != null && host.PartsSends == ps + 1, "a copy that names only its newest save (an older build): parts against that one (" + host.LastPartsNote + ")");

        // a hash the host never sent to that player does not count
        joined[1].SendGame(Session.PartsHaveTopic, new Dictionary<string, string> { { "sha", new string('0', 64) }, { "shas", new string('0', 64) + "," + new string('1', 64) } });
        for (int k = 0; k < 8; k++) { foreach (var s in all) s.Update(0.25f); TW.Nap(3); }
        fb = host.PartsFallbacks;
        Check(send(everyone) != null && host.PartsFallbacks == fb + 1 && host.LastPartsNote.Contains("keeps no earlier save"), "saves the host never sent to that player do not count: whole (" + host.LastPartsNote + ")");

        foreach (Session j in joined) j.Stop();
        Check(joined.All(j => Directory.GetFiles(j.SaveBaseFolder).Length == 0), "leaving the session removes every kept save");
        host.Stop();
    }

    /// <summary>Saves of 2 MB and more: parts made and stored on the save worker; a resync to one player, then to all.</summary>
    static void WorkerFlow(int port)
    {
        var worker = FeatureSwitches.Find(FeatureSwitches.SaveWorkerSwitch);
        bool was = worker.On; worker.On = true;
        try
        {
            var hg = new FakeGame("sbw-host");
            var host = new Session(hg);
            var games = new[] { new FakeGame("sbw-b"), new FakeGame("sbw-c") };
            var joined = games.Select((g, i) => new Session(g) { SaveBaseFolder = TestTemp.New("sbw-keep" + i) }).ToArray();
            var all = new[] { host }.Concat(joined).ToArray();
            host.StartHost(port, "Hosty");
            foreach (Session j in joined) { j.Join("127.0.0.1", port, "P"); Until(() => j.Welcomed, 20, all); }
            Until(() => host.Players.Count == 3, 20, all);
            string path = Path.Combine(hg.SaveFolder, "Coop 1.zks");
            byte[] big = SaveDeltaTest.Filler((int)Session.SaveWorkerMinBytes + 100000, 7);
            int stamp = 0, seed = 0;
            Func<int[], bool> send = idx => {
                var e = Save(++seed); e.Add(new KeyValuePair<string, byte[]>("big.bin", big));
                byte[] bytes = SaveDeltaTest.DeflateZip(e);
                File.WriteAllBytes(path, bytes); File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(stamp += 5));
                foreach (int i in idx) { games[i].Loaded = null; games[i].LoadedBytes = null; }
                if (idx.Length == joined.Length) host.SendLatestSave(); else host.SendLatestSaveToForTest(idx.Select(i => joined[i].LocalId));
                Until(() => idx.All(i => games[i].LoadedBytes != null) && host.SaveNotice.StartsWith("Sent"), 60, all);
                for (int k = 0; k < 10; k++) { foreach (var s in all) s.Update(0.25f); TW.Nap(3); }
                return idx.All(i => games[i].LoadedBytes != null && games[i].LoadedBytes.SequenceEqual(bytes));
            };
            int[] everyone = { 0, 1 };
            bool ok = send(everyone) && send(everyone) && send(new[] { 0 });
            int fb = host.PartsFallbacks, ps = host.PartsSends, stores = joined[0].StoresDone, rebuilt = joined[0].PartsRebuilt;
            Check(ok && send(everyone) && host.PartsSends == ps + 1 && host.PartsFallbacks == fb && joined[0].StoresDone > stores && joined[0].PartsRebuilt == rebuilt + 1 && joined.All(j => j.PartsBasesKept == 3),
                "with the save worker: after a resync of one player, the hand-over to all is parts, rebuilt on the worker against the older kept save (" + host.LastPartsNote + "; kept " + string.Join(", ", joined.Select(j => j.PartsBasesKept.ToString()).ToArray()) + ")");
            foreach (Session j in joined) j.Stop();
            Check(joined.All(j => Directory.GetFiles(j.SaveBaseFolder).Length == 0), "with the save worker: leaving the session removes every kept save");
            host.Stop();
        }
        finally { worker.On = was; }
    }

    /// <summary>A save of several parts of which one changes with every save (seed), so parts always pay.</summary>
    static List<KeyValuePair<string, byte[]>> Save(int seed)
    {
        var e = new List<KeyValuePair<string, byte[]>>();
        e.Add(new KeyValuePair<string, byte[]>("header.json", SaveDeltaTest.Filler(300, seed)));
        e.Add(new KeyValuePair<string, byte[]>("player.json", SaveDeltaTest.Filler(4000, 1000 + seed)));
        for (int i = 0; i < 6; i++) e.Add(new KeyValuePair<string, byte[]>("area" + i + ".json", SaveDeltaTest.Filler(20000, 50 + i)));
        return e;
    }
}
