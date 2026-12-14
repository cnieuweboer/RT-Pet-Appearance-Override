using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Kingmaker;
using Kingmaker.BundlesLoading;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Enums;
using Kingmaker.ResourceLinks;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.View;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityModManagerNet;

namespace PetAppearanceOverrides {
 public enum Look { Automatic=0, Default, Dogmatic, Iconoclast, Heretical }
 public sealed class Profile {
  public string Campaign,Unit;
  public Look Appearance;
 }
 public sealed class Settings:UnityModManager.ModSettings {
  public List<Profile> Profiles=new List<Profile>();
  public override void Save(UnityModManager.ModEntry e){Save(this,e);}
  public Look Get(string campaign,string id){
   if(string.IsNullOrEmpty(campaign)||string.IsNullOrEmpty(id))return Look.Automatic;
   foreach(var p in Profiles)
    if(p!=null&&p.Campaign==campaign&&p.Unit==id&&p.Appearance>=Look.Default&&p.Appearance<=Look.Heretical)return p.Appearance;
   return Look.Automatic;
  }
  public void Set(string campaign,string id,Look value){
   if(string.IsNullOrEmpty(campaign)||string.IsNullOrEmpty(id))return;
   Profiles.RemoveAll(p=>p==null||(p.Campaign==campaign&&p.Unit==id));
   if(value>=Look.Default&&value<=Look.Heretical)Profiles.Add(new Profile{Campaign=campaign,Unit=id,Appearance=value});
  }
 }
 public static class Models {
  // Master_Keystone* -> SoulMark Faith, Hope, Corruption -> pet feature -> PetPolymorphRTBuff.
  static readonly Dictionary<PetType,string[]> ids=new Dictionary<PetType,string[]>{
   {PetType.Mastiff,new[]{"3bbdea2e6c4d5054e8a1d972109ad7d8","599f47d15a5a9c44db032d394aa2d95d","40e5dcfb72173c24391252b0139f2f69"}},
   {PetType.Eagle,new[]{"d95312b9a1d25ca49b3356438016f212","3e837947a97ebfa43bf3f8b456d7247e","d44c0ef5c79367244bc65db4dbe501e7"}},
   {PetType.Raven,new[]{"9580e7f78578ecd4987c5b74e1797c15","6f73784350ac39c44985255e4a3fba3a","09cedb0e207341c4880f36163a43c463"}},
   {PetType.ServoskullSwarm,new[]{"bba9ce47ab104224ebda5721714e19d3","48506cc2ae34f6243ae27be5533f55a3","3ecfe8d4dcadd7c408378d7239ed0f34"}}
  };
  public static string Resolve(PetType type,Look look,string original){
   if(look==Look.Automatic||!ids.TryGetValue(type,out var row))return null;
   if(look==Look.Default)return original;
   return look>=Look.Dogmatic&&look<=Look.Heretical?row[(int)look-2]:null;
  }
 }
 // One additional bundle request per distinct replacement, shared by all
 // its users. A hidden view can survive several area/scene load cycles.
 public sealed class ModelCache<T> where T:class {
  readonly Dictionary<string,T> held=new Dictionary<string,T>();
  public bool Keep(string id,Func<string,T> acquire,Func<T,bool> alive){
   if(string.IsNullOrEmpty(id))return false;
   if(held.TryGetValue(id,out var value)&&alive(value))return true;
   held.Remove(id);
   value=acquire(id);
   if(!alive(value))return false;
   held.Add(id,value);
   return true;
  }
  public void ReleaseAll(Func<T,bool> alive,Action<string> release){
   foreach(var pair in held.ToArray()){
    held.Remove(pair.Key);
    if(alive(pair.Value))release(pair.Key);
   }
  }
 }
 public static class Main {
  static readonly ModelCache<AssetBundle> models=new ModelCache<AssetBundle>();
  static readonly Dictionary<string,string> combatState=new Dictionary<string,string>();
  static bool Alive(AssetBundle b)=>b;
  static bool KeepModel(string id){
   if(models.Keep(id,BundlesLoadService.Instance.RequestBundleForAsset,Alive))return true;
   Error(new InvalidOperationException("Cannot retain pet model "+id+". Using vanilla model."));
   return false;
  }
  static Settings settings;
  static UnityModManager.ModEntry entry;
  static bool enabled=true;
  static float next;
  static int filter;
  static string campaign,selected;
  static readonly string[] filters={"Party","All companions"},labels=Enum.GetNames(typeof(Look));
  static readonly List<BaseUnitEntity> party=new List<BaseUnitEntity>(),roster=new List<BaseUnitEntity>();
  static readonly HashSet<string> errors=new HashSet<string>();
  static readonly HashSet<string> pending=new HashSet<string>();
  static readonly Dictionary<string,UnitEntityView> seen=new Dictionary<string,UnitEntityView>();
  static void Error(Exception ex){if(errors.Add(ex.Message))entry.Logger.Error(ex.ToString());}
  public static bool Load(UnityModManager.ModEntry mod){
   entry=mod;
   settings=UnityModManager.ModSettings.Load<Settings>(mod)??new Settings();
   if(settings.Profiles==null)settings.Profiles=new List<Profile>();
   var harmony=new Harmony(mod.Info.Id);
   try{
    harmony.Patch(AccessTools.DeclaredMethod(typeof(PartUnitViewSettings),"Instantiate"),transpiler:new HarmonyMethod(typeof(Main),"SelectModel"));
    harmony.Patch(AccessTools.DeclaredMethod(typeof(PetPolymorphRTBuff),"GetPrefab"),postfix:new HarmonyMethod(typeof(Main),"Aligned"));
    mod.OnGUI=Draw;
    mod.OnSaveGUI=e=>settings.Save(e);
    mod.OnUpdate=(e,dt)=>{
     if(Time.realtimeSinceStartup<next)return;
     next=Time.realtimeSinceStartup+0.6f;
     try{Sync();}catch(Exception ex){Error(ex);}
    };
    mod.OnToggle=(e,on)=>{
     enabled=on;next=0;seen.Clear();
     if(!on)try{
      foreach(var u in roster)if(settings.Get(campaign,u.UniqueId)!=Look.Automatic)pending.Add(u.UniqueId);
      Sync();
     }catch(Exception ex){Error(ex);}
     return true;
    };
    return true;
   }catch(Exception ex){harmony.UnpatchAll(mod.Info.Id);Error(ex);return false;}
  }
  static string Target(BaseUnitEntity pet){
   if(!enabled||pet==null||settings.Profiles.Count==0)return null;
   var master=pet.Master;
   if(master==null||!Game.HasInstance)return null;
   var look=settings.Get(Game.Instance.Player?.GameId,master.UniqueId);
   if(look==Look.Automatic)return null;
   var part=master.GetOptional<UnitPartPetOwner>();
   if(part==null||part.PetUnit!=null&&part.PetUnit!=pet)return null;
   return Models.Resolve(part.PetType,look,pet.Blueprint.Prefab?.AssetId);
  }
  // Normal pets and pets with a vanilla conviction use separate creation paths.
  // Never edit a shared blueprint, the owner's features or the saved custom prefab.
  static IEnumerable<CodeInstruction> SelectModel(IEnumerable<CodeInstruction> code){
   var getter=AccessTools.PropertyGetter(typeof(PartUnitViewSettings),"PrefabGuid");
   var replacement=AccessTools.DeclaredMethod(typeof(Main),"Normal");
   bool found=false;
   foreach(var ins in code){
    if(ins.Calls(getter)){
     ins.opcode=System.Reflection.Emit.OpCodes.Call;
     ins.operand=replacement;
     found=true;
    }
    yield return ins;
   }
   if(!found)throw new MissingMethodException("Pet view factory changed");
  }
  static string Normal(PartUnitViewSettings view){
   string original=view.PrefabGuid;
   try{
    if(!enabled||settings.Profiles.Count==0)return original;
    var id=Target(view.Owner as BaseUnitEntity);
    if(!string.IsNullOrEmpty(id)&&id!=original&&new UnitViewLink{AssetId=id}.Exists()&&KeepModel(id))return id;
   }catch(Exception ex){Error(ex);}
   return original;
  }
  static void Aligned(Kingmaker.Mechanics.Entities.AbstractUnitEntity __0,ref UnitViewLink __result){
   try{
    var id=Target(__0 as BaseUnitEntity);
    if(string.IsNullOrEmpty(id)||id==__result?.AssetId)return;
    var link=new UnitViewLink{AssetId=id};
    if(link.Exists()&&KeepModel(id))__result=link;
   }catch(Exception ex){Error(ex);}
  }
  static void Add(BaseUnitEntity unit,bool active){
   if(unit==null||string.IsNullOrEmpty(unit.UniqueId))return;
   if(!roster.Contains(unit))roster.Add(unit);
   if(active&&!party.Contains(unit))party.Add(unit);
  }
  static void Sync(){
   var player=Game.HasInstance?Game.Instance.Player:null;
   var main=player?.MainCharacterEntity;
   roster.Clear();party.Clear();
   if(main==null||string.IsNullOrEmpty(player.GameId)||Game.Instance.IsUnloading){
    combatState.Clear();
    if(main==null&&Game.IsInMainMenu)
     models.ReleaseAll(Alive,id=>BundlesLoadService.Instance.UnloadBundleForAsset(id));
    seen.Clear();pending.Clear();campaign=selected=null;return;
   }
   if(campaign!=player.GameId){campaign=player.GameId;selected=null;seen.Clear();pending.Clear();}
   Add(main,true);
   foreach(var u in player.Party)Add(u,true);
   foreach(var u in player.ActiveCompanions)Add(u,false);
   foreach(var u in player.RemoteCompanions)Add(u,false);
   if(enabled&&player.IsInCombat&&Game.Instance.CurrentMode==Kingmaker.GameModes.GameModeType.Default){
    foreach(var owner in party){
     if(settings.Get(campaign,owner.UniqueId)==Look.Automatic)continue;
     try{CheckCombatView(owner);}catch(Exception ex){Error(ex);}
    }
   }else combatState.Clear();
   if((pending.Count==0&&(!enabled||settings.Profiles.Count==0))||player.IsInCombat||Game.Instance.CurrentMode!=Kingmaker.GameModes.GameModeType.Default)return;
   foreach(var owner in roster){
    var id=owner.UniqueId;
    if(!pending.Contains(id)&&(!enabled||settings.Get(campaign,id)==Look.Automatic))continue;
    try{Refresh(owner,id);}catch(Exception ex){Error(ex);}
   }
  }
  // Diagnostic only. Do not force a hidden unit into play or replace a
  // view while combat commands can still reference its animation manager.
  static void CheckCombatView(BaseUnitEntity owner){
   var part=owner.GetOptional<UnitPartPetOwner>();
   var pet=part?.PetUnit;
   if(pet==null||pet.Master!=owner||part.PetType==PetType.Servitor)return;
   var view=pet.View;
   string state=part.PetType+" inGame="+pet.IsInGame+" combat="+pet.IsInCombat;
   if(!view)state+=" no view";
   else{
    int total=0,missing=0,active=0;
    foreach(var r in view.Renderers){
     if(!r)continue;
     if(r is SkinnedMeshRenderer skin){if(!skin.sharedMesh)missing++;}
     else if(r is MeshRenderer){
      var filter=r.GetComponent<MeshFilter>();
      if(!filter)continue;
      if(!filter.sharedMesh)missing++;
     }else continue;
     total++;
     if(r.enabled&&r.gameObject.activeInHierarchy)active++;
    }
    state+=" "+view.name+" visible="+view.IsVisible+" active="+active+"/"+total+" missingMeshes="+missing;
   }
   if(combatState.TryGetValue(owner.UniqueId,out var last)&&last==state)return;
   combatState[owner.UniqueId]=state;
   entry.Logger.Log("Combat pet "+state);
  }
  static void Refresh(BaseUnitEntity owner,string id){
   var pet=owner.GetOptional<UnitPartPetOwner>()?.PetUnit;
   if(pet==null||pet.Master!=owner||!pet.IsInGame||pet.IsInCombat)return;
   if(owner.GetOptional<UnitPartPetOwner>().PetType==PetType.Servitor){pending.Remove(id);return;}
   var old=pet.View;
   if(!old||!old.gameObject.activeInHierarchy)return;
   bool changed=pending.Contains(id);
   if(!changed&&seen.TryGetValue(id,out var previous)&&previous==old)return;
   var target=Target(pet);
   if(!changed&&string.IsNullOrEmpty(target))return;
   if(!string.IsNullOrEmpty(target)){
    var link=new UnitViewLink{AssetId=target};
    if(!link.Exists()||!KeepModel(target))return;
    var prefab=link.Load();
    if(!prefab)return;
    if(old.name==prefab.name||old.name==prefab.name+"(Clone)"){
     seen[id]=old;pending.Remove(id);return;
    }
   }
   // Use the game's ChangeAppearance sequence once, outside combat and menus.
   // Automatic runs the vanilla view factory with no substitution.
   var fresh=pet.CreateView();
   if(!fresh)return;
   seen[id]=old;pending.Remove(id);
   var scene=old.gameObject.scene;
   if(scene.IsValid()&&scene.isLoaded&&scene!=fresh.gameObject.scene)
    SceneManager.MoveGameObjectToScene(fresh.gameObject,scene);
   fresh.transform.SetPositionAndRotation(old.transform.position,old.transform.rotation);
   pet.ReplaceView(fresh);
   seen[id]=fresh;
  }
  static void Draw(UnityModManager.ModEntry mod){
   if(roster.Count==0){GUILayout.Label("Load a game to choose a character.");return;}
   filter=GUILayout.SelectionGrid(filter,filters,2,GUILayout.Width(340));
   var list=filter==0?party:roster;
   if(list.Count==0)return;
   int index=Math.Max(0,list.FindIndex(x=>x.UniqueId==selected));
   string[] names=list.Select(x=>x.CharacterName).ToArray();
   int pick=GUILayout.SelectionGrid(index,names,Math.Min(5,names.Length));
   if(pick<0||pick>=list.Count)return;
   var unit=list[pick];selected=unit.UniqueId;
   GUILayout.Space(10);
   GUILayout.Label("Pet appearance");
   var before=settings.Get(campaign,selected);
   int choice=GUILayout.SelectionGrid((int)before,labels,5);
   if(choice>=0&&choice<labels.Length&&choice!=(int)before){
    settings.Set(campaign,selected,(Look)choice);
    var current=unit.GetOptional<UnitPartPetOwner>()?.PetUnit;
    if(current!=null&&current.View)pending.Add(selected);
    else pending.Remove(selected);
    next=0;settings.Save(mod);
   }
   GUILayout.Label("Automatic follows the game. Default forces the original pet appearance.");
   var part=unit.GetOptional<UnitPartPetOwner>();
   if(part==null||part.PetUnit==null)GUILayout.Label("No current pet. Your choice applies when a supported pet joins.");
   else if(part.PetType==PetType.Servitor)GUILayout.Label("Servitors have no conviction models.");
   else if(pending.Contains(selected))GUILayout.Label("Waiting for the pet to be visible during exploration.");
  }
 }
}


