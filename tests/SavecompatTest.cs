// Thread "savecompat": the mod's files from an older build (the 0.9.5 fixtures in tests/fixtures/savecompat/0.9.5)
// keep working in this one, the schema line, the save stamps and the repairs after a load. No ports.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class SavecompatTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[savecompat] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        string savedPath = FeatureSwitches.FilePath;
        try
        {
            foreach (Action step in new Action[] { Schema, Switches095, NewDefaultReachesOldFile, RenamedSwitch, NewerFile, Party095, Stamps, Repairs })
            {
                try { step(); }
                catch (Exception ex) { Check(false, "no exception in " + step.Method.Name + ": " + ex); }
                finally { FeatureSwitches.FilePath = null; FeatureSwitches.ResetToDefaults(); }
            }
        }
        finally { FeatureSwitches.FilePath = savedPath; Savecompat.RenamedSwitches.Clear(); }
        Console.WriteLine(failed == 0 ? "SAVECOMPAT PASSED" : "SAVECOMPAT " + failed + " FAILED");
        return failed;
    }

    /// <summary>The 0.9.5 fixture folder (test.exe is built in the repository folder, and run from it).</summary>
    static string Fixture(string name)
    {
        foreach (string root in new[] { Directory.GetCurrentDirectory(), AppDomain.CurrentDomain.BaseDirectory })
        {
            string p = Path.Combine(Path.Combine(Path.Combine(Path.Combine(root, "tests"), "fixtures"), "savecompat"), Path.Combine("0.9.5", name));
            if (File.Exists(p)) return p;
        }
        throw new FileNotFoundException("fixture " + name);
    }

    /// <summary>A copy of a fixture in a fresh folder, so the test may change it.</summary>
    static string CopyOf(string name)
    {
        string folder = TestTemp.New("savecompat");
        Directory.CreateDirectory(folder);
        string to = Path.Combine(folder, name);
        File.Copy(Fixture(name), to);
        return to;
    }

    static void Schema()
    {
        Check(Savecompat.SchemaOf(null) == 0 && Savecompat.SchemaOf("") == 0 && Savecompat.SchemaOf(File.ReadAllText(Fixture("switches.txt"))) == 0,
            "a file without a schema line (every 0.9.5 file) is schema 0");
        Check(Savecompat.SchemaOf(Savecompat.Header("0.9.6") + "x=on\n") == Savecompat.Schema && Savecompat.Header("0.9.6") == "# coop-schema " + Savecompat.Schema + " (mod 0.9.6)\n"
            && Savecompat.SchemaOf("# coop-schema 7\n") == 7 && Savecompat.SchemaOf("a\nb\nc\nd\ne\n# coop-schema 3\n") == 0,
            "the schema line is read from the first lines, with or without the mod version");
        Check(Savecompat.SchemaFirstMod.Length == Savecompat.Schema + 1, "every schema up to this build's is named in the history (" + Savecompat.SchemaFirstMod.Length + ")");
    }

    static void Switches095()
    {
        string file = CopyOf("switches.txt");
        string line = FeatureSwitches.Load(file);
        Check(!FeatureSwitches.On("portraits") && FeatureSwitches.On("statehash"), "the 0.9.5 file: the player's two choices are kept (portraits off, statehash on) (" + line + ")");
        Check(FeatureSwitches.All.Concat(FeatureSwitches.OptIn).Where(f => f.Name != "portraits" && f.Name != "statehash").All(f => f.On == f.Default),
            "every other switch is at this build's default");
        Check(line.Contains("moved from schema 0") && line.Contains("2 choice(s) of yours kept"), "the log line says the file was moved on and how many choices were kept (" + line + ")");
        string now = File.ReadAllText(file);
        Check(Savecompat.SchemaOf(now) == Savecompat.Schema && now.Contains("\nportraits=off") && now.Contains("\nstatehash=on") && now.Contains("\n#~ glide=on"),
            "it is rewritten in the new form: choices as plain lines, defaults as #~ lines");
        Check(File.Exists(SafeFile.BackupPath(file)) && Savecompat.SchemaOf(File.ReadAllText(SafeFile.BackupPath(file))) == 0, "the 0.9.5 file is kept as switches.txt.bak");
        FeatureSwitches.ResetToDefaults();
        line = FeatureSwitches.Load(file);
        Check(!FeatureSwitches.On("portraits") && FeatureSwitches.On("statehash") && !line.Contains("moved from") && File.ReadAllText(file) == now,
            "read again: the same switches, nothing moved, the file unchanged (" + line + ")");
        FeatureSwitches.Set("portraits", true);
        Check(File.ReadAllText(file).Contains("\n#~ portraits=on"), "a choice set back to its default is no longer pinned");
    }

    /// <summary>The point of schema 1: a later build that turns a switch's default around reaches a player who never touched it.</summary>
    static void NewDefaultReachesOldFile()
    {
        FeatureInfo glide = FeatureSwitches.Find("glide");
        bool was = glide.Default;
        try
        {
            string file = CopyOf("switches.txt");
            glide.Default = false;   // as if a later build turned glide off by default
            FeatureSwitches.Load(file);
            Check(!FeatureSwitches.On("glide") && !FeatureSwitches.On("portraits"), "a 0.9.5 file's glide=on (the old default) follows the new default; the player's own choice stays");
            FeatureSwitches.Load(file);
            Check(!FeatureSwitches.On("glide"), "and so does the rewritten file");
            glide.Default = true;
            FeatureSwitches.Load(file);
            Check(FeatureSwitches.On("glide"), "and back when the default comes back");
            glide.Default = false;
            FeatureSwitches.Load(file);
            FeatureSwitches.Set("glide", true);   // the player turns it back on under the new default: a choice, written as one
            FeatureSwitches.Load(file);
            Check(FeatureSwitches.On("glide"), "a switch the player set away from the default stays as they set it");
        }
        finally { glide.Default = was; }
    }

    static void RenamedSwitch()
    {
        Savecompat.RenamedSwitches["oldglide"] = "glide";
        Savecompat.RenamedSwitches["gone"] = "";
        try
        {
            List<string> notes;
            string text = Savecompat.MigrateSwitches("oldglide=off\ngone=off\nportraits=on\nclock=maybe\n", "0.9.6", out notes);
            Check(text.StartsWith(Savecompat.Header("0.9.6")) && text.Contains("\nglide=off\n") && !text.Contains("gone") && !text.Contains("portraits") && text.Contains("clock=maybe"),
                "a renamed switch carries the choice to its new name, a removed one is dropped, a default line goes, an unreadable one is left for the reader to report (" + text.Replace("\n", " | ") + ")");
            Check(notes.Any(n => n.Contains("'oldglide' is now 'glide'")) && notes.Any(n => n.Contains("'gone' no longer exists")), "each is noted (" + string.Join("; ", notes.ToArray()) + ")");
        }
        finally { Savecompat.RenamedSwitches.Clear(); }
    }

    static void NewerFile()
    {
        List<string> notes;
        string newer = "# coop-schema 99 (mod 9.9)\nportraits=off\n#~ glide=on\nsomething-new=on\n";
        Check(Savecompat.MigrateSwitches(newer, "0.9.6", out notes) == newer && notes.Count == 1 && notes[0].Contains("newer mod"), "a file of a newer mod is not changed");
        FeatureSwitches.ResetToDefaults();
        List<string> problems = FeatureSwitches.Parse(newer);
        Check(!FeatureSwitches.On("portraits") && FeatureSwitches.On("glide") && problems.Count == 1 && problems[0].Contains("something-new"),
            "this build reads what it knows of it: choices yes, #~ lines are comments, an unknown switch is reported");
        FeatureSwitches.ResetToDefaults();
        FeatureSwitches.Find("portraits").On = false;
        string mine = FeatureSwitches.Format();
        FeatureSwitches.ResetToDefaults();
        // a 0.9.5 reader skips every line starting with '#': the schema line and the #~ lines are comments to it
        foreach (string l in mine.Split('\n')) { string t = l.Trim(); if (t.Length > 0 && !t.StartsWith("#")) Check(t.StartsWith("portraits=off"), "going back to 0.9.5: the only line it reads is the choice (" + t + ")"); }
    }

    static void Party095()
    {
        string text = File.ReadAllText(Fixture("party-camp095.txt"));
        Dictionary<string, List<string>> map = PartyMemory.Parse(text);
        Check(Savecompat.SchemaOf(text) == 0 && map.Count == 3 && map["steam-76561190000000001|"].SequenceEqual(new[] { "u-amiri", "u-linzi" }) && map["steam-76561190000000002|"].Single() == "u-jaethal" && map["|Player"].Single() == "u-valerie",
            "the 0.9.5 party file reads whole, its older key|name line by the key (" + string.Join(" / ", map.Keys.ToArray()) + ")");
        string written = PartyMemory.Format(map);
        Check(Savecompat.SchemaOf(written) == Savecompat.Schema && PartyMemory.Parse(written).Count == 3 && PartyMemory.Format(PartyMemory.Parse(written)) == written,
            "written again it has the schema line and reads back the same");
        Check(PartyMemory.Format(new Dictionary<string, List<string>>()) == "", "nobody to remember: still an empty text, not a lone schema line");

        // A host of this build picks the 0.9.5 file up: the player comes back to their characters.
        string folder = TestTemp.New("savecompat-party");
        Directory.CreateDirectory(folder);
        File.Copy(Fixture("party-camp095.txt"), Path.Combine(folder, "party-camp095.txt"));
        var hub = new ManyHost();
        var host = new Session(new RecoverFakeGame("sc-host")) { AutoSendSaves = false, ReadySaveMinutes = 0, PartyMemoryFolder = folder, CampaignId = () => "camp095" };
        var all = new List<Session> { host };
        try
        {
            host.StartHost(hub, "H", "hosting");
            var players = new List<Session>();
            foreach (var who in new[] { new[] { "Ana", "steam-76561190000000001" }, new[] { "Jae", "steam-76561190000000002" }, new[] { "Kim", "steam-76561190000000003" } })
            {
                var c = new Session(new RecoverFakeGame("sc-" + who[0])) { PlayerKey = who[1] };
                c.Join(hub.Connect(), who[0], "joining");
                all.Add(c); players.Add(c);
            }
            for (double t = 0; t < 12 && !players.All(p => p.Welcomed); t += 0.25) foreach (Session s in all) s.Update(0.25f);
            for (double t = 0; t < 4; t += 0.05) foreach (Session s in all) s.Update(0.05f);
            Check(host.OwnerOf("u-amiri") == players[0].LocalId && host.OwnerOf("u-linzi") == players[0].LocalId && host.OwnerOf("u-jaethal") == players[1].LocalId,
                "three players join a host with the 0.9.5 file: each remembered player gets their characters back (amiri " + host.OwnerOf("u-amiri") + ", jaethal " + host.OwnerOf("u-jaethal") + ")");
            Check(!host.Party.Any(m => host.OwnerOf(m.UnitId) == players[2].LocalId), "the player the file does not know gets nothing by it");
            string after = File.ReadAllText(Path.Combine(folder, "party-camp095.txt"));
            Check(Savecompat.SchemaOf(after) == Savecompat.Schema && after.Contains("steam-76561190000000001|\tu-amiri,u-linzi"), "the host rewrites it in the new form (" + after.Replace("\n", " | ") + ")");
        }
        finally { foreach (Session s in all) s.Stop(); }
    }

    static void Stamps()
    {
        Check(Savecompat.FindStamp(null, "x.zks") == null && Savecompat.FindStamp("", "x.zks") == null && Savecompat.ReadStamps("rubbish\n\tx\n").Count == 0, "no file or a damaged one: no stamp");
        var t0 = new DateTime(2026, 12, 8, 20, 0, 0, DateTimeKind.Utc);
        string text = Savecompat.NoteStamp(null, new Savecompat.Stamp { File = "Coop sync 1.zks", Schema = 1, Mod = "0.9.6", Build = "ab12cd34", Utc = t0 });
        text = Savecompat.NoteStamp(text, new Savecompat.Stamp { File = "Coop sync 2.zks", Schema = 1, Mod = "0.9.6", Build = "ab12cd34", Utc = t0.AddMinutes(5) });
        text = Savecompat.NoteStamp(text, new Savecompat.Stamp { File = "Coop sync 1.zks", Schema = 2, Mod = "0.9.7", Build = "ffff0000", Utc = t0.AddMinutes(9) });
        Savecompat.Stamp one = Savecompat.FindStamp(text, "coop sync 1.zks");
        Check(Savecompat.ReadStamps(text).Count == 2 && one != null && one.Mod == "0.9.7" && one.Schema == 2 && one.Build == "ffff0000" && one.Utc == t0.AddMinutes(9),
            "a save written again under the same name has its newest stamp only; names match in any case (" + text.Replace("\n", " | ") + ")");
        Check(Savecompat.FindStamp(text, "Coop sync 3.zks") == null && Savecompat.SchemaOf(text) == Savecompat.Schema, "a save not noted has no stamp; the file has the schema line");
        string tabs = Savecompat.NoteStamp("", new Savecompat.Stamp { File = "a\tb\nc.zks", Mod = "x\ty", Schema = 1 });
        Check(Savecompat.ReadStamps(tabs).Single().File == "a b c.zks" && Savecompat.ReadStamps(tabs).Single().Mod == "x y", "tabs and newlines in a name do not break the file");
        string many = "";
        for (int i = 0; i < Savecompat.MaxStamps + 20; i++) many = Savecompat.NoteStamp(many, new Savecompat.Stamp { File = "s" + i + ".zks", Schema = 1 });
        List<Savecompat.Stamp> kept = Savecompat.ReadStamps(many);
        Check(kept.Count == Savecompat.MaxStamps && kept[0].File == "s20.zks" && kept.Last().File == "s" + (Savecompat.MaxStamps + 19) + ".zks", "at most " + Savecompat.MaxStamps + " are kept, the oldest go first");
    }

    static void Repairs()
    {
        Check(Savecompat.Repairs.All(r => r != null && !string.IsNullOrEmpty(r.Id) && !string.IsNullOrEmpty(r.What) && r.BeforeSchema >= 1 && r.BeforeSchema <= Savecompat.Schema)
            && Savecompat.Repairs.Select(r => r.Id).Distinct().Count() == Savecompat.Repairs.Count,
            "every repair has a unique id, says what it does, and names a schema this build knows (" + Savecompat.Repairs.Count + ")");
        var list = new List<Savecompat.Repair>
        {
            new Savecompat.Repair { Id = "a", What = "left by schema 0", BeforeSchema = 1 },
            new Savecompat.Repair { Id = "b", What = "left by schema 0 and 1", BeforeSchema = 2 },
        };
        Check(Savecompat.RepairsDue(null, list).Select(r => r.Id).SequenceEqual(new[] { "a", "b" }), "a save without a stamp (any age) gets every repair, oldest first");
        Check(Savecompat.RepairsDue(new Savecompat.Stamp { Schema = 0 }, list).Count == 2 && Savecompat.RepairsDue(new Savecompat.Stamp { Schema = 1 }, list).Single().Id == "b"
            && Savecompat.RepairsDue(new Savecompat.Stamp { Schema = 2 }, list).Count == 0, "a stamped save gets only the repairs for schemas older than its own");
        string l1 = Savecompat.LoadLine("Coop sync 1.zks", null, "0.9.6", new List<string>());
        string l2 = Savecompat.LoadLine("Coop sync 2.zks", new Savecompat.Stamp { Mod = "0.9.6", Build = "ab12cd34", Schema = 1 }, "0.9.7", new List<string> { "a: removed 2 stray buffs" });
        Check(l1.Contains("0.9.5 or older") && l1.Contains("no repair needed") && l2.Contains("made by mod 0.9.6 build ab12cd34") && l2.Contains("this copy runs mod 0.9.7") && l2.Contains("repaired: a: removed 2 stray buffs"),
            "the log line names the build that made the save, this build, and what was repaired (" + l1 + " / " + l2 + ")");
    }
}
