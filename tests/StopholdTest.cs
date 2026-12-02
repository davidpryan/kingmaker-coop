using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>#377: the Stop and Hold keys and buttons go through the owner check and the host like other orders
/// (src/Stophold.cs; the session's order path with the new kinds; fake game, loopback network).</summary>
static class StopholdTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[stophold] " + what); if (!ok) failed++; }
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(4); } }

    public static int Run() {
        failed = 0;
        Rules();
        try { Wire(); } catch (Exception ex) { Check(false, "the session part threw: " + ex); }
        return failed;
    }

    static void Rules() {
        Check(Stophold.Routes(true, true, true, true, false), "#377: in a session, in a game, normal mode, real time: the mod takes Stop/Hold over");
        Check(!Stophold.Routes(true, true, true, true, true), "#377: in turn-based combat the game's own Stop (also its auto-stop after a move) is left alone");
        Check(!Stophold.Routes(false, true, true, true, false) && !Stophold.Routes(true, false, true, true, false) && !Stophold.Routes(true, true, false, true, false) && !Stophold.Routes(true, true, true, false, false),
            "#377: switch off, no session, not in a game, or a dialogue/cutscene mode: the game's own");
        Check(Stophold.IsStopOrHold(CommandKind.Stop) && Stophold.IsStopOrHold(CommandKind.Hold) && !Stophold.IsStopOrHold(CommandKind.Move), "#377: Stop and Hold are the new kinds");
        Check(!Protocol.IsHostDecided(CommandKind.Stop) && !Protocol.IsHostDecided(CommandKind.Hold), "#377: Stop and Hold are a player's orders (sent by the owner), not host-decided");
        foreach (CommandKind k in new[] { CommandKind.Stop, CommandKind.Hold }) {
            var back = Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.Command, Command = new CommandMsg { UnitId = "u-amiri", Kind = k } })).Command;
            Check(back.Kind == k && back.UnitId == "u-amiri", "#377: " + k + " survives encode/decode");
        }
        FeatureInfo f = FeatureSwitches.Find(FeatureSwitches.StopHold);
        Check(f != null && !f.OptIn && f.Side == "both" && FeatureSwitches.On(FeatureSwitches.StopHold), "#377: switch 'stophold' exists, on both sides, on by default (a plain fix)");
    }

    static CommandMsg C(string unit, CommandKind k) { return new CommandMsg { UnitId = unit, Kind = k }; }

    static void Wire() {
        const int port = 12979;
        var hg = new FakeGame("host"); var ag = new FakeGame("a"); var bg = new FakeGame("b");
        var host = new Session(hg); var a = new Session(ag); var b = new Session(bg);
        host.AutoSendSaves = false;
        try {
            host.StartHost(port, "Hosty"); a.Join("127.0.0.1", port, "Alice"); b.Join("127.0.0.1", port, "Bob"); Fast(3, host, a, b);
            host.Assign("u-amiri", a.LocalId); Fast(2, host, a, b);
            Check(a.OwnerOf("u-amiri") == a.LocalId, "Amiri is the player's");

            int h0 = hg.Executed.Count, b0 = bg.Executed.Count, a0 = ag.Executed.Count;
            Check(a.OnLocalCommand("u-amiri", C("u-amiri", CommandKind.Stop)) && a.LastVerdict == "run and sent", "#377: the player's Stop for their own character runs here and is sent (" + a.LastVerdict + ")");
            Fast(1, host, a, b);
            Check(hg.Executed.Skip(h0).Any(c => c.Kind == CommandKind.Stop && c.UnitId == "u-amiri"), "#377: the host stops Amiri too");
            Check(bg.Executed.Skip(b0).Any(c => c.Kind == CommandKind.Stop && c.UnitId == "u-amiri"), "#377: and relays the Stop to the other player");
            Check(ag.Executed.Count == a0, "#377: the sender does not get its own Stop back");

            h0 = hg.Executed.Count; b0 = bg.Executed.Count;
            Check(!a.OnLocalCommand("u-main", C("u-main", CommandKind.Hold)) && a.LastVerdict.StartsWith("cancelled here: belongs to"), "#377: Hold on the host's character is not done on the player's copy (" + a.LastVerdict + ")");
            Fast(1, host, a, b);
            Check(hg.Executed.Count == h0 && bg.Executed.Count == b0, "#377: and nothing is sent for it");

            a0 = ag.Executed.Count; b0 = bg.Executed.Count;
            Check(host.OnLocalCommand("u-main", C("u-main", CommandKind.Hold)), "#377: the host's Hold for its own character runs on the host");
            Check(!host.OnLocalCommand("u-amiri", C("u-amiri", CommandKind.Stop)), "#377: the host's Stop for the player's character is not done on the host");
            Fast(1, host, a, b);
            Check(ag.Executed.Skip(a0).Count(c => c.Kind == CommandKind.Hold && c.UnitId == "u-main") == 1 && bg.Executed.Skip(b0).Count(c => c.Kind == CommandKind.Hold) == 1, "#377: the host's Hold reaches both players");
            Check(!ag.Executed.Skip(a0).Any(c => c.Kind == CommandKind.Stop), "#377: the host's refused Stop for Amiri reaches nobody");

            // during the host's save, a Stop is held and run afterwards (#23), like any order
            h0 = hg.Executed.Count;
            hg.InGame = false; hg.GameSaveRunning = true; Fast(0.5, host, a, b);
            a.OnLocalCommand("u-amiri", C("u-amiri", CommandKind.Stop)); Fast(1, host, a, b);
            Check(hg.Executed.Count == h0 && host.HeldWhileSavingCount == 1, "#377: a Stop during the host's save is held");
            hg.InGame = true; hg.GameSaveRunning = false; Fast(1, host, a, b);
            Check(hg.Executed.Skip(h0).Count(c => c.Kind == CommandKind.Stop) == 1, "#377: and run once the save is written");
        } finally { b.Stop(); a.Stop(); host.Stop(); }
    }
}
