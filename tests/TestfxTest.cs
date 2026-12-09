using System;
using KingmakerCoop;

public static class TestfxTest
{
    static int _failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "testfx: " + what); if (!ok) _failed++; }

    public static int Run()
    {
        _failed = 0;
        var s = Testfx.Parse("# lighter test copies\nfps 30\nquality 0\nshadows off\naudio off  # quiet\n");
        Check(s.Fps == 30 && s.Quality == 0 && s.ShadowsOff && s.AudioOff && s.Errors.Count == 0 && s.Any, "every line read (" + s.Describe() + ")");
        Check(s.Describe() == "fps 30 (vsync off), quality 0, shadows off, audio off", "the log line names each setting");
        var e = Testfx.Parse("fps 5\nquality x\nshadows on\nbloom off\n\r\n");
        Check(e.Fps == 0 && e.Quality == -1 && !e.ShadowsOff && !e.Any && e.Errors.Count == 4, "out-of-range and unknown lines change nothing and are listed (" + string.Join(" | ", e.Errors.ToArray()) + ")");
        Check(!Testfx.Parse("").Any && !Testfx.Parse(null).Any, "an empty file changes nothing");
        Check(Testfx.Parse("FPS 60\r\n").Fps == 60, "case and Windows line ends");
        return _failed;
    }
}
