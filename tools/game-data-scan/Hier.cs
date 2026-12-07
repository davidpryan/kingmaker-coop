using System; using System.Linq; using System.Collections.Generic; using Mono.Cecil; using Mono.Cecil.Cil;
class Hier {
  static void Main(string[] a) {
    var m = ModuleDefinition.ReadModule(a[0]);
    var all = m.GetTypes().ToList();
    var byName = new Dictionary<string,TypeDefinition>();
    foreach (var t in all) byName[t.FullName] = t;
    using (var o = new System.IO.StreamWriter(a[1])) {
      foreach (var t in all) {
        var chain = new List<string>(); var cur = t.BaseType; int g=0;
        while (cur != null && g++ < 20) { chain.Add(cur.FullName); TypeDefinition d; if (byName.TryGetValue(cur.FullName.Split('<')[0].Replace("`1","`1"), out d) || byName.TryGetValue(cur.FullName, out d)) cur = d.BaseType; else { try { var r = cur.Resolve(); cur = r==null?null:r.BaseType; } catch { cur = null; } } }
        var calls = new SortedSet<string>();
        foreach (var md in t.Methods) {
          if (!md.HasBody) continue;
          foreach (var ins in md.Body.Instructions) {
            var mr = ins.Operand as MethodReference;
            if (mr != null && (ins.OpCode == OpCodes.Call || ins.OpCode == OpCodes.Callvirt || ins.OpCode == OpCodes.Newobj))
              calls.Add(mr.DeclaringType.Name.Split('`')[0] + "::" + mr.Name);
          }
        }
        o.WriteLine(t.FullName + "\t" + (t.IsAbstract?"abstract":"") + "\t" + string.Join(" < ", chain) + "\t" + string.Join(" ", t.Interfaces.Select(i=>i.InterfaceType.Name)) + "\t" + string.Join(" ", calls));
      }
    }
  }
}
