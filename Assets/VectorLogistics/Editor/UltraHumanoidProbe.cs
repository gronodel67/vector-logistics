using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Editor
{
    public static class UltraHumanoidProbe
    {
        public static void Run()
        {
            const string argument="--ultra-worker-probe=";
            string directory=Path.GetFullPath(Environment.GetCommandLineArgs()
                .Single(arg=>arg.StartsWith(argument,StringComparison.Ordinal)).Substring(argument.Length));
            var sources=Directory.GetFiles(directory,"*.fbx",SearchOption.AllDirectories)
                .OrderBy(path=>path,StringComparer.Ordinal).ToArray();
            if(sources.Length==0)throw new InvalidDataException("No pilot FBX files");

            string folderName="_UltraHumanoidProbe_"+Guid.NewGuid().ToString("N");
            string folder=AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets",folderName));
            if(folder!="Assets/"+folderName)throw new InvalidOperationException("Could not create pilot import directory");
            try
            {
                var reports=sources.Select((source,index)=>
                {
                    string asset=folder+"/"+index+"-"+Path.GetFileName(source);
                    File.Copy(source,asset);
                    AssetDatabase.ImportAsset(asset,ImportAssetOptions.ForceSynchronousImport);
                    if(!(AssetImporter.GetAtPath(asset) is ModelImporter importer))
                        throw new InvalidDataException("Model importer unavailable for "+source);
                    importer.animationType=ModelImporterAnimationType.Human;
                    importer.avatarSetup=ModelImporterAvatarSetup.CreateFromThisModel;
                    importer.importAnimation=false;
                    importer.materialImportMode=ModelImporterMaterialImportMode.None;
                    importer.SaveAndReimport();
                    var avatar=AssetDatabase.LoadAllAssetsAtPath(asset).OfType<Avatar>().FirstOrDefault();
                    var model=AssetDatabase.LoadAssetAtPath<GameObject>(asset);
                    var renderers=model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    return new
                    {
                        source=Path.GetFileName(source),sha256=ContentBuilder.HashFile(source),
                        valid=avatar!=null&&avatar.isValid,isHuman=avatar!=null&&avatar.isHuman,
                        meshes=renderers.Select(renderer=>new
                        {
                            name=renderer.name,bones=renderer.bones.Length,
                            triangles=Enumerable.Range(0,renderer.sharedMesh.subMeshCount)
                                .Sum(slot=>(long)renderer.sharedMesh.GetIndexCount(slot)/3)
                        }).ToArray()
                    };
                }).ToArray();
                File.WriteAllText(Path.Combine(directory,"humanoid-probe.json"),SystemJson.Write(new
                {
                    editor=Application.unityVersion,reports
                }));
                Debug.Log("ULTRA_HUMANOID_PROBE "+reports.Count(report=>report.valid&&report.isHuman)+"/"+reports.Length);
            }
            finally{AssetDatabase.DeleteAsset(folder);}
        }
    }
}
