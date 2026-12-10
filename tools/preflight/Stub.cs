// Thread "preflight": rewrites a scratch copy of an assembly so that chosen methods return a constant. Used by
// tools/preflight/run.sh on copies in a temporary folder; never on the game install, never committed.
//   mono stub.exe <in.dll> <out.dll> <Namespace.Type::method=true|false|null|void> ...
using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

static class Stub
{
    static int Main(string[] a)
    {
        if (a.Length < 3) { Console.Error.WriteLine("usage: stub.exe <in.dll> <out.dll> <Type::method=true|false|null|void> ..."); return 2; }
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(a[0])));
        var asm = AssemblyDefinition.ReadAssembly(a[0], new ReaderParameters { AssemblyResolver = resolver });
        foreach (string spec in a.Skip(2))
        {
            string[] p = spec.Split('=');
            string[] tm = p[0].Split(new[] { "::" }, StringSplitOptions.None);
            TypeDefinition t = asm.MainModule.Types.SelectMany(x => new[] { x }.Concat(x.NestedTypes)).FirstOrDefault(x => x.FullName == tm[0]);
            MethodDefinition m = t == null ? null : t.Methods.FirstOrDefault(x => x.Name == tm[1]);
            if (m == null) { Console.Error.WriteLine("stub: no method " + p[0] + " in " + a[0]); return 1; }
            m.Body = new MethodBody(m);
            ILProcessor il = m.Body.GetILProcessor();
            switch (p[1])
            {
                case "void": break;
                case "true": il.Emit(OpCodes.Ldc_I4_1); break;
                case "false": il.Emit(OpCodes.Ldc_I4_0); break;
                case "null": il.Emit(OpCodes.Ldnull); break;
                default: Console.Error.WriteLine("stub: unknown value " + p[1]); return 2;
            }
            il.Emit(OpCodes.Ret);
        }
        asm.Write(a[1]);
        return 0;
    }
}
