using System;
using System.Collections.Generic;
using KingmakerCoopInstall;

/// <summary>Issue #469: the Windows installer's rules (tools/windows-installer/WinInstall.cs, the same file install.ps1 loads). No Windows needed.</summary>
static class WininstallTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[wininstall] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Vdf(); Places(); Arch(); Doorstop(); Small(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "WININSTALL PASSED" : "WININSTALL: " + failed + " FAILED");
        return failed;
    }

    static void Vdf()
    {
        // the current layout (Steam since 2021), with an apps list and sizes that are not paths
        string now = "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"C:\\\\Program Files (x86)\\\\Steam\"\n\t\t\"label\"\t\t\"\"\n\t\t\"contentid\"\t\t\"123\"\n\t\t\"totalsize\"\t\t\"0\"\n\t\t\"apps\"\n\t\t{\n\t\t\t\"228980\"\t\t\"1234\"\n\t\t}\n\t}\n"
            + "\t\"1\"\n\t{\n\t\t\"path\"\t\t\"D:\\\\SteamLibrary\"\n\t\t\"apps\"\n\t\t{\n\t\t\t\"640820\"\t\t\"38000000000\"\n\t\t}\n\t}\n}\n";
        List<string> a = WinInstall.VdfLibraryPaths(now);
        Check(a.Count == 2 && a[0] == "C:\\Program Files (x86)\\Steam" && a[1] == "D:\\SteamLibrary", "current layout: both paths, unescaped, in order (" + string.Join(" | ", a.ToArray()) + ")");
        // the old layout
        string old = "\"LibraryFolders\"\n{\n\t\"TimeNextStatsReport\"\t\t\"1600000000\"\n\t\"ContentStatsID\"\t\t\"-123\"\n\t\"1\"\t\t\"E:\\\\Games\\\\Steam\"\n\t\"2\"\t\t\"F:\\\\S\"\n}\n";
        List<string> b = WinInstall.VdfLibraryPaths(old);
        Check(b.Count == 2 && b[0] == "E:\\Games\\Steam" && b[1] == "F:\\S", "old layout: numbered paths only (" + string.Join(" | ", b.ToArray()) + ")");
        // the same library twice (different case, a trailing backslash) counts once
        string twice = "\"libraryfolders\" { \"0\" { \"path\" \"D:\\\\SteamLibrary\" } \"1\" { \"path\" \"d:\\\\steamlibrary\\\\\" } }";
        Check(WinInstall.VdfLibraryPaths(twice).Count == 1, "the same folder twice is listed once");
        Check(WinInstall.VdfLibraryPaths("").Count == 0 && WinInstall.VdfLibraryPaths(null).Count == 0, "empty or missing file: no paths");
        Check(WinInstall.VdfLibraryPaths("\"libraryfolders\" { \"0\" { \"path\" \"D:\\\\Stea").Count == 0, "a cut-off file: no exception, no half path");
        Check(WinInstall.VdfLibraryPaths("// comment\n\"libraryfolders\" { \"0\" { \"path\" \"G:\\\\Ünïcode Lib\" } }")[0] == "G:\\Ünïcode Lib", "comments skipped, letters outside ASCII kept");
    }

    static void Places()
    {
        List<string> c = WinInstall.Candidates(new[] { "C:\\Program Files (x86)\\Steam" }, new[] { "C:\\Program Files (x86)\\Steam\\", "D:\\SteamLibrary" },
            WinInstall.GogDefaults("C:\\Program Files (x86)", new[] { "E:\\GOG\\Pathfinder Kingmaker" }));
        Check(c[0] == "C:\\Program Files (x86)\\Steam\\steamapps\\common\\Pathfinder Kingmaker", "Steam's own folder first (" + c[0] + ")");
        Check(c[1] == "D:\\SteamLibrary\\steamapps\\common\\Pathfinder Kingmaker", "then the other libraries, the same library not twice");
        Check(c[2] == "E:\\GOG\\Pathfinder Kingmaker", "then the folder GOG's registry names");
        Check(c.Contains("C:\\GOG Games\\Pathfinder Kingmaker") && c.Contains("C:\\Program Files (x86)\\GOG Galaxy\\Games\\Pathfinder Kingmaker"), "then GOG's default folders");
        Check(c.Count == 5, "no repeats (" + c.Count + ")");
        Check(WinInstall.Candidates(null, null, null).Count == 0, "nothing given: nothing to look in");
    }

    static byte[] Exe(int machine)
    {
        var b = new byte[0x200];
        b[0] = (byte)'M'; b[1] = (byte)'Z'; b[0x3C] = 0x80;
        b[0x80] = (byte)'P'; b[0x81] = (byte)'E'; b[0x84] = (byte)(machine & 0xFF); b[0x85] = (byte)(machine >> 8);
        return b;
    }

    static void Arch()
    {
        Check(WinInstall.ExeArch(Exe(0x8664)) == "x64" && WinInstall.LoaderFor("x64") == "winhttp_x64.dll", "a 64-bit program: the 64-bit loader");
        Check(WinInstall.ExeArch(Exe(0x014C)) == "x86" && WinInstall.LoaderFor("x86") == "winhttp_x86.dll", "a 32-bit program: the 32-bit loader");
        Check(WinInstall.ExeArch(Exe(0xAA64)) == "" && WinInstall.LoaderFor("") == "", "another machine (ARM64): not known, no loader");
        byte[] bad = Exe(0x8664); bad[0x3C] = 0xF0; bad[0x3D] = 0x01;
        Check(WinInstall.ExeArch(bad) == "", "the PE mark outside the bytes read: not known");
        Check(WinInstall.ExeArch(new byte[] { (byte)'M', (byte)'Z' }) == "" && WinInstall.ExeArch(null) == "", "too short or nothing: not known");
        Check(WinInstall.ExeArch(System.Text.Encoding.ASCII.GetBytes("#!/bin/bash\n" + new string(' ', 100))) == "", "the Mac starter script is not a Windows program");
    }

    static void Doorstop()
    {
        string ini = WinInstall.DoorstopConfig("D:\\SteamLibrary\\steamapps\\common\\Pathfinder Kingmaker\\");
        Check(ini == "[General]\r\nenabled = true\r\ntarget_assembly = D:\\SteamLibrary\\steamapps\\common\\Pathfinder Kingmaker\\Kingmaker_Data\\Managed\\UnityModManager\\UnityModManager.dll\r\n",
            "doorstop_config.ini as the manager's installer writes it");
        Check(WinInstall.ConfigLoadsManager(ini), "our own config loads the manager");
        Check(WinInstall.ConfigLoadsManager("[UnityDoorstop]\nenabled=true\ntargetAssembly=Kingmaker_Data/Managed/UnityModManager/UnityModManager.dll\n"), "an older Doorstop config of the manager's own installer counts too");
        Check(!WinInstall.ConfigLoadsManager("[General]\nenabled = true\ntarget_assembly = BepInEx\\core\\BepInEx.Preloader.dll\n"), "another loader's config (BepInEx) is not the manager's");
        Check(!WinInstall.ConfigLoadsManager("") && !WinInstall.ConfigLoadsManager(null), "no config: not the manager's");
    }

    static void Small()
    {
        Check(WinInstall.PathWarning("C:\\Games\\Pathfinder Kingmaker") == "", "a plain path: no warning");
        Check(WinInstall.PathWarning("C:\\Users\\Zoë\\Games\\Pathfinder Kingmaker").Contains("outside plain English"), "a path with other letters: a warning");
        Check(WinInstall.InfoVersion("{\n  \"Id\": \"KingmakerCoop\",\n  \"Version\": \"0.9.0\",\n}") == "0.9.0" && WinInstall.InfoVersion("{}") == "", "Info.json version read");
        Dictionary<string, bool> r = WinInstall.ReadRecord(WinInstall.Record(true, true, "winhttp_x64.dll"));
        Check(r["mod"] && r["manager"] && r["loader"], "the record says what was added");
        Dictionary<string, bool> r2 = WinInstall.ReadRecord(WinInstall.Record(false, false, ""));
        Check(r2["mod"] && !r2["manager"] && !r2["loader"], "a manager installed another way is not in the record");
        Dictionary<string, bool> r3 = WinInstall.ReadRecord(null);
        Check(!r3["mod"] && !r3["manager"] && !r3["loader"], "no record: nothing claimed");
        Check(WinInstall.Join("C:\\a\\", "\\b") == "C:\\a\\b" && WinInstall.Key("D:/X/") == "d:\\x", "path joining and comparing");
    }
}
