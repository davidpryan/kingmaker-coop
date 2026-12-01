// Mutation twins (tools/mutants/README.md): the entry point of the mutant test build only (mcs -main:MutSuites).
// With MUT_SUITES unset it runs the whole suite exactly as test.exe does (LoopbackTest.Main). With
// MUT_SUITES=SaveHoldTest,P2PTest it runs only those suite classes (each a static class with "static int Run()"),
// to try a twin quickly against the suite that should catch it. The checks written straight into
// LoopbackTest's Main cannot be picked on their own: they run only in the whole suite.
#if COOP_MUT
using System;
using System.Linq;
using System.Reflection;
using KingmakerCoop.Net;

static class MutSuites
{
    static int Main()
    {
        const BindingFlags any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        string only = (Environment.GetEnvironmentVariable("MUT_SUITES") ?? "").Trim();
        if (only == "") return (int)typeof(LoopbackTest).GetMethod("Main", any).Invoke(null, null);
        Transport.TestCounting = true;   // as LoopbackTest.Main does (#300)
        int bad = 0;
        try
        {
            foreach (string name in only.Split(',').Select(s => s.Trim()).Where(s => s != ""))
            {
                Type t = typeof(MutSuites).Assembly.GetType(name);
                MethodInfo run = t == null ? null : t.GetMethod("Run", any, null, Type.EmptyTypes, null);
                if (run == null || run.ReturnType != typeof(int)) { Console.WriteLine("FAIL [mutants] no suite class '" + name + "' with static int Run()"); bad++; continue; }
                Console.WriteLine("info [mutants] suite " + name);
                try { bad += (int)run.Invoke(null, null); }
                catch (TargetInvocationException ex) { Console.WriteLine("FAIL [mutants] suite " + name + " threw: " + ex.InnerException); bad++; }
            }
        }
        finally { bad += TestTemp.Finish(); }
        return bad;
    }
}
#endif
