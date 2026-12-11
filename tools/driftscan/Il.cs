// Prints the IL of game methods: mono il.exe <Assembly-CSharp.dll> <Type::Method or substring> ...
// A pattern matches "Namespace.Type::Method" (nested types with +) by substring.
using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

static class Il
{
    static void Main(string[] a)
    {
        var asm = AssemblyDefinition.ReadAssembly(a[0]);
        var types = asm.MainModule.GetTypes().ToList();
        for (int i = 1; i < a.Length; i++)
            foreach (var t in types)
                foreach (var m in t.Methods)
                {
                    string k = t.FullName.Replace('/', '+') + "::" + m.Name;
                    if (!k.Contains(a[i]) || !m.HasBody) continue;
                    Console.WriteLine("== " + m.FullName);
                    foreach (var ins in m.Body.Instructions)
                    {
                        string op = ins.Operand == null ? "" : ins.Operand is Instruction ? "IL_" + ((Instruction)ins.Operand).Offset.ToString("x4")
                            : ins.Operand is string ? "\"" + ins.Operand + "\"" : ins.Operand.ToString();
                        Console.WriteLine("  IL_" + ins.Offset.ToString("x4") + " " + ins.OpCode + " " + op);
                    }
                }
    }
}
