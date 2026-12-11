using System; using System.Linq; using System.Collections.Generic; using Mono.Cecil; using Mono.Cecil.Cil;
class Parts {
  static bool Derives(TypeDefinition t, string baseName){ for(int i=0;i<30&&t!=null;i++){ if(t.BaseType==null) return false; if(t.BaseType.FullName==baseName) return true; try{t=t.BaseType.Resolve();}catch{return false;} } return false; }
  static void Main(string[] a){
    var rp=new DefaultAssemblyResolver(); rp.AddSearchDirectory(a[0]);
    var asm=AssemblyDefinition.ReadAssembly(a[0]+"/Assembly-CSharp.dll",new ReaderParameters{AssemblyResolver=rp});
    var types=asm.MainModule.GetTypes().ToList();
    string mode=a[1];
    if(mode=="parts"){
      var parts=types.Where(t=>Derives(t,"Kingmaker.UnitLogic.UnitPart")||Derives(t,"Kingmaker.EntitySystem.Entities.EntityPart")).ToList();
      // who creates each part: calls to Ensure<T>/Add<T>
      var creators=new Dictionary<string,HashSet<string>>();
      var writers=new Dictionary<string,HashSet<string>>();
      foreach(var t in types) foreach(var m in t.Methods){ if(!m.HasBody) continue; foreach(var ins in m.Body.Instructions){
        var mr=ins.Operand as MethodReference; if(mr==null) continue;
        var gm=mr as GenericInstanceMethod;
        if(gm!=null && (mr.Name=="Ensure"||mr.Name=="Add") && gm.GenericArguments.Count==1){ var n=gm.GenericArguments[0].FullName; if(!creators.ContainsKey(n)) creators[n]=new HashSet<string>(); creators[n].Add(t.FullName); }
        // calls to methods of a part type from outside it
        var dt=mr.DeclaringType.FullName; if(dt!=t.FullName && !mr.Name.StartsWith("get_")){ if(!writers.ContainsKey(dt)) writers[dt]=new HashSet<string>(); writers[dt].Add(t.FullName+"."+m.Name); }
      }}
      foreach(var p in parts.OrderBy(x=>x.FullName)){
        var saved=new List<string>();
        foreach(var f in p.Fields) if(f.CustomAttributes.Any(c=>c.AttributeType.Name=="JsonPropertyAttribute")) saved.Add(f.Name+":"+f.FieldType.Name);
        foreach(var pr in p.Properties) if(pr.CustomAttributes.Any(c=>c.AttributeType.Name=="JsonPropertyAttribute")) saved.Add(pr.Name+":"+pr.PropertyType.Name);
        HashSet<string> cr; creators.TryGetValue(p.FullName,out cr);
        HashSet<string> wr; writers.TryGetValue(p.FullName,out wr);
        Console.WriteLine("PART\t"+p.FullName+"\tbase="+p.BaseType.Name+"\tsaved="+string.Join(",",saved)+"\tcreators="+(cr==null?"":string.Join(",",cr.Select(x=>x.Split('.').Last())))+"\tcallers="+(wr==null?0:wr.Count)+"\t"+(wr==null?"":string.Join(",",wr.Select(x=>{var s=x.Split('.');return s[s.Length-2]+"."+s[s.Length-1];}).Distinct().Take(12))));
      }
    }
    if(mode=="json"){ // every JsonProperty member of named type
      foreach(var tn in a.Skip(2)){ var t=types.First(x=>x.FullName==tn||x.Name==tn);
        for(var c=t;c!=null;){ foreach(var f in c.Fields) if(f.CustomAttributes.Any(x=>x.AttributeType.Name=="JsonPropertyAttribute")) Console.WriteLine(tn+"\t"+c.Name+"\tF "+f.Name+":"+f.FieldType.FullName);
          foreach(var f in c.Properties) if(f.CustomAttributes.Any(x=>x.AttributeType.Name=="JsonPropertyAttribute")) Console.WriteLine(tn+"\t"+c.Name+"\tP "+f.Name+":"+f.PropertyType.FullName);
          if(c.BaseType==null) break; try{c=c.BaseType.Resolve();}catch{break;} }
      }
    }
  }
}
