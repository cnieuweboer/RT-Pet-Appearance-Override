using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Xml.Serialization;
using HarmonyLib;
using PetAppearanceOverrides;
using Kingmaker.Enums;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Parts;
class Test {
 static int Main(string[] args){
  AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{
   var n=new AssemblyName(e.Name).Name+".dll";
   var f=args.Select(x=>Path.Combine(x,n)).FirstOrDefault(File.Exists);
   return f==null?null:Assembly.Load(File.ReadAllBytes(f));
  };
  try{Run(args);return 0;}catch(Exception e){Console.WriteLine(e);return 1;}
 }
 static void Check(bool ok,string detail){if(!ok)throw new Exception(detail);}
 static void Run(string[] args){
  var xml=new XmlSerializer(typeof(Settings));
  var s=new Settings();
  Check(default(Look)==Look.Automatic && s.Get("game","RT")==Look.Automatic && s.Get("game","other")==Look.Automatic && s.Profiles.Count==0,"initial defaults");
  foreach(Look look in Enum.GetValues(typeof(Look))){
   s.Set("game","RT",look);
   s.Set("game","other",Look.Default);
   var stream=new MemoryStream();xml.Serialize(stream,s);stream.Position=0;
   s=(Settings)xml.Deserialize(stream);
   Check(s.Get("game","RT")==look&&s.Get("game","other")==Look.Default&&s.Get("new","RT")==Look.Automatic,"profile isolation "+look);
   s.Set("game","RT",Look.Automatic);
   Check(s.Profiles.Count==1&&s.Get("game","RT")==Look.Automatic,"reset");
  }
  var manifest=File.ReadAllText(Path.GetFullPath(Path.Combine(args[1],"../../Bundles/locationlist.json")));
  var assets=new HashSet<string>();
  foreach(PetType type in Enum.GetValues(typeof(PetType))){
   Check(Models.Resolve(type,Look.Automatic,"base")==null,"vanilla");
   if(type==PetType.Servitor){Check(Models.Resolve(type,Look.Heretical,"base")==null,"unsupported");continue;}
   Check(Models.Resolve(type,Look.Default,"base")=="base","default");
   foreach(var look in new[]{Look.Dogmatic,Look.Iconoclast,Look.Heretical}){
    var id=Models.Resolve(type,look,"base");
    Check(assets.Add(id)&&manifest.Contains(id),"asset "+id);
    Console.WriteLine(type+" "+look+" "+id);
   }
  }
  Check(assets.Count==12,"missing model");
  var h=new Harmony("PetAppearanceOverrides.offline");
  var t=typeof(PetAppearanceOverrides.Main);
  h.Patch(AccessTools.DeclaredMethod(typeof(PartUnitViewSettings),"Instantiate"),transpiler:new HarmonyMethod(t,"SelectModel"));
  h.Patch(AccessTools.DeclaredMethod(typeof(PetPolymorphRTBuff),"GetPrefab"),postfix:new HarmonyMethod(t,"Aligned"));
  Check(h.GetPatchedMethods().Count()==2,"patches");
  Console.WriteLine("Settings, model lookup, installed asset IDs and both offline Harmony patches passed.");
 }
}

