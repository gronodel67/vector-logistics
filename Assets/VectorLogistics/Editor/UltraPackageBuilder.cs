using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using VectorLogistics.Infrastructure;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;

namespace VectorLogistics.Editor
{
    internal static class UltraPackageBuilder
    {
        [Serializable] private sealed class PreparedCatalog
        {
            public string Version;
            public PreparedVisual[] Visuals;
        }

        [Serializable] private sealed class PreparedVisual
        {
            public string VisualId,Folder,Group;
            public int Levels;
            public bool Humanoid;
        }

        internal static void Build(string input,string output,BuildTarget target)
        {
            string platform = PlatformName(target);

            var plan=JsonUtility.FromJson<PreparedCatalog>(File.ReadAllText(Path.Combine(input,"catalog.json")));
            if(plan==null||string.IsNullOrWhiteSpace(plan.Version)||plan.Visuals==null||plan.Visuals.Length==0)
                throw new InvalidDataException("Ultra source catalog missing");
            var lut=plan.Visuals.OrderBy(visual=>visual.VisualId,StringComparer.Ordinal).ToArray();
            var keys=new HashSet<string>(StringComparer.Ordinal);
            string folderName="_UltraBuild_"+Guid.NewGuid().ToString("N");
            string temporary=AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets",folderName));
            if(temporary!="Assets/"+folderName)throw new InvalidOperationException("Cannot create Ultra staging assets");
            try
            {
                var groups=new SortedDictionary<string,List<string>>(StringComparer.Ordinal);
                var builtPrefabs=new Dictionary<string,string>(StringComparer.Ordinal);
                var catalog=ScriptableObject.CreateInstance<UltraCatalog>();
                catalog.Version=plan.Version;
                catalog.Pilot=true;
                catalog.Pipeline=CreatePipeline(temporary);
                catalog.PostProcessing=CreatePostProcessing(temporary);
                catalog.ShaderVariants=CreateShaderVariants(temporary);
                var visuals=new List<UltraVisual>();
                foreach(var row in lut)
                {
                    if(!keys.Add(row.VisualId)||!ValidName(row.Folder)||!ValidName(row.Group)||row.Group=="catalog"||
                        row.Levels<3||row.Levels>4)
                        throw new InvalidDataException("Invalid Ultra visual source: "+row.VisualId);
                    string folder=temporary+"/asset-"+visuals.Count;
                    AssetDatabase.CreateFolder(temporary,Path.GetFileName(folder));
                    var prefab=CreatePrefab(Path.Combine(input,row.Folder),folder,row);
                    string bundle=row.Group+".bundle";
                    if(!groups.TryGetValue(bundle,out var assets))groups.Add(bundle,assets=new List<string>());
                    string prefabPath=AssetDatabase.GetAssetPath(prefab);
                    assets.Add(prefabPath);
                    builtPrefabs[row.VisualId]=prefabPath;
                    visuals.Add(new UltraVisual{VisualId=row.VisualId,Prefab=prefab,Humanoid=row.Humanoid});
                }
                ComposeSubVisuals(temporary,builtPrefabs,groups,visuals);
                visuals.Sort((left,right)=>string.CompareOrdinal(left.VisualId,right.VisualId));
                catalog.Visuals=visuals.ToArray();
                string catalogPath=temporary+"/Catalog.asset";
                AssetDatabase.CreateAsset(catalog,catalogPath);
                AssetDatabase.SaveAssets();
                var builds=groups.Select(group=>new AssetBundleBuild
                {
                    assetBundleName=group.Key,assetNames=group.Value.ToArray()
                }).Append(new AssetBundleBuild
                {
                    assetBundleName=UltraManifest.CatalogBundle,
                    assetNames=new[]{catalogPath},
                    addressableNames=new[]{UltraManifest.CatalogAddress}
                }).ToArray();
                Directory.CreateDirectory(output);
                var built=BuildPipeline.BuildAssetBundles(output,builds,BuildAssetBundleOptions.ChunkBasedCompression|BuildAssetBundleOptions.StrictMode,target);
                if(built==null)throw new InvalidOperationException("Ultra bundle build failed");
                WriteManifest(plan.Version,output,platform,built);
                Debug.Log("ULTRA_PACKAGE_BUILT "+catalog.Version+" "+catalog.Visuals.Length+" "+target);
            }
            finally{AssetDatabase.DeleteAsset(temporary);}
        }

