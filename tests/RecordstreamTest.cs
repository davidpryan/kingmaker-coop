// Step S4 of docs/research/players-architecture.md (src/Recordstream.cs, switch "recstream"): the keyed record stream.
using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

static class RecordstreamTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[recordstream] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        try { Stream(); Sharing(); Gaps(); Wiring(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "RECORDSTREAM PASSED" : "RECORDSTREAM " + failed + " FAILED");
        return failed;
    }

    static int Rows(Dictionary<string, string> m) { string r = m[Records.RowsField]; return r.Length == 0 ? 0 : r.Split(Records.Row).Count(x => x.Length > 0); }
    static int Removed(Dictionary<string, string> m) { string r = m[Records.RemovedField]; return r.Length == 0 ? 0 : r.Split(Records.Row).Count(x => x.Length > 0); }

    static void Stream()
    {
        var h = new RecordHost(); var r = new RecordReplica();
        Check(h.Put("o", "u-a", "2") && h.Put("o", "u-b", "3") && h.Put("p", "s-w", "u-a"), "records are put");
        Check(!h.Put("o", "bad" + Records.Unit, "1") && !h.Put("o", "k", "x" + Records.Row) && !h.Put("", "k", "1"), "a part with a separator, or no type, is refused");
        Dictionary<string, string> m = h.MakeFor(2, 0);
        Check(m != null && m[Records.BaseField] == "-1" && Rows(m) == 3 && h.Keyframes == 1, "the first message is a keyframe with every record");
        Check(r.Apply(m) == RecordReplica.Result.Applied && r.OfType("o")["u-b"] == "3" && r.OfType("p")["s-w"] == "u-a", "the replica has them");
        Check(h.MakeFor(2, 1) == null, "nothing new: nothing sent");
        h.Ack(2, r.Seq);
        h.Put("o", "u-b", "4"); h.Remove("p", "s-w"); h.Put("g", "u-a", "1:left");
        m = h.MakeFor(2, 2);
        Check(m != null && m[Records.BaseField] != "-1" && Rows(m) == 2 && Removed(m) == 1, "a delta from the acknowledged frame: two changed, one removed (" + Rows(m) + ", " + Removed(m) + ")");
        Check(r.Apply(m) == RecordReplica.Result.Applied && r.OfType("o")["u-b"] == "4" && !r.OfType("p").ContainsKey("s-w") && r.OfType("g")["u-a"] == "1:left", "the replica follows");
        Check(r.Apply(m) == RecordReplica.Result.Old, "the same frame twice is not applied again");
        h.Put("o", "u-b", "4");
        Check(h.MakeFor(2, 3) == null, "putting the same value changes nothing");
        // unacknowledged: the next delta is still from the old base, so a lost message does not matter
        h.Put("o", "u-c", "5");
        Dictionary<string, string> lost = h.MakeFor(2, 4);
        h.Put("o", "u-d", "6");
        m = h.MakeFor(2, 5);
        Check(lost != null && m[Records.BaseField] == lost[Records.BaseField] && Rows(m) >= 2, "without an ack the base stays: the next message carries the lost change too");
        Check(r.Apply(m) == RecordReplica.Result.Applied && r.OfType("o").ContainsKey("u-c") && r.OfType("o").ContainsKey("u-d"), "so the replica gets both");
        h.SetType("o", new[] { new KeyValuePair<string, string>("u-a", "2") });
        h.Ack(2, r.Seq);
        m = h.MakeFor(2, 6);
        Check(r.Apply(m) == RecordReplica.Result.Applied && r.OfType("o").Count == 1 && r.OfType("g").Count == 1, "SetType replaces one type and leaves the others");
        m = h.MakeFor(2, 6 + Records.KeyEverySeconds);
        Check(m != null && m[Records.BaseField] == "-1", "a keyframe again after " + Records.KeyEverySeconds + " s");
    }

    static void Sharing()
    {
        var h = new RecordHost();
        for (int i = 0; i < 10; i++) h.Put("o", "u-" + i, "1");
        Dictionary<string, string> a = h.MakeFor(2, 0), b = h.MakeFor(3, 0), c = h.MakeFor(4, 0);
        Check(ReferenceEquals(a, b) && ReferenceEquals(b, c) && h.Made == 1 && h.Shared == 2, "three players at the same frame share one message (made " + h.Made + ", shared " + h.Shared + ")");
        int seq = Records.Int(a, Records.SeqField, -1);
        h.Ack(2, seq); h.Ack(3, seq);
        h.Put("o", "u-0", "2");
        Dictionary<string, string> d2 = h.MakeFor(2, 1), d3 = h.MakeFor(3, 1), d4 = h.MakeFor(4, 1);
        Check(ReferenceEquals(d2, d3) && !ReferenceEquals(d2, d4) && Rows(d2) == 1 && Rows(d4) == 10, "same base, same message; the one without an ack gets the whole set from its own base");
    }

    static void Gaps()
    {
        var h = new RecordHost(); var r = new RecordReplica();
        h.Put("o", "u-a", "1");
        Dictionary<string, string> key = h.MakeFor(2, 0);
        h.Ack(2, Records.Int(key, Records.SeqField, -1));
        h.Put("o", "u-a", "2");
        Dictionary<string, string> delta = h.MakeFor(2, 1);
        Check(r.Apply(delta) == RecordReplica.Result.NeedKey && r.Missing == 1, "a delta whose base this copy never had asks for a keyframe");
        h.ForceKey(2);
        Dictionary<string, string> again = h.MakeFor(2, 1.1);
        Check(again != null && again[Records.BaseField] == "-1" && r.Apply(again) == RecordReplica.Result.Applied && r.OfType("o")["u-a"] == "2", "the host sends the whole set and the copy is right again");
        Check(h.AskedKeyframes == 1 && h.BehindKeyframes == 0 && h.Keyframes == 2, "that keyframe is counted as asked for (test bot 'records asked'), the first one as neither (" + h.AskedKeyframes + "/" + h.BehindKeyframes + "/" + h.Keyframes + ")");
        h.Ack(2, 999);
        h.Put("o", "u-b", "1");
        Check(h.MakeFor(2, 2)[Records.BaseField] != "999", "an ack for a frame the host never made is ignored");
        h.Drop(2);
        Check(h.MakeFor(2, 3)[Records.BaseField] == "-1", "a player who left and came back starts with a keyframe");
        var many = new RecordHost();
        for (int i = 0; i < Records.KeepFrames + 5; i++) { many.Put("o", "u", i.ToString()); many.MakeFor(2, i * 0.01); }
        many.Ack(2, 1);
        many.Put("o", "u", "x");
        Check(many.MakeFor(2, 1)[Records.BaseField] == "-1", "a base older than the kept frames gives a keyframe");
        Check(many.BehindKeyframes == 0 && many.AskedKeyframes == 0, "a player that never acked a frame gets keyframes, counted neither as behind nor as asked for");
        // a player whose acks stop while the host makes more frames than it keeps (a lagging line): the next message is the whole set
        var lag = new RecordHost(); var lr = new RecordReplica();
        lag.Put("o", "u", "start");
        Dictionary<string, string> first = lag.MakeFor(3, 0);
        lr.Apply(first); lag.Ack(3, lr.Seq);
        Dictionary<string, string> last = null;
        for (int i = 0; i <= Records.KeepFrames; i++) { lag.Put("o", "u", "v" + i); last = lag.MakeFor(3, 1 + i * 0.25); }
        Check(last != null && last[Records.BaseField] == "-1" && lag.BehindKeyframes >= 1 && lr.Apply(last) == RecordReplica.Result.Applied && lr.OfType("o")["u"] == "v" + Records.KeepFrames,
            "acks stopped for more than KeepFrames frames (within 30 s): the lagging player gets the whole set and ends right (" + lag.BehindKeyframes + ")");
    }

    static void Wiring()
    {
        var info = FeatureSwitches.Find(FeatureSwitches.RecStream);
        Check(info != null && info.OptIn && info.Side == "both" && FeatureSwitches.BothCopies.Contains(FeatureSwitches.RecStream), "switch 'recstream': opt-in, both copies, must match");
    }
}
