// #452 follow-up (switch "snapage"): the age of the host's snapshots on the joined copy (src/Snapage.cs), the glide's
// lead by velocity x age, the session's estimate under simulated lag (LagTransport, as P2PTest's LagTest), and a
// small simulation of a walking unit glided with and without the lead.
// Not part of the mod. Build together with LoopbackTest.cs. TCP ports 13071-13074.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class SnapageTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) failed++; }
    static string Ms(double s) { return Math.Round(s * 1000).ToString(System.Globalization.CultureInfo.InvariantCulture) + " ms"; }

    public static int Run()
    {
        failed = 0;
        Estimator();
        Lead();
        Simulation();
        Source();
        Lagged(0.150, 0.050, 13071, "[150+-50 ms] ");
        Lagged(0.300, 0.100, 13072, "[300+-100 ms] ");
        Lagged(0, 0, 13073, "[no lag] ");
        bool was = FeatureSwitches.On(FeatureSwitches.SnapDelta);
        FeatureSwitches.Set(FeatureSwitches.SnapDelta, true);
        try { Lagged(0.150, 0.050, 13074, "[150+-50 ms, snapdelta] "); }
        finally { FeatureSwitches.Set(FeatureSwitches.SnapDelta, was); }
        Delta();
        Console.WriteLine(failed == 0 ? "SNAPAGE ALL PASSED" : "SNAPAGE " + failed + " FAILED");
        return failed;
    }

    static void Estimator()
    {
        // constant trip of 0.1 s, clocks 7 s apart (this copy's clock ahead), round trip 0.2 s
        var e = new Snapage();
        var ages = new List<double>();
        for (int i = 0; i < 20; i++) ages.Add(e.Note(i * 0.5, 7 + i * 0.5 + 0.1, 0.2));
        Check(ages.Take(2).All(a => a == 0) && e.Bad == 2, "age: 0 until " + e.MinSamples + " readings (" + string.Join(", ", ages.Take(3).Select(Ms).ToArray()) + ")");
        Check(ages.Skip(2).All(a => Math.Abs(a - 0.1) < 1e-6) && Math.Abs(e.Average - 0.1) < 1e-6, "age: a steady 0.1 s trip with clocks 7 s apart reads 0.1 s (avg " + Ms(e.Average) + ")");

        // jitter: trips 0.1..0.3 s, round trip 0.4 (two usual trips)
        var j = new Snapage(); var rng = new Random(7); double worst = 0, sumErr = 0; int nErr = 0;
        for (int i = 0; i < 200; i++)
        {
            double trip = 0.1 + rng.NextDouble() * 0.2;
            double a = j.Note(i * 0.5, -3 + i * 0.5 + trip, 0.4);
            if (i >= 40) { worst = Math.Max(worst, Math.Abs(a - trip)); sumErr += Math.Abs(a - trip); nErr++; }
        }
        Check(sumErr / nErr < 0.025 && worst < 0.06, "age: trips of 0.1-0.3 s are read within " + Ms(sumErr / nErr) + " on average (worst " + Ms(worst) + ")");

        // bad estimates: 0
        var b = new Snapage();
        for (int i = 0; i < 5; i++) b.Note(i * 0.5, i * 0.5 + 0.1, -1);
        Check(b.Good == 0 && b.Last == 0, "age: no round trip measured yet: 0");
        Check(b.Note(double.NaN, 3, 0.2) == 0 && b.Note(3, double.PositiveInfinity, 0.2) == 0, "age: a reading that is not a number: 0");
        Check(b.Note(10, 10.1, 0.2) > 0, "age: and good again once the round trip is known");
        Check(b.Note(10.5, 10.6 + 2.5, 0.2) == Snapage.MaxAge, "age: a snapshot 2.5 s late is clamped to " + Snapage.MaxAge + " s");

        // the host started again: its clock is far back; readings start over
        var r = new Snapage();
        for (int i = 0; i < 10; i++) r.Note(1000 + i * 0.5, 50 + i * 0.5 + 0.1, 0.2);
        double first = r.Note(0, 55.1, 0.2), second = r.Note(0.5, 55.6, 0.2), third = r.Note(1, 56.1, 0.2);
        Check(r.Restarts == 1 && first == 0 && second == 0 && Math.Abs(third - 0.1) < 1e-6, "age: a host clock that started again: 0 until enough new readings, then right (" + Ms(third) + ")");

        // the host's clock lost 2 s (a frame of 3 s it counts as 1): readings 2 s high; after a few the old ones are dropped
        var s = new Snapage(); var after = new List<double>();
        for (int i = 0; i < 20; i++) s.Note(i * 0.5, i * 0.5 + 0.1, 0.2);
        for (int i = 20; i < 40; i++) after.Add(s.Note(i * 0.5 - 2, i * 0.5 + 0.1, 0.2));
        Check(after.Take(5).All(a => a == Snapage.MaxAge) && after.Skip(6).All(a => Math.Abs(a - 0.1) < 1e-6) && s.Restarts == 1,
            "age: after a step in the host's clock, " + s.StepReadings + " readings in a row far high start the estimate over (then " + Ms(after.Last()) + ")");

        // this copy's clock lost time: readings low (age 0 meanwhile), then the estimate starts over the same way
        var l = new Snapage(); var lows = new List<double>();
        for (int i = 0; i < 20; i++) l.Note(i * 0.5, i * 0.5 + 0.1, 0.2);
        for (int i = 20; i < 40; i++) lows.Add(l.Note(i * 0.5, i * 0.5 + 0.1 - 1.5, 0.2));
        Check(lows.Take(5).All(a => a == 0) && lows.Skip(6).All(a => Math.Abs(a - 0.1) < 1e-6), "age: a step back in this copy's clock gives 0 for a moment, then right again (" + Ms(lows.Last()) + ")");
        Check(e.Counters().Contains("avg 100 ms"), "counters line (" + e.Counters() + ")");
    }

    /// <summary>#26: a delta carries the host's clock, and the frame rebuilt from it hands it on to the age.</summary>
    static void Delta()
    {
        var client = new SnapdeltaClient();
        var units = new List<UnitSnapshot> { new UnitSnapshot { UnitId = "walker", X = 1 } };
        var key = new SnapFrame { Seq = 1, Area = "A", HostTime = 40, GameHours = 2, Units = units };
        client.OnKey(Protocol.Decode(Protocol.Encode(Snapdelta.AsSnapshot(key))));
        var moved = new List<UnitSnapshot> { new UnitSnapshot { UnitId = "walker", X = 2 } };
        var next = new SnapFrame { Seq = 2, Area = "A", HostTime = 40.25, GameHours = 2, Units = moved };
        DeltaBody d = Snapdelta.Make(key, next);
        Message wire = Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.SnapDelta, Area = "A", HasClock = true, HostTime = next.HostTime, HostGameHours = 2, Seq = 2, BaseSeq = 1, Delta = d }));
        bool ask;
        SnapFrame f = client.OnDelta(wire, out ask);
        Message whole = f == null ? null : Snapdelta.AsSnapshot(f);
        Check(whole != null && whole.HasClock && whole.HostTime == 40.25, "snapdelta: a delta carries the host's clock and the rebuilt snapshot hands it on (" + (whole == null ? "none" : whole.HostTime.ToString()) + ")");
    }

    static void Lead()
    {
        // a unit the host reports at x=10 moving at 4 m/s; the snapshot is 0.2 s old
        float aim = Snapage.Aim(10f, 4f, 0.2f, 0f, 0.5f);
        Check(Math.Abs(aim - 10.8f) < 1e-4, "glide: the target leads the snapshot's position by velocity x age (" + aim + ")");
        Check(Math.Abs(Snapage.Aim(10f, 4f, 0.2f, 0.1f, 0.5f) - 11.2f) < 1e-4, "glide: plus the time since it arrived");
        Check(Math.Abs(Snapage.Aim(10f, 4f, 0.4f, 0.3f, 0.5f) - 12f) < 1e-4, "glide: at most 0.5 s ahead in all");
        Check(Snapage.Aim(10f, 4f, 0f, 0f, 0.5f) == 10f && Snapage.Aim(10f, 0f, 0.3f, 0.2f, 0.5f) == 10f, "glide: no lead with age 0 (switch off, bad estimate) or a standing unit");
        Check(Snapage.LeadSeconds(-1f, -2f, 0.5f) == 0f && Snapage.LeadSeconds(float.NaN, 0.1f, 0.5f) == 0.1f, "glide: a negative or undefined age counts as 0");
    }

    /// <summary>
    /// A host unit walks at 4 m/s; snapshots every 0.5 s arrive 0.15 s late. The joined copy's unit is moved only by
    /// glides (the FeedbackSmooth/FeedbackTick rule in short): a glide starts at 0.75 m off, catches up within
    /// 0.25-0.5 s, then (lead on) keeps moving by the velocity until 0.5 s after the snapshot was true.
    /// </summary>
    static void Simulation()
    {
        float lagOff, lagOn; int stillOff, stillOn, glOff, glOn;
        Simulate(false, out lagOff, out stillOff, out glOff);
        Simulate(true, out lagOn, out stillOn, out glOn);
        Check(lagOn * 2 < lagOff, "simulation: the unit is on average " + lagOn.ToString("0.00") + " m from the host's true position with the lead, " + lagOff.ToString("0.00") + " m without");
        Check(stillOn * 2 < stillOff, "simulation: frames standing while the host walks: " + stillOn + " with the lead, " + stillOff + " without (stop-and-go)");
        Console.WriteLine("     simulation glides started: " + glOff + " without, " + glOn + " with the lead");
    }

    static void Simulate(bool lead, out float meanLag, out int still, out int glides)
    {
        const float speed = 4f, dt = 0.02f, every = 0.25f, late = 0.15f, followMin = 0.75f, cap = 0.5f, walkFor = 10f;
        float local = 0f, hostPos = 0f, arrivedAt = -10f, endsAt = -10f, followUntil = -10f, sum = 0f;
        bool gliding = false; float nextSnap = 0f; int n = 0; still = 0; glides = 0;
        for (float t = 0f; t < walkFor; t += dt)
        {
            if (t >= nextSnap + late)
            {
                float taken = nextSnap; nextSnap += every;
                float age = lead ? late : 0f;
                float pos = speed * taken;
                float aim = Snapage.Aim(pos, speed, age, 0f, cap);
                float off = Math.Abs(aim - local);
                bool trailing = lead && gliding && t >= endsAt && t < followUntil;
                if (off > followMin || (gliding && t < endsAt) || trailing)
                {
                    bool fresh = !gliding || t >= endsAt;
                    if (trailing && off <= followMin) fresh = false;
                    if (fresh) { endsAt = t + Math.Max(0.25f, Math.Min(0.5f, off / 12f)); glides++; }
                    gliding = true; hostPos = pos; arrivedAt = t - age; followUntil = lead ? arrivedAt + cap : 0f;
                }
            }
            float before = local;
            if (gliding)
            {
                float left = endsAt - t;
                bool follow = left <= 0f && t < followUntil;
                if (left <= 0f && !follow) gliding = false;
                else
                {
                    float aim = Snapage.Aim(hostPos, speed, 0f, t - arrivedAt, cap);
                    local += follow ? aim - local : (aim - local) * Math.Min(1f, dt / left);
                }
            }
            if (t > 2f && t < walkFor - 0.5f) { sum += Math.Abs(speed * t - local); n++; if (local == before) still++; }
        }
        meanLag = sum / Math.Max(1, n);
    }

    static string FindSource(string rel)
    {
        string dir = Directory.GetCurrentDirectory();
        for (int i = 0; i < 4 && dir != null; i++)
        {
            string p = Path.Combine(dir, rel);
            if (File.Exists(p)) return File.ReadAllText(p);
            dir = Path.GetDirectoryName(dir);
        }
        return null;
    }

    static void Source()
    {
        string src = FindSource("src/Game/GameBridge.Feedback.cs");
        if (src == null) { Check(false, "source: src/Game/GameBridge.Feedback.cs found"); return; }
        Check(!src.Contains("float FeedbackSnapshotAge() { return 0f; }") && src.Contains("Session.LatestSnapshotAge") && src.Contains("FeatureSwitches.On(FeatureSwitches.SnapAge)"),
            "source: FeedbackSnapshotAge reads the session's estimate, behind switch snapage");
        Check(src.Contains("Motion.CorrectionDue(distance, tolerance, s.HasVelocity, FollowMinMetres, walked)") && src.Contains("&& !own && !walked"),
            "source: a unit this copy walks (motion, relayed order) keeps the #452 rule and gets no lead");
        Check(src.Contains("!MotionFollowing(id)") && src.Contains("IsReallyMoving);"), "source: moving on by velocity after a glide skips units something here walks");
        var sw = FeatureSwitches.Find(FeatureSwitches.SnapAge);
        Check(sw != null && sw.OptIn && !sw.On && !FeatureSwitches.BothCopies.Contains(FeatureSwitches.SnapAge), "switch snapage: opt-in, off by default, joined copy only");
    }

    // ---- the session's estimate over a simulated slow network
    static double Clock;
    const float Dt = 0.05f;

    static void Lagged(double lat, double jit, int port, string tag)
    {
        Clock = 0;
        var hg = new FakeGame("snapage-h"); var cg = new FakeGame("snapage-c");
        const float speed = 4f;
        // the host's unit walks along x at 4 m/s on the test's clock and says so (as GameBridge.FeedbackAddVelocities does)
        // (nine standing units too: a delta is sent only when fewer than 90% of the units changed, #26)
        hg.SnapshotOverride = () =>
        {
            var list = new List<UnitSnapshot> { new UnitSnapshot { UnitId = "walker", X = (float)(speed * Clock), HasVelocity = true, VX = speed } };
            for (int i = 0; i < 9; i++) list.Add(new UnitSnapshot { UnitId = "stand" + i, X = i, Z = 5 });
            return list;
        };
        var host = new Session(hg); var c = new Session(cg);
        if (lat > 0)
        {
            host.WrapTransport = t => new LagTransport(t, lat, jit, 0, () => Clock, 501);
            c.WrapTransport = t => new LagTransport(t, lat, jit, 0, () => Clock, 502);
        }
        host.AutoSendSaves = false;
        // the joined copy's session clock runs 7 s ahead of the host's (it started earlier)
        for (int i = 0; i < 140; i++) c.Update(Dt);
        var errors = new List<double>(); var oldErr = new List<double>(); var ages = new List<double>();
        cg.ApplyHook = units =>
        {
            UnitSnapshot u = units.FirstOrDefault(x => x.UnitId == "walker");
            if (u == null || !u.HasVelocity || c.SnapAges.Good < 10) return;
            double truth = speed * Clock;   // where the host's unit is at this moment
            float age = (float)c.LatestSnapshotAge;
            ages.Add(age);
            errors.Add(Math.Abs(truth - Snapage.Aim(u.X, u.VX, age, 0f, 0.5f)));
            oldErr.Add(Math.Abs(truth - u.X));
        };
        host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
        for (double t = 0; t < 30; t += Dt) { Clock += Dt; host.Update(Dt); c.Update(Dt); TW.Nap(1); }
        cg.ApplyHook = null;
        double avgAge = ages.Count == 0 ? -1 : ages.Average();
        Check(c.Status == "Joined" && ages.Count > 20, tag + "the joined copy applies snapshots with a known age (" + ages.Count + ")");
        // what the age should be: the trip on the way plus the frame until it is applied
        Check(avgAge >= lat - 0.02 && avgAge <= lat + jit + 2 * Dt + 0.03, tag + "average age " + Ms(avgAge) + " for a one-way delay of " + Ms(lat) + " +/- " + Ms(jit) + " (frames of " + Ms(Dt) + ")");
        double meanNew = errors.Count == 0 ? 99 : errors.Average(), meanOld = oldErr.Count == 0 ? 0 : oldErr.Average();
        Check(meanNew < 0.25 && (lat == 0 || meanNew * 3 < meanOld), tag + "the glide target with the lead is " + meanNew.ToString("0.00") + " m from where the host's unit is now; the snapshot's position " + meanOld.ToString("0.00") + " m");
        if (FeatureSwitches.On(FeatureSwitches.SnapDelta)) Check(c.SnapClient.Deltas > 20, tag + "the snapshots came as deltas (" + c.SnapClient.Stats() + ")");
        string stats = c.NetStats();
        Check(stats.Contains("snapshot-age="), tag + "net stats show the average age (" + stats.Substring(Math.Max(0, stats.IndexOf("snapshot-age"))) + ")");
        host.Stop(); c.Stop();
    }
}