        private static bool ValidName(string value)=>!string.IsNullOrEmpty(value)&&value.Length<=48&&
            value.All(character=>character>='a'&&character<='z'||character>='0'&&character<='9'||character=='-');

        private static UniversalRenderPipelineAsset CreatePipeline(string path)
        {
            var source=AssetDatabase.LoadAssetAtPath<UniversalRendererData>(ContentBuilder.Root+"/Art/Rendering/M0MediumRenderer.asset");
            if(source==null)throw new InvalidDataException("Medium renderer source unavailable");
            var renderer=Object.Instantiate(source);
            AssetDatabase.CreateAsset(renderer,path+"/UltraRenderer.asset");
            var pipeline=UniversalRenderPipelineAsset.Create(renderer);
            pipeline.supportsHDR=true;
            pipeline.msaaSampleCount=2;
            pipeline.renderScale=1;
            pipeline.shadowDistance=190;
            pipeline.shadowCascadeCount=4;
            pipeline.supportsCameraDepthTexture=true;
            pipeline.supportsCameraOpaqueTexture=true;
            AssetDatabase.CreateAsset(pipeline,path+"/UltraPipeline.asset");
            var settings=new SerializedObject(pipeline);
            settings.FindProperty("m_MainLightShadowsSupported").boolValue=true;
            settings.FindProperty("m_MainLightShadowmapResolution").intValue=4096;
            settings.FindProperty("m_SoftShadowsSupported").boolValue=true;
            settings.ApplyModifiedPropertiesWithoutUndo();
            return pipeline;
        }

        private static VolumeProfile CreatePostProcessing(string path)
        {
            var profile=ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile,path+"/UltraVolume.asset");
            var tone=profile.Add<Tonemapping>();
            tone.mode.Override(TonemappingMode.Neutral);
            AssetDatabase.AddObjectToAsset(tone,profile);
            var grade=profile.Add<ColorAdjustments>();
            grade.contrast.Override(3);
            grade.saturation.Override(-5);
            AssetDatabase.AddObjectToAsset(grade,profile);
            EditorUtility.SetDirty(profile);
            return profile;
        }

        private static ShaderVariantCollection CreateShaderVariants(string path)
        {
            var shader=Shader.Find("Universal Render Pipeline/Lit");
            if(shader==null)throw new InvalidOperationException("URP Lit unavailable");
            var variants=new ShaderVariantCollection();
            variants.Add(new ShaderVariantCollection.ShaderVariant(shader,PassType.ScriptableRenderPipeline,
                "_NORMALMAP","_METALLICSPECGLOSSMAP","_OCCLUSIONMAP"));
            AssetDatabase.CreateAsset(variants,path+"/UltraShaders.shadervariants");
            return variants;
        }

        private static GameObject CreatePrefab(string source,string path,PreparedVisual row)
        {
            if(WildlifeRig.IsWildlife(row.VisualId))return CreateWildlifePrefab(source,path,row);
            int maxTexSize=row.Group=="scenery"||row.Group=="cargo"||row.Group=="shared"||row.Group=="network"?1024:2048;
            Material material=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=row.Folder,enableInstancing=true};
            AssetDatabase.CreateAsset(material,path+"/Surface.mat");
            material.SetTexture("_BaseMap",ImportTexture(source,"base-color.*",path,true,false,maxTexSize));
            material.SetTexture("_BumpMap",ImportTexture(source,"normal.*",path,false,true,maxTexSize));
            material.SetTexture("_MetallicGlossMap",ImportTexture(source,"metallic-smoothness.png",path,false,false,maxTexSize));
            material.SetTexture("_OcclusionMap",ImportTexture(source,"occlusion.png",path,false,false,maxTexSize));
            material.SetFloat("_Smoothness",1);
            material.EnableKeyword("_NORMALMAP");
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
            material.EnableKeyword("_OCCLUSIONMAP");
            EditorUtility.SetDirty(material);

