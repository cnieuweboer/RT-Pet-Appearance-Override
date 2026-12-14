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
 sealed class Bundle {public int Requests=1;}
 static void Transitions(){
  var cache=new ModelCache<Bundle>();
  var bundles=new Dictionary<string,Bundle>{{"eagle",new Bundle()},{"raven",new Bundle()}};
  Func<string,Bundle> request=id=>{
   if(!bundles.TryGetValue(id,out var b))return null;
   b.Requests++;return b;
  };
  Func<Bundle,bool> alive=b=>b!=null&&b.Requests>0;
  Action<string> release=id=>bundles[id].Requests--;
  Check(!cache.Keep(null,request,alive)&&!cache.Keep("missing",request,alive),"no model");
  foreach(var id in bundles.Keys){
   Check(cache.Keep(id,request,alive),"first load");
   release(id); // scene cleanup drops the game's own reference
   for(int i=0;i<20;i++)Check(cache.Keep(id,request,alive),"reuse after transition");
   Check(bundles[id].Requests==1,"one retained reference per asset");
  }
  bundles["raven"].Requests=0;
  bundles["raven"]=new Bundle();
  Check(cache.Keep("raven",request,alive)&&bundles["raven"].Requests==2,"reacquire destroyed bundle");
  cache.ReleaseAll(alive,release);
  cache.ReleaseAll(alive,release);
  Check(bundles["eagle"].Requests==0&&bundles["raven"].Requests==1,"balanced release");
  Console.WriteLine("Simulated area cleanup, reuse, reacquisition and release passed.");
 }
 static void Run(string[] args){
  Transitions();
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

