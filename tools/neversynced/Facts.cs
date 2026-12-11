using System; using System.Linq; using System.Collections.Generic; using Mono.Cecil;
class Facts {
  static bool Derives(TypeDefinition t, string b){ for(int i=0;i<30&&t!=null;i++){ if(t.BaseType==null) return false; if(t.BaseType.FullName==b) return true; try{t=t.BaseType.Resolve();}catch{return false;} } return false; }
  static void Main(string[] a){
    var rp=new DefaultAssemblyResolver(); rp.AddSearchDirectory(a[0]);
    var asm=AssemblyDefinition.ReadAssembly(a[0]+"/Assembly-CSharp.dll",new ReaderParameters{AssemblyResolver=rp});
    foreach(var t in asm.MainModule.GetTypes()){
      if(!Derives(t,"Kingmaker.Blueprints.BlueprintComponent")) continue;
      var saved=new List<string>();
      for(var c=t;c!=null && c.FullName!="Kingmaker.Blueprints.BlueprintComponent";){
        foreach(var f in c.Fields) if(f.CustomAttributes.Any(x=>x.AttributeType.Name=="JsonPropertyAttribute")) saved.Add(f.Name+":"+f.FieldType.Name);
        foreach(var f in c.Properties) if(f.CustomAttributes.Any(x=>x.AttributeType.Name=="JsonPropertyAttribute")) saved.Add(f.Name+":"+f.PropertyType.Name);
        if(c.BaseType==null) break; try{c=c.BaseType.Resolve();}catch{break;} }
      if(saved.Count>0) Console.WriteLine(t.FullName+"\t"+t.BaseType.Name+"\t"+string.Join(",",saved));
    }
  }
}