            var root=new GameObject(row.Folder,typeof(LODGroup),typeof(UltraEnvelope));
            try
            {
                var lods=new LOD[row.Levels];
                float[] heights=row.Levels==4?new[]{.14f,.055f,.018f,.004f}:new[]{.14f,.045f,.004f};
                var bounds=new Bounds();
                var meshes=new List<int>();
                Dictionary<string,Transform> skeleton=null;
                for(int level=0;level<row.Levels;level++)
                {
                    var model=ImportModel(Path.Combine(source,"lod"+level+".fbx"),path+"/lod"+level+".fbx",row.Humanoid&&level==0);
                    var shape=Object.Instantiate(model,root.transform);
                    shape.name="LOD"+level;
                    int count=0;
                    Renderer[] renderers;
                    if(row.Humanoid)
                    {
                        var skin=shape.GetComponentInChildren<SkinnedMeshRenderer>();
                        if(skin==null||skin.sharedMesh==null)throw new InvalidDataException("Skinned Ultra mesh missing: "+row.VisualId);
                        if(level==0)
                        {
                            var animator=shape.GetComponent<Animator>();
                            if(animator==null||animator.avatar==null||!animator.avatar.isValid||!animator.avatar.isHuman)
                                throw new InvalidDataException("Invalid Ultra Avatar: "+row.VisualId);
                            animator.applyRootMotion=false;
                            skeleton=skin.bones.ToDictionary(bone=>bone.name,StringComparer.Ordinal);
                        }
                        else
                        {
                            skin.bones=skin.bones.Select(bone=>skeleton[bone.name]).ToArray();
                            skin.rootBone=skeleton.TryGetValue(skin.rootBone.name,out var node)?node:skin.bones[0];
                        }
                        count=Triangles(skin.sharedMesh);
                        renderers=new Renderer[]{skin};
                    }
                    else
                    {
                        var renderersFromModel=shape.GetComponentsInChildren<MeshRenderer>();
                        count=renderersFromModel.Sum(renderer=>Triangles(renderer.GetComponent<MeshFilter>().sharedMesh));
                        renderers=renderersFromModel;
                    }
                    if(renderers.Length==0||count==0)throw new InvalidDataException("Empty Ultra mesh: "+row.VisualId);
                    foreach(var renderer in renderers)
                    {
                        var materials=renderer.sharedMaterials;
                        for(int slot=0;slot<materials.Length;slot++)materials[slot]=material;
                        renderer.sharedMaterials=materials;
                        if(level==0)
                        {
                            if(renderer==renderers[0])bounds=renderer.bounds;
                            else bounds.Encapsulate(renderer.bounds);
                        }
                    }
                    meshes.Add(count);
                    lods[level]=new LOD(heights[level],renderers);
                }
                if(meshes.Zip(meshes.Skip(1),(near,far)=>far>=near).Any(increases=>increases))
                    throw new InvalidDataException("Ultra LOD triangle budgets are unordered: "+row.VisualId);
                if(row.VisualId=="building.Sawmill.Default.Ready")
                {
                    var rollers=AddFeedRollers(root.transform,bounds,path);
                    lods[0]=new LOD(heights[0],lods[0].renderers.Concat(rollers).ToArray());
                    lods[1]=new LOD(heights[1],lods[1].renderers.Concat(rollers).ToArray());
                }
                root.GetComponent<UltraEnvelope>().Size=row.Humanoid?bounds.size:new Vector3(bounds.size.x,bounds.max.y,bounds.size.z);
                var group=root.GetComponent<LODGroup>();
                group.SetLODs(lods);
                group.RecalculateBounds();
                Debug.Log("ULTRA_VISUAL "+row.VisualId+" "+string.Join("/",meshes)+" "+bounds.ToString("F3"));
                return PrefabUtility.SaveAsPrefabAsset(root,path+"/Visual.prefab");
            }
            finally{Object.DestroyImmediate(root);}
        }

        private static GameObject CreateWildlifePrefab(string source,string path,PreparedVisual row)
        {
            var material=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=row.Folder};
            AssetDatabase.CreateAsset(material,path+"/Surface.mat");
            material.SetTexture("_BaseMap",ImportTexture(source,"base-color.*",path,true,false,2048));
            material.SetFloat("_Smoothness",.16f);
            EditorUtility.SetDirty(material);
            var paths=new string[row.Levels];
            for(int i=0;i<paths.Length;i++)
            {
                string name="lod"+i+".fbx";
                paths[i]=path+"/"+name;
                File.Copy(Path.Combine(source,name),paths[i]);
                AssetDatabase.ImportAsset(paths[i],ImportAssetOptions.ForceSynchronousImport);
                var importer=(ModelImporter)AssetImporter.GetAtPath(paths[i]);
                WildlifeModelImporter.Configure(importer,i==0);
                importer.SaveAndReimport();
            }
            var root=WildlifeAssetBuilder.Create(row.VisualId,paths,material);
            try
            {
                var group=root.GetComponent<LODGroup>();
                root.AddComponent<UltraEnvelope>().Size=Vector3.one*group.size;
                return PrefabUtility.SaveAsPrefabAsset(root,path+"/Visual.prefab");
            }
            finally{Object.DestroyImmediate(root);}
        }

        private static Renderer[] AddFeedRollers(Transform parent,Bounds bounds,string path)
        {
            var shader=Shader.Find("Universal Render Pipeline/Lit");
            var steel=new Material(shader){name="Machined steel rollers"};
            steel.SetColor("_BaseColor",new Color(.37f,.42f,.45f));
            steel.SetFloat("_Metallic",.7f);steel.SetFloat("_Smoothness",.43f);
            AssetDatabase.CreateAsset(steel,path+"/RollerSteel.mat");
            var stripe=new Material(shader){name="Pulley timing paint"};
            stripe.SetColor("_BaseColor",new Color(.27f,.15f,.037f));
            stripe.SetFloat("_Smoothness",.22f);
            AssetDatabase.CreateAsset(stripe,path+"/RollerPaint.mat");
            var result=new List<Renderer>();
            for(int index=0;index<5;index++)
            {
                var shaft=new GameObject("UltraRotor "+index).transform;
                shaft.SetParent(parent,false);
                shaft.localPosition=new Vector3(bounds.center.x,bounds.min.y+bounds.size.y*.14f,
                    bounds.center.z+bounds.extents.z*(.38f+index*.10f));
                shaft.localRotation=Quaternion.Euler(0,90,0);
                var roller=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.DestroyImmediate(roller.GetComponent<Collider>());
                roller.transform.SetParent(shaft,false);
                roller.transform.localRotation=Quaternion.Euler(90,0,0);
                float radius=bounds.size.y*.027f;
                roller.transform.localScale=new Vector3(radius*2,bounds.size.x*.17f,radius*2);
                var surface=roller.GetComponent<Renderer>();
                surface.sharedMaterial=steel;
                result.Add(surface);

                var mark=GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(mark.GetComponent<Collider>());
                mark.transform.SetParent(shaft,false);
                mark.transform.localPosition=Vector3.up*radius;
                mark.transform.localScale=new Vector3(radius*.36f,radius*.12f,bounds.size.x*.325f);
                var paint=mark.GetComponent<Renderer>();
                paint.sharedMaterial=stripe;
                result.Add(paint);
            }
            return result.ToArray();
        }

        private static int Triangles(Mesh mesh)=>Enumerable.Range(0,mesh.subMeshCount).Sum(slot=>(int)mesh.GetIndexCount(slot)/3);

        private static GameObject ImportModel(string source,string asset,bool humanoid)
        {
            File.Copy(source,asset);
            AssetDatabase.ImportAsset(asset,ImportAssetOptions.ForceSynchronousImport);
            var importer=(ModelImporter)AssetImporter.GetAtPath(asset);
            importer.importAnimation=false;
            importer.animationType=humanoid?ModelImporterAnimationType.Human:ModelImporterAnimationType.Generic;
            if(humanoid)importer.avatarSetup=ModelImporterAvatarSetup.CreateFromThisModel;
            importer.materialImportMode=ModelImporterMaterialImportMode.None;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<GameObject>(asset);
        }

        private static Texture2D ImportTexture(string source,string pattern,string path,bool color,bool normal,int maxSize)
        {
            string file=Directory.GetFiles(source,pattern).Single();
            string asset=path+"/"+Path.GetFileName(file);
            File.Copy(file,asset);
            AssetDatabase.ImportAsset(asset,ImportAssetOptions.ForceSynchronousImport);
            var importer=(TextureImporter)AssetImporter.GetAtPath(asset);
            importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
            importer.sRGBTexture=color;
            importer.mipmapEnabled=true;
            importer.streamingMipmaps=true;
            importer.maxTextureSize=maxSize;
            importer.textureCompression=TextureImporterCompression.Compressed;
            importer.crunchedCompression=false;
            importer.alphaSource=TextureImporterAlphaSource.FromInput;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(asset);
        }

        private static void ComposeSubVisuals(string temporary,Dictionary<string,string> builtPrefabs,
            SortedDictionary<string,List<string>> groups,List<UltraVisual> visuals)
        {
            if(builtPrefabs.TryGetValue("prefab.Machinery.SheaveWheel.Ready",out string sheave)
                &&builtPrefabs.TryGetValue("building.Mine.Default.Ready",out string mine))
            {
                AttachChildVisual(mine,sheave,"UltraRotorSheave",new Vector3(0,.81f,-.14f),Vector3.zero,Vector3.one*.24f);
            }
            if(builtPrefabs.TryGetValue("prefab.Machinery.ExhaustFan.Ready",out string fan))
            {
                var targets=new (string Id,Vector3 Pos,Vector3 Rot,float Scale)[]{
                    ("building.CoalMine.Default.Ready",new Vector3(.26f,.17f,.22f),Vector3.zero,.14f),
                    ("building.Steelworks.Default.Ready",new Vector3(.22f,.21f,.42f),Vector3.zero,.15f),
                    ("building.PartsPlant.Default.Ready",new Vector3(.18f,.28f,.32f),Vector3.zero,.14f),
                    ("building.ChemicalPlant.Default.Ready",new Vector3(-.18f,.18f,.28f),Vector3.zero,.14f),
                    ("building.Refinery.Default.Ready",new Vector3(-.22f,.22f,.34f),Vector3.zero,.14f),
                };
                foreach(var t in targets)
                    if(builtPrefabs.TryGetValue(t.Id,out string parent))
                        AttachChildVisual(parent,fan,"UltraVentUnit",t.Pos,t.Rot,Vector3.one*t.Scale);
            }
            if(builtPrefabs.TryGetValue("prefab.Wheel.Road.Visible",out string roadWheel))
            {
                if(builtPrefabs.TryGetValue("vehicle.Bus.Body.Visible",out string bus))
                    AttachRoadAxles(bus,roadWheel,.215f,.08f,.29f,-.29f,.16f);
                if(!builtPrefabs.ContainsKey("vehicle.Truck.Body.Visible")
                    &&builtPrefabs.TryGetValue("freight.Truck.Cab.Visible",out string cab)
                    &&builtPrefabs.TryGetValue("freight.Truck.Bed.Visible",out string bed))
                {
                    string synthDir=temporary+"/asset-truck-body";
                    AssetDatabase.CreateFolder(temporary,"asset-truck-body");
                    var synth=CreateTruckBodyPrefab(synthDir,cab,bed,roadWheel);
                    string synthPath=AssetDatabase.GetAssetPath(synth);
                    if(!groups.TryGetValue("vehicles.bundle",out var list))groups.Add("vehicles.bundle",list=new List<string>());
                    list.Add(synthPath);
                    builtPrefabs["vehicle.Truck.Body.Visible"]=synthPath;
                    visuals.Add(new UltraVisual{VisualId="vehicle.Truck.Body.Visible",Prefab=synth,Humanoid=false});
                }
            }
        }

        private static GameObject InstantiateChildLodHierarchy(GameObject childAsset,Transform pivot,
            Vector3 localPos,Vector3 localEuler,Vector3 localScale,List<Renderer>[] lodBuckets)
        {
            var inst=(GameObject)PrefabUtility.InstantiatePrefab(childAsset,pivot);
            if(inst==null)inst=Object.Instantiate(childAsset,pivot);
            var env=inst.GetComponent<UltraEnvelope>();if(env!=null)Object.DestroyImmediate(env);
            var childGroup=inst.GetComponent<LODGroup>();
            var childLods=childGroup!=null?childGroup.GetLODs():Array.Empty<LOD>();
            if(childGroup!=null)Object.DestroyImmediate(childGroup);
            inst.transform.localPosition=localPos;
            inst.transform.localRotation=Quaternion.Euler(localEuler);
            inst.transform.localScale=localScale;
            for(int level=0;level<lodBuckets.Length;level++)
            {
                int src=Mathf.Min(level,Mathf.Max(0,childLods.Length-1));
                if(childLods.Length>0)
                {
                    foreach(var r in childLods[src].renderers)if(r!=null)lodBuckets[level].Add(r);
                    for(int other=0;other<childLods.Length;other++)if(other!=src)
                        foreach(var r in childLods[other].renderers)if(r!=null&&r.transform.parent!=inst.transform&&r.gameObject!=inst)r.gameObject.SetActive(true);
                }
                else
                {
                    foreach(var r in inst.GetComponentsInChildren<Renderer>(true))lodBuckets[level].Add(r);
                }
            }
            return inst;
        }

        private static void AttachChildVisual(string parentPath,string childPath,string pivotName,
            Vector3 pos,Vector3 euler,Vector3 scale)
        {
            var childAsset=AssetDatabase.LoadAssetAtPath<GameObject>(childPath);
            if(childAsset==null)return;
            var root=PrefabUtility.LoadPrefabContents(parentPath);
            try
            {
                var group=root.GetComponent<LODGroup>();
                var parentLods=group.GetLODs();
                var buckets=parentLods.Select(l=>l.renderers.ToList()).ToArray();
                var pivot=new GameObject(pivotName).transform;
                pivot.SetParent(root.transform,false);
                pivot.localPosition=pos;
                pivot.localRotation=Quaternion.Euler(euler);
                InstantiateChildLodHierarchy(childAsset,pivot,Vector3.zero,Vector3.zero,scale,buckets);
                for(int i=0;i<parentLods.Length;i++)parentLods[i].renderers=buckets[i].ToArray();
                group.SetLODs(parentLods);
                group.RecalculateBounds();
                PrefabUtility.SaveAsPrefabAsset(root,parentPath);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
        }

        private static void AttachRoadAxles(string parentPath,string wheelPath,float halfTrack,float radius,
            float frontZ,float rearZ,float wheelScale)
        {
            var wheelAsset=AssetDatabase.LoadAssetAtPath<GameObject>(wheelPath);
            if(wheelAsset==null)return;
            var root=PrefabUtility.LoadPrefabContents(parentPath);
            try
            {
                var group=root.GetComponent<LODGroup>();
                var parentLods=group.GetLODs();
                var buckets=parentLods.Select(l=>l.renderers.ToList()).ToArray();
                int idx=0;
                foreach(float z in new[]{frontZ,rearZ})
                    foreach(float side in new[]{-1f,1f})
                    {
                        var pivot=new GameObject("UltraWheel_"+(idx++)).transform;
                        pivot.SetParent(root.transform,false);
                        pivot.localPosition=new Vector3(side*halfTrack,radius,z);
                        InstantiateChildLodHierarchy(wheelAsset,pivot,new Vector3(0,-wheelScale*.5f,0),
                            new Vector3(0,side<0?180:0,0),Vector3.one*wheelScale,buckets);
                    }
                for(int i=0;i<parentLods.Length;i++)parentLods[i].renderers=buckets[i].ToArray();
                group.SetLODs(parentLods);
                group.RecalculateBounds();
                PrefabUtility.SaveAsPrefabAsset(root,parentPath);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
        }

        private static GameObject CreateTruckBodyPrefab(string dir,string cabPath,string bedPath,string wheelPath)
        {
            var cabAsset=AssetDatabase.LoadAssetAtPath<GameObject>(cabPath);
            var bedAsset=AssetDatabase.LoadAssetAtPath<GameObject>(bedPath);
            var wheelAsset=AssetDatabase.LoadAssetAtPath<GameObject>(wheelPath);
            var root=new GameObject("truck-body",typeof(LODGroup),typeof(UltraEnvelope));
            try
            {
                float[] heights=new[]{.14f,.045f,.004f};
                var buckets=Enumerable.Range(0,3).Select(_=>new List<Renderer>()).ToArray();
                InstantiateChildLodHierarchy(cabAsset,root.transform,Vector3.zero,Vector3.zero,Vector3.one,buckets);
                InstantiateChildLodHierarchy(bedAsset,root.transform,new Vector3(0,.15f,-.21f),Vector3.zero,new Vector3(.92f,.92f,.56f),buckets);
                int idx=0;
                foreach(float z in new[]{.29f,-.27f})
                    foreach(float side in new[]{-1f,1f})
                    {
                        var pivot=new GameObject("UltraWheel_"+(idx++)).transform;
                        pivot.SetParent(root.transform,false);
                        pivot.localPosition=new Vector3(side*.215f,.085f,z);
                        InstantiateChildLodHierarchy(wheelAsset,pivot,new Vector3(0,-.085f,0),
                            new Vector3(0,side<0?180:0,0),Vector3.one*.17f,buckets);
                    }
                var lods=new LOD[3];
                var bounds=new Bounds();
                bool hasBounds=false;
                for(int i=0;i<3;i++)
                {
                    lods[i]=new LOD(heights[i],buckets[i].ToArray());
                    if(i==0)foreach(var r in buckets[0])
                    {
                        if(!hasBounds){bounds=r.bounds;hasBounds=true;}
                        else bounds.Encapsulate(r.bounds);
                    }
                }
                root.GetComponent<UltraEnvelope>().Size=new Vector3(bounds.size.x,bounds.max.y,bounds.size.z);
                var group=root.GetComponent<LODGroup>();
                group.SetLODs(lods);
                group.RecalculateBounds();
                return PrefabUtility.SaveAsPrefabAsset(root,dir+"/Visual.prefab");
            }
            finally{Object.DestroyImmediate(root);}
        }

        internal static string PlatformName(BuildTarget target) => target switch
        {
            BuildTarget.StandaloneWindows64 => "Windows64",
            BuildTarget.StandaloneLinux64 => "Linux64",
            BuildTarget.StandaloneOSX => "OSXUniversal",
            BuildTarget.Android => "Android",
            BuildTarget.iOS => "iOS",
            _ => throw new InvalidOperationException("Ultra platform unavailable: " + target),
        };

        private static void WriteManifest(string version,string output,string platform,AssetBundleManifest built)
        {
            var pending=new SortedSet<string>(built.GetAllAssetBundles(),StringComparer.Ordinal);
            var loaded=new HashSet<string>(StringComparer.Ordinal);
            var files=new List<UltraBundleFile>();
            while(pending.Count!=0)
            {
                string name=pending.FirstOrDefault(item=>built.GetDirectDependencies(item).All(loaded.Contains));
                if(name==null)throw new InvalidDataException("Unresolved Ultra bundle dependency");
                string path=Path.Combine(output,name);
                if(!BuildPipeline.GetCRCForAssetBundle(path,out uint crc)||crc==0)
                    throw new InvalidDataException("Ultra bundle missing CRC: "+name);
                files.Add(new UltraBundleFile{Name=name,Bytes=new FileInfo(path).Length,Crc=crc,
                    Sha256=ContentBuilder.HashFile(path),Dependencies=built.GetDirectDependencies(name)});
                loaded.Add(name);
                pending.Remove(name);
            }
            File.WriteAllBytes(Path.Combine(output,UltraManifest.FileName),StrictJson.Encode(new UltraManifest
            {
                Schema=UltraManifest.CurrentSchema,UnityVersion=Application.unityVersion,CatalogVersion=version,
                Platform=platform,Bundles=files.ToArray()
            }));
        }
    }
}
