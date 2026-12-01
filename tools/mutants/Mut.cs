// Mutation twins (tools/mutants/README.md). Compiled ONLY into the mutant test build, which tools/mutants/run.sh
// makes with -d:COOP_MUT. The game build and the normal test command never see this file, and every call to
// Mut.On sits inside an "#if COOP_MUT" block, so the shipped DLL holds neither the twins nor their names.
#if COOP_MUT
using System;

static class Mut
{
    /// <summary>The twin chosen for this run: the environment variable COOP_MUT, or "" for none.</summary>
    public static readonly string Active = (Environment.GetEnvironmentVariable("COOP_MUT") ?? "").Trim();

    /// <summary>True only when this run's twin is exactly <paramref name="name"/> (no prefixes, no lists).</summary>
    public static bool On(string name) { return Active.Length > 0 && Active == name; }
}
#endif
