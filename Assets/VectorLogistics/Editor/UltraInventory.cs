using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
using VectorLogistics.Runtime;

namespace VectorLogistics.Editor
{
    public static class UltraInventory
    {
        private const string ContentPath=ContentBuilder.Root+"/Content/M0Content.asset";

        public static void Export()
        {
            var output=Environment.GetCommandLineArgs().Single(arg=>arg.StartsWith("--ultra-inventory=",StringComparison.Ordinal));
            string path=Path.GetFullPath(output.Substring("--ultra-inventory=".Length));
            var content=AssetDatabase.LoadAssetAtPath<M0Content>(ContentPath);
            var scenes=EditorBuildSettings.scenes.Where(scene=>scene.enabled).Select(scene=>scene.path).ToArray();
            var prefabs=content.Models.Select((model,index)=>new
            {
                index,name=model.name,
                source=AssetDatabase.GetAssetPath(model),
                lods=model.GetComponent<LODGroup>()?.GetLODs().Select(lod=>new
                {
                    screenHeight=lod.screenRelativeTransitionHeight,
                    triangles=lod.renderers.Select(renderer=>renderer.GetComponent<MeshFilter>()?.sharedMesh)
                        .Where(mesh=>mesh!=null).Sum(mesh=>Enumerable.Range(0,mesh.subMeshCount)
                            .Sum(submesh=>(long)mesh.GetIndexCount(submesh)/3))
                }).ToArray()
            }).ToArray();
            var rows=RequiredVisuals()
                .Concat(prefabs.Select(prefab=>new Visual("prefab",prefab.name,"Default","Visible",prefab.source)))
                .OrderBy(row=>row.VisualId,StringComparer.Ordinal).ToArray();
            if(rows.Select(row=>row.VisualId).Distinct(StringComparer.Ordinal).Count()!=rows.Length)
                throw new InvalidDataException("Duplicate Ultra visual ID");

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path,SystemJson.Write(new
            {
                schema=1,editor=Application.unityVersion,baselineContentBuild=content.BuildId,sourceRoot=ContentBuilder.Root,
                scenes,scenePrefabs=AssetDatabase.GetDependencies(scenes)
                    .Where(dependency=>dependency.EndsWith(".prefab",StringComparison.Ordinal)).ToArray(),
                prefabs,procedural=HighDetailSourceExport.Inventory(content.WorldShader),
                visuals=rows.Select(row=>new
                {
                    visualId=row.VisualId,family=row.Family,variant=row.Variant,stage=row.Stage,source=row.Source,
                    ultraAsset=(string)null,ultraLods=Array.Empty<string>(),playerEvidence=(string)null
                })
            }));
            Debug.Log("ULTRA_INVENTORY_EXPORTED "+rows.Length);
        }

        private static IEnumerable<Visual> RequiredVisuals()
        {
            const string world="Runtime/Views/WorldView.cs";
            const string freight="Runtime/Views/FreightWorldView.cs";
            const string town="Runtime/Views/TownArt.cs";
            const string preview="Runtime/Views/BuildingPreviewView.cs";
            yield return new Visual("wildlife","Crow","Default","Visible","Art/Wildlife",WildlifeRig.Crow);
            yield return new Visual("wildlife","RoeDeer","Default","Visible","Art/Wildlife",WildlifeRig.Deer);
            foreach(BuildingKind kind in Enum.GetValues(typeof(BuildingKind)))
            {
                string source=kind<BuildingKind.FreightStation?world:kind<=BuildingKind.BridgeSixteen?freight:town;
                foreach(Stage stage in Enum.GetValues(typeof(Stage)))
                    yield return new Visual("building",kind.ToString(),"Default",stage.ToString(),source);
                if(kind>=BuildingKind.Warehouse&&kind<=BuildingKind.Steelworks||kind>=BuildingKind.Residence)
                {
                    yield return new Visual("preview",kind.ToString(),"Default","Valid",preview);
                    yield return new Visual("preview",kind.ToString(),"Default","Blocked",preview);
                }
            }

            foreach(TransportMode mode in Enum.GetValues(typeof(TransportMode)))
                for(int span=1;span<=FreightRules.MaxBridgeSpan;span++)
                    foreach(Stage stage in new[]{Stage.Site,Stage.Frame,Stage.Ready})
                        yield return new Visual("link",mode.ToString(),span.ToString(System.Globalization.CultureInfo.InvariantCulture),stage.ToString(),freight);
            foreach(string variant in new[]{"StationMirrored","SidingMarker","BridgeSupports","BridgeSide","RoadJunction","ClosingLink"})
                yield return new Visual("network",variant,"Default","Visible",freight);
            foreach(VehicleKind vehicle in Enum.GetValues(typeof(VehicleKind)))
                foreach(VehicleStatus status in Enum.GetValues(typeof(VehicleStatus)))
                    yield return new Visual("vehicle",vehicle.ToString(),"Default",status.ToString(),world);
            foreach(FreightClass carrier in Enum.GetValues(typeof(FreightClass)))
                foreach(string pose in new[]{"Empty","Loaded","Loading","Unloading"})
                    yield return new Visual("freight",carrier.ToString(),"Default",pose,freight);
            foreach(WorkerTask task in Enum.GetValues(typeof(WorkerTask)))
                yield return new Visual("person","Worker","Default",task.ToString(),world);
            foreach(string pose in new[]{"Entering","Boarding","Sheltered"})
                yield return new Visual("person","Worker","Default",pose,world);
            foreach(Resource resource in Enum.GetValues(typeof(Resource)))
                foreach(string context in new[]{"Stored","Carried","InVehicle"})
                    yield return new Visual("cargo",resource.ToString(),context,"Visible",world+"; "+freight);
            foreach(Surface surface in Enum.GetValues(typeof(Surface)))
                foreach(string location in new[]{"Inside","Exterior"})
                    yield return new Visual("surface",surface.ToString(),location,"Visible",world);
            foreach(string variant in new[]{"River","Lake","Shore","Foam"})
                yield return new Visual("water",variant,"Default","Visible","Runtime/Views/WaterLandscape.cs");
            foreach(string variant in new[]{"Fence","Border","ExteriorTerrain","ExteriorWater","ExteriorVegetation"})
                yield return new Visual("world",variant,"Default","Visible",world);
            foreach(WeatherKind weather in Enum.GetValues(typeof(WeatherKind)))
                yield return new Visual("weather",weather.ToString(),"Default","Visible","Runtime/Views/WorldWeather.cs");
            foreach(string variant in new[]{"Dawn","Day","Dusk","Night"})
                yield return new Visual("light",variant,"Default","Visible","Runtime/Views/DayNightController.cs");
            foreach(RegionalEventKind kind in Enum.GetValues(typeof(RegionalEventKind)))
                foreach(RegionalEventPhase phase in Enum.GetValues(typeof(RegionalEventPhase)))
                    yield return new Visual("event",kind.ToString(),"Default",phase.ToString(),"Runtime/Views/"+(kind==RegionalEventKind.Fire?"ForestFireView.cs":"WorldView.cs"));
        }

        private sealed class Visual
        {
            internal readonly string Family,Variant,Stage,Source,VisualId;

            internal Visual(string family,string kind,string variant,string stage,string source,string id=null)
            {
                Family=family;
                Variant=variant;
                Stage=stage;
                Source=source;
                VisualId=id??family+"."+kind+"."+variant+"."+stage;
            }
        }
    }
}
