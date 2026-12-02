// Issue #398: room on the disk for saves; a host save cut short by a full disk is never sent. No ports (ManyHost, tests/LifeTest.cs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using KingmakerCoop;
using KingmakerCoop.Net;

static class SaveroomTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[saveroom] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        bool was = FeatureSwitches.On(FeatureSwitches.DiskRoom);
        try { Zips(); Room(); Flow(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.DiskRoom, was); }
        Console.WriteLine(failed == 0 ? "SAVEROOM PASSED" : "SAVEROOM " + failed + " FAILED");
        return failed;
    }

    /// <summary>A zip with stored (uncompressed) entries, written by hand: local headers, data, central directory, end record.</summary>
    public static byte[] Zip(string comment, params KeyValuePair<string, byte[]>[] files)
    {
        var ms = new MemoryStream(); var w = new BinaryWriter(ms);
        var offsets = new List<int>();
        foreach (var f in files)
        {
            offsets.Add((int)ms.Position);
            byte[] name = Encoding.ASCII.GetBytes(f.Key);
            w.Write(0x04034b50); w.Write((short)20); w.Write((short)0); w.Write((short)0); w.Write(0); w.Write(0);
            w.Write(f.Value.Length); w.Write(f.Value.Length); w.Write((short)name.Length); w.Write((short)0); w.Write(name); w.Write(f.Value);
        }
        int cdAt = (int)ms.Position;
        for (int i = 0; i < files.Length; i++)
        {
            byte[] name = Encoding.ASCII.GetBytes(files[i].Key);
            w.Write(0x02014b50); w.Write((short)20); w.Write((short)20); w.Write((short)0); w.Write((short)0); w.Write(0); w.Write(0);
            w.Write(files[i].Value.Length); w.Write(files[i].Value.Length); w.Write((short)name.Length); w.Write((short)0); w.Write((short)0);
            w.Write((short)0); w.Write((short)0); w.Write(0); w.Write(offsets[i]); w.Write(name);
        }
        int cdSize = (int)ms.Position - cdAt;
        byte[] c = Encoding.ASCII.GetBytes(comment ?? "");
        w.Write(0x06054b50); w.Write((short)0); w.Write((short)0); w.Write((short)files.Length); w.Write((short)files.Length);
        w.Write(cdSize); w.Write(cdAt); w.Write((short)c.Length); w.Write(c);
        w.Flush();
        return ms.ToArray();
    }
    static KeyValuePair<string, byte[]> F(string name, int size, byte fill) { return new KeyValuePair<string, byte[]>(name, Enumerable.Repeat(fill, size).ToArray()); }
    static byte[] SaveZip() { return Zip("", F("header.json", 3000, 1), F("player.json", 4000, 0x50), F("party.json", 2000, 3)); }
    static string Judge(byte[] b) { return Saveroom.Incomplete(new MemoryStream(b)); }
    static byte[] Cut(byte[] b, int by) { return b.Take(b.Length - by).ToArray(); }

    static void Zips()
    {
        byte[] whole = SaveZip();
        Check(Judge(whole) == null, "a whole zip passes");
        Check(Judge(Zip("saved by a test, PK\u0005\u0006 inside", F("a", 10, 1))) == null, "a whole zip with a comment (holding the end signature) passes");
        Check(Judge(Cut(whole, 1)) != null && Judge(Cut(whole, 1024)) != null && Judge(Cut(whole, whole.Length / 2)) != null && Judge(Cut(whole, whole.Length - 10)) != null,
            "the same zip cut by 1 byte, 1 KB, half or down to 10 bytes is refused (" + Judge(Cut(whole, 1)) + ")");
        byte[] none = (byte[])whole.Clone(); for (int i = 8; i < 12; i++) none[none.Length - 22 + i] = 0;   // the end record counts no files
        Check(Judge(none) == "the zip names no files", "an end record that names no files is refused");
        byte[] moved = (byte[])whole.Clone(); int end = moved.Length - 22; moved[end + 16] ^= 0x10;   // the central directory's offset is wrong
        Check(Judge(moved) != null, "an end record that points at the wrong place is refused (" + Judge(moved) + ")");
        Check(Judge(new byte[] { 1, 7, 7 }) == null && Judge(new byte[0]) == null && Judge(Encoding.ASCII.GetBytes("not a zip at all, but long enough to read")) == null,
            "a file that is not a zip is not judged");
        var s = new MemoryStream(whole); s.Position = 5; Saveroom.Incomplete(s);
        Check(s.Position == 5, "the stream's position is put back");
    }

    static void Room()
    {
        const long MB = 1024 * 1024;
        Check(Saveroom.NeedMb(40 * MB) == 90 && Saveroom.NeedMb(40 * MB + 1) == 91 && Saveroom.NeedMb(0) == 50, "a save needs its own size plus 50 MB");
        Check(Saveroom.TooLittle(89, 40 * MB) && !Saveroom.TooLittle(90, 40 * MB) && !Saveroom.TooLittle(-1, 40 * MB), "too little room only when the free space is known and short");
        Check(Saveroom.Low(1023, 0) && !Saveroom.Low(1024, 0) && Saveroom.Low(1400, 500 * MB) && !Saveroom.Low(1500, 500 * MB) && !Saveroom.Low(-1, 0), "low means under 1 GB or three saves, whichever is more; unknown is not low");
    }

    sealed class Rig
    {
        public readonly RecoverFakeGame HG = new RecoverFakeGame("sr-host"), CG = new RecoverFakeGame("sr-c");
        public readonly Session H, C; public readonly ManyHost Hub = new ManyHost();
        public Rig()
        {
            H = new Session(HG) { AutoSendSaves = false, ReadySaveMinutes = 0 };
            H.StartHost(Hub, "H", "hosting");
            C = new Session(CG);
            C.Join(Hub.Connect(), "Cleo", "joining");
            Until(() => C.Welcomed, 10); Step(2);
        }
        public void Step(double seconds) { for (double e = 0; e < seconds; e += 0.05) { H.Update(0.05f); C.Update(0.05f); } }
        public bool Until(Func<bool> done, double seconds) { for (double e = 0; e < seconds && !done(); e += 0.25) Step(0.25); return done(); }
        public void Send(byte[] save) { HG.NextSave = save; HG.BeginSave(); H.SendLatestSave(); Step(5); }
        public int ClientLoads { get { return CG.Loads; } }
        public void Stop() { C.Stop(); H.Stop(); }
    }

    static void Flow()
    {
        FeatureSwitches.Set(FeatureSwitches.DiskRoom, true);
        // the host's save is cut short: not sent; the host and the player are told the disk is the likely cause
        {
            var r = new Rig();
            Check(r.C.Welcomed, "set up: joined");
            r.H.FreeMbOf = _ => 120;
            int loads = r.ClientLoads;
            r.Send(Cut(SaveZip(), 4000));
            Check(r.ClientLoads == loads && !r.CG.Logs.Any(l => l.StartsWith("Co-op: receiving the host's save")) && !Directory.GetFiles(r.CG.SaveFolder).Any(f => f.Contains(Session.ReceivedSaveFile)),
                "a cut save is never sent: nothing arrives, nothing is loaded");
            Check(r.H.SaveNotice.StartsWith("Not sent: the host's save 'Auto_") && r.H.SaveNotice.Contains("not written completely") && r.H.SaveNotice.Contains("only 120 MB are free on the host's computer, the disk is probably full")
                && r.HG.Logs.Any(l => l.StartsWith("Co-op: Not sent:")), "the host's window and log say it was not written whole and that the disk is nearly full (" + r.H.SaveNotice + ")");
            Check(r.C.DiskNotice.StartsWith("The host could not send a save: the host's save") && r.C.DiskNotice.Contains("disk is probably full") && r.C.SaveNotice == r.C.DiskNotice,
                "the player is told too (" + r.C.DiskNotice + ")");
            r.H.FreeMbOf = _ => 50000;
            r.Send(SaveZip());
            Check(r.ClientLoads == loads + 1 && r.C.DiskNotice == "" && r.H.DiskNotice == "", "a whole save afterwards is sent and loaded, and the lines go (" + (r.ClientLoads - loads) + " loads)");
            r.Stop();
        }
        // the player's disk has too little room for the host's save: said before a byte is written; the host hears why
        {
            var r = new Rig();
            r.C.FreeMbOf = _ => 30;
            int loads = r.ClientLoads;
            r.Send(SaveZip());
            Check(r.ClientLoads == loads && r.C.SaveStoreProblem != null && r.C.SaveStoreProblem.StartsWith("not enough disk space: 30 MB free where saves go, the host's save needs about 51 MB")
                && r.C.SaveNotice.Contains("Free some disk space"), "a player without room is told so before writing (" + r.C.SaveNotice + ")");
            Check(!Directory.GetFiles(r.CG.SaveFolder).Any(f => f.EndsWith(".part")), "no partial file is written");
            Check(r.H.Warnings.Any(w => w.StartsWith("Cleo could not store the host's save") && w.Contains("not enough disk space")), "the host's window names the disk (" + string.Join(" | ", r.H.Warnings.ToArray()) + ")");
            r.C.FreeMbOf = null;   // not known: never refused for it
            r.C.RequestResync(false, true); r.Step(2);
            r.Send(SaveZip());
            Check(r.ClientLoads == loads + 1 && r.C.SaveStoreProblem == null, "with room again (or room not known) the save is stored and loaded");
            r.Stop();
        }
        // the host's disk is nearly full before it makes the save for the others: one line, the save is still made
        {
            var r = new Rig();
            r.H.FreeMbOf = _ => 700;
            r.H.AutoSendSaves = true;
            int saves = r.HG.SavesStarted;
            r.H.RequestHandoff("a test"); r.Step(20);
            Check(r.HG.SavesStarted == saves + 1 && r.H.DiskNotice.StartsWith("Only 700 MB free for saves on the host's computer") && r.HG.Logs.Count(l => l.StartsWith("Co-op: Only 700 MB free")) == 1,
                "under 1 GB before a save: one line in the window and the log; the save is still made (" + r.H.DiskNotice + ")");
            r.Stop();
        }
        // switched off: the old behaviour (a cut save goes out)
        {
            FeatureSwitches.Set(FeatureSwitches.DiskRoom, false);
            var r = new Rig();
            r.C.AutoLoadSaves = false;
            r.H.FreeMbOf = _ => 10; r.C.FreeMbOf = _ => 10;
            r.Send(Cut(SaveZip(), 4000));
            Check(r.CG.Logs.Any(l => l.StartsWith("Host's save received")) && r.H.DiskNotice == "", "switch off: the cut save is sent and stored as before");
            r.Stop();
            FeatureSwitches.Set(FeatureSwitches.DiskRoom, true);
        }
    }
}
