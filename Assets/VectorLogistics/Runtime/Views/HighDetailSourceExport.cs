#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using VectorLogistics.Core;

namespace VectorLogistics.Runtime
{
    public static class HighDetailSourceExport
    {
        // The source envelope is derived from the same dimensions the views validate.
        public static void Export(Shader shader,string path)
        {
            var art=new FreightArt(shader);
            var records=CollectMeshes(art).Select(mesh=>new
            {
                name=mesh.name.Replace(' ','_'),
                coordinates=mesh.vertices.Select(p=>new[]{p.x,p.y,p.z}),
                uv=mesh.uv.Select(p=>new[]{p.x,p.y}),
                triangles=mesh.triangles,
            });
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path,Infrastructure.SystemJson.Write(records));
        }

        public static object Inventory(Shader shader)
        {
            var art=new FreightArt(shader);
            return CollectMeshes(art).Select(mesh=>new
            {
                name=mesh.name,
                center=new[]{mesh.bounds.center.x,mesh.bounds.center.y,mesh.bounds.center.z},
                size=new[]{mesh.bounds.size.x,mesh.bounds.size.y,mesh.bounds.size.z},
                triangles=Enumerable.Range(0,mesh.subMeshCount).Sum(submesh=>(long)mesh.GetIndexCount(submesh)/3)
            }).ToArray();
        }

        private static IEnumerable<Mesh> CollectMeshes(FreightArt art)
        {
            var meshes=new HashSet<Mesh>();
            foreach(BuildingKind kind in Enum.GetValues(typeof(BuildingKind)))
                foreach(Stage stage in new[]{Stage.Site,Stage.Frame,Stage.Ready})
                {
                    if(TownRules.IsBuilding(kind)) meshes.Add(TownArt.Build(art,kind,stage,false,out _));
                    if(IndustryArt.HasModel(kind)) meshes.Add(IndustryArt.Build(art,kind,stage,false,out _));
                }
            foreach(bool rail in new[]{false,true})
            {
                meshes.Add(art.Wheel(rail,false));
                foreach(bool dump in new[]{false,true})
                {
                    meshes.Add(art.Carrier(rail,dump,false));
                    meshes.Add(art.Bed(rail,dump));
                }
                foreach(int span in Enumerable.Range(1,FreightRules.MaxBridgeSpan))
                    for(int stage=0;stage<3;stage++)
                    {
                        meshes.Add(art.Link(span*4,span>1,rail,stage,false,false));
                        if(span==1) meshes.Add(art.Link(span*4,false,rail,stage,true,false));
                    }
            }
            foreach(bool mirror in new[]{false,true})
                for(int stage=0;stage<3;stage++)meshes.Add(art.Station(stage,false,mirror));

            return meshes.OrderBy(mesh=>mesh.name,StringComparer.Ordinal);
        }
    }
}
#endif
