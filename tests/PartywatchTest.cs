using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

// Issue #311: a newcomer in the party is said to the host; a player whose party members all left is told so.
static class PartywatchTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[partywatch] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rule(); Wire(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "PARTYWATCH PASSED" : "PARTYWATCH: " + failed + " FAILED");
        return failed;
    }

    static readonly Dictionary<string, string> Names = new Dictionary<string, string> { { "m", "Main" }, { "a", "Amiri" }, { "l", "Linzi" }, { "v", "Valerie" }, { "e", "Ekun" } };
    static string NameOf(string id) { string n; return Names.TryGetValue(id, out n) ? n : ""; }

    static void Rule()
    {
        Check(FeatureSwitches.Find("partynote") != null && FeatureSwitches.On(FeatureSwitches.PartyNote), "the switch 'partynote' exists and is on by default");
        var owners = new Dictionary<string, int> { { "l", 2 }, { "v", 2 } };
        Func<string, int> ownerOf = id => { int o; return owners.TryGetValue(id, out o) ? o : 1; };   // like Session.OwnerOf: the host by default
        var players = new List<KeyValuePair<int, string>> { new KeyValuePair<int, string>(1, "Host"), new KeyValuePair<int, string>(2, "Bea") };
        var w = new Partywatch();
        w.Reset(0);
        var r = w.Look(new[] { "m", "a", "l", "v" }, NameOf, ownerOf, players, 1, 1);
        Check(r.Empty, "the first list is only the base");
        r = w.Look(new[] { "m", "a", "l" }, NameOf, ownerOf, players, 1, 3);
        Check(r.Empty, "within the quiet seconds after a reset (a load) a change says nothing");
        r = w.Look(new[] { "m", "a", "l" }, NameOf, ownerOf, players, 1, 10);
        Check(r.Empty, "the same party later: nothing");
        r = w.Look(new[] { "m", "a", "l", "e" }, NameOf, ownerOf, players, 1, 11);
        Check(r.Joined.SequenceEqual(new[] { "e" }) && r.HostLines.Count == 1 && r.HostLines[0] == "Ekun joined the party (yours; hand it to a player in the mod window)" && r.Notes.Count == 0,
            "a newcomer (the host's by default): one line for the host (" + string.Join(" | ", r.HostLines.ToArray()) + ")");
        owners["e"] = 2;
        r = w.Look(new[] { "m", "a", "l", "e", "v" }, NameOf, ownerOf, players, 1, 12);
        Check(r.Joined.SequenceEqual(new[] { "v" }) && r.HostLines.Count == 0, "a newcomer already owned by a joined player (party memory): no line");
        r = w.Look(new[] { "m", "a", "l" }, NameOf, ownerOf, players, 1, 13);
        Check(r.Left.Count == 2 && r.Notes.Count == 0 && r.HostLines.Count == 0, "two of the player's members leave, one stays: nothing to say");
        r = w.Look(new[] { "m", "a" }, NameOf, ownerOf, players, 1, 14);
        Check(r.Notes.Count == 1 && r.Notes[0].Key == 2 && r.Notes[0].Value == Partywatch.NoneLeftLine && r.HostLines.Count == 1 && r.HostLines[0] == "Bea has no character in the party now; hand them one in the mod window",
            "the player's last member leaves: a note for that player and a line for the host (" + (r.HostLines.Count > 0 ? r.HostLines[0] : "") + ")");
        r = w.Look(new[] { "m" }, NameOf, ownerOf, players, 1, 15);
        Check(r.Empty, "already at none: said once, not again");
        r = w.Look(new[] { "m", "l" }, NameOf, ownerOf, players, 1, 16);
        Check(r.Empty, "a member of theirs back: no newcomer line (not the host's)");
        owners["l"] = 1;
        r = w.Look(new[] { "m", "l" }, NameOf, ownerOf, players, 1, 17);
        Check(r.Empty, "the host takes the player's last member in the mod window (nobody left the party): no note");
        owners["l"] = 2;
        w.Look(new[] { "m", "l" }, NameOf, ownerOf, players, 1, 18);
        var three = new List<KeyValuePair<int, string>>(players) { new KeyValuePair<int, string>(3, "Cid") };
        r = w.Look(new[] { "m", "l" }, NameOf, ownerOf, three, 1, 19);
        Check(r.Empty, "a player who just joined with nothing owned: no note");
        r = w.Look(new[] { "m" }, NameOf, ownerOf, new List<KeyValuePair<int, string>> { players[0] }, 1, 20);
        Check(r.Notes.Count == 0, "a player who left the session is not told");
        w.Reset(30);
        r = w.Look(new[] { "x", "y" }, NameOf, ownerOf, players, 1, 31);
        Check(r.Empty && w.Look(new[] { "x", "y" }, NameOf, ownerOf, players, 1, 40).Empty, "after a reset a whole new list (a load) is the new base");
        r = w.Look(new[] { "x", "y", "q" }, NameOf, ownerOf, players, 1, 41);
        Check(r.HostLines.Count == 1 && r.HostLines[0].StartsWith("A new companion joined") && w.LastHostLine == r.HostLines[0] && w.Said >= 3, "a newcomer without a name is still said; the newest line is kept for the bot");
        Check(new Partywatch().Look(null, NameOf, ownerOf, players, 1, 0).Empty, "no party list: nothing");
    }

    // The note reaches only the player it is for.
    static void Wire()
    {
        var r = new LifeRig();
        r.H.ReadySaveMinutes = 0;
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 30);
        Check(joined, "the client joined");
        r.H.SendGameTo(r.C.LocalId, Partywatch.NoteTopic, new Dictionary<string, string> { { "text", Partywatch.NoneLeftLine } });
        r.Until(() => r.CG.GameMessages.Any(m => m.Contains(":" + Partywatch.NoteTopic + ":")), 3);
        Check(r.CG.GameMessages.Any(m => m.Contains(":" + Partywatch.NoteTopic + ":text=" + Partywatch.NoneLeftLine)), "party.note from the host reaches the joined copy's game");
    }
}
