// Thread "savepack": how much smaller a real save gets when packed, and how long packing and unpacking take, with the
// game's own DotNetZip. Run on a machine with the game's dll (tools/savepack/measure.sh). Prints no file names beyond
// the save's own name, and nothing of its contents.
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using KingmakerCoop;

static class Measure
{
    static int Main(string[] args)
    {
        if (args.Length < 2) { Console.WriteLine("usage: measure.exe <DotNetZip.dll> <save.zks> ..."); return 2; }
        string why;
        IonicCodec c = IonicCodec.Find(out why, args[0]);
        if (c == null) { Console.WriteLine("DotNetZip not usable: " + why); return 1; }
        var ci = CultureInfo.InvariantCulture;
        Console.WriteLine("save\tKB\tpacked KB\tshare\tpack s\tunpack s\tnot reproduced\twhole 1MB/s 1 / 3 joiners s\tpacked s\twhole 256KB/s 1 / 3 s\tpacked s");
        int bad = 0;
        foreach (string p in args.Skip(1))
        {
            byte[] zip = File.ReadAllBytes(p);
            var w = Stopwatch.StartNew();
            Savepack.PackStats st;
            byte[] packed = Savepack.Build(zip, null, null, null, c, out st);
            double packS = w.Elapsed.TotalSeconds;
            if (packed == null) { Console.WriteLine(Path.GetFileName(p) + "\tnot a readable zip"); bad++; continue; }
            w.Restart();
            byte[] sha;
            byte[] back = Savepack.Rebuild(packed, null, null, 1L << 30, c, out why, out sha);
            double unpackS = w.Elapsed.TotalSeconds;
            if (back == null || !back.SequenceEqual(zip)) { Console.WriteLine(Path.GetFileName(p) + "\tFAILED to come back byte for byte: " + why); bad++; continue; }
            Func<long, double, int, string> t = (bytes, kbps, n) => (bytes * n / 1024.0 / kbps).ToString("0.0", ci);
            Console.WriteLine(string.Join("\t", new[] {
                Path.GetFileName(p), (zip.Length / 1024).ToString(ci), (packed.Length / 1024).ToString(ci), (100.0 * packed.Length / zip.Length).ToString("0", ci) + "%",
                packS.ToString("0.00", ci), unpackS.ToString("0.00", ci), st.NotReproduced.ToString(ci),
                t(zip.Length, 1024, 1) + " / " + t(zip.Length, 1024, 3), t(packed.Length, 1024, 1) + " / " + t(packed.Length, 1024, 3),
                t(zip.Length, 256, 1) + " / " + t(zip.Length, 256, 3), t(packed.Length, 256, 1) + " / " + t(packed.Length, 256, 3) }));
        }
        Console.WriteLine("(transfer times assume the host's upload is shared by all joiners; pack and unpack times add to the packed column)");
        return bad;
    }
}
