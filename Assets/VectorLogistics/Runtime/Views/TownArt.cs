using System;
using System.Collections.Generic;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    [Serializable] public sealed class TownBox
    {
        public int Finish, Stage;
        public float X,Y,Z,Width,Height,Length;
        public bool Detail;
    }
    [Serializable] public sealed class TownModelSource {public string Kind;public TownBox[] Boxes;}
    [Serializable] public sealed class TownKitSource {public TownModelSource[] Models;}
    internal static class TownArt
    {
        public static Vector3 FitLegacyLot(Transform root,GameConfig config,BuildingKind kind,Bounds body,Vector3 origin,Quaternion rotation)
        {
            if(config.Town==null||kind<BuildingKind.Warehouse||kind>BuildingKind.Steelworks)return origin;
            var definition=config.Definition(kind);
            float scale=Mathf.Min(1,(definition.Width*4-.7f)/body.size.x,(definition.Height*4-.7f)/body.size.z);
            root.localScale=new Vector3(scale,1,scale);
            var center=new Vector3((definition.Width-1)*2,0,(definition.Height-1)*2);
            var offset=center-new Vector3(body.center.x*scale,0,body.center.z*scale);
            var position=origin+rotation*offset;root.SetPositionAndRotation(position,rotation);return position;
        }
        private static TownKitSource source;
        public static Mesh Build(FreightArt art,BuildingKind kind,Stage stage,bool low,out Bounds[] solids)
        {
            if(source==null)source=JsonUtility.FromJson<TownKitSource>(Resources.Load<TextAsset>("TownKit").text);
            var definition=Array.Find(source.Models,m=>m.Kind==kind.ToString());var bounds=new List<Bounds>();
            foreach(var box in definition.Boxes)if(box.Stage<=(int)stage&&box.Height>.24f&&(!low||!box.Detail))bounds.Add(new Bounds(new Vector3(box.X,box.Y,box.Z),new Vector3(box.Width,box.Height,box.Length)));
            solids=bounds.ToArray();
            return art.Mesh("Town "+kind+" "+stage+" "+low,f=>{
                foreach(var b in definition.Boxes)if(b.Stage<=(int)stage&&(!low||!b.Detail))f.Box((FreightArt.Finish)b.Finish,b.X,b.Y,b.Z,b.Width,b.Height,b.Length);
            });
        }
    }
    public sealed partial class WorldView
    {
        private void DecorateTownProfession(Worker worker,GameObject obj)
        {
            if(state.Town==null||worker.Profession!=Profession.Service||obj.transform.Find("Torso/ServiceSatchel")!=null)return;
            EnsureFreightArt();
            foreach(bool low in new[]{false,true})
            {
                var torso=obj.transform.Find(low?"LOD1_Torso":"Torso");if(torso==null)continue;
                var mesh=freightArt.Mesh("Original service satchel "+low,f=>{
                    f.Box(FreightArt.Finish.Enamel,.20f,.31f,.29f,.30f,.28f,.14f);
                    f.Box(FreightArt.Finish.Ivory,.20f,.45f,.29f,.32f,.04f,.15f);
                    if(!low)f.Box(FreightArt.Finish.Zinc,.20f,.62f,.22f,.045f,.32f,.035f);
                });
                freightArt.Attach(torso,low?"LOD1_ServiceSatchel":"ServiceSatchel",mesh);
            }
        }
        private void PresentTown(bool snap)
        {
            if(state.Town==null)return;EnsureFreightArt();
            foreach(var b in state.Buildings)
            {
                bool industrial=state.Industry!=null&&IndustryArt.HasModel(b.Kind);
                if((!TownRules.IsBuilding(b.Kind)&&!industrial)||b.Stage==Stage.Cancelled)continue;
                seen.Add(b.Id);string key="Town "+b.Kind+" "+b.Stage;
                if(!entities.TryGetValue(b.Id,out var obj)||models[b.Id]!=key)
                {
                    if(obj!=null){rendererCache.Remove(obj.GetInstanceID());Destroy(obj);}
                    obj=new GameObject(key,typeof(EntityIdentity),typeof(BoxCollider),typeof(VisualGeometry),typeof(LODGroup));obj.transform.SetParent(transform,false);obj.GetComponent<EntityIdentity>().Id=b.Id;
                    Bounds[] solids;
                    var lod0=industrial?IndustryArt.Build(freightArt,b.Kind,b.Stage,false,out solids):TownArt.Build(freightArt,b.Kind,b.Stage,false,out solids);
                    var lod1=industrial?IndustryArt.Build(freightArt,b.Kind,b.Stage,true,out _):TownArt.Build(freightArt,b.Kind,b.Stage,true,out _);
                    var a=freightArt.Attach(obj.transform,"Town",lod0);var z=freightArt.Attach(obj.transform,"LOD1_Town",lod1);
                    var lod=obj.GetComponent<LODGroup>();lod.SetLODs(new[]{new LOD(.10f,new Renderer[]{a}),new LOD(.015f,new Renderer[]{z})});lod.RecalculateBounds();lod.ForceLOD(LowProfile?1:-1);
                    var geometry=obj.GetComponent<VisualGeometry>();geometry.ModelName=b.Kind.ToString();geometry.Body=lod0.bounds;geometry.Solids=solids;
                    var collider=obj.GetComponent<BoxCollider>();collider.center=lod0.bounds.center;collider.size=lod0.bounds.size;
                    entities[b.Id]=obj;models[b.Id]=key;animations[b.Id]=new WorldObjectAnimation(obj,key,b.Id);
                }
                positions[b.Id]=Position(b.Origin);obj.transform.SetPositionAndRotation(positions[b.Id],transform.rotation*Quaternion.Euler(0,-b.Rotation*90,0));
            }
        }
        private bool VisibleTownWorker(Worker w)=>state.Town==null?w.Employed:state.Town.People.Exists(p=>p.WorkerId==w.Id&&p.Presence==Presence.OnMap);
    }
}
