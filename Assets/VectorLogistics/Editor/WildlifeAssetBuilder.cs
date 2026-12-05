using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;

namespace VectorLogistics.Editor
{
    internal sealed class WildlifeModelImporter : AssetPostprocessor
    {
        private void OnPreprocessModel()
        {
            if(!assetPath.StartsWith(WildlifeAssetBuilder.Source+"/",StringComparison.Ordinal))return;
            Configure((ModelImporter)assetImporter,!assetPath.EndsWith("-Distant.fbx",StringComparison.Ordinal));
        }

        internal static void Configure(ModelImporter importer,bool animate)
        {
            importer.animationType=ModelImporterAnimationType.Generic;
            importer.avatarSetup=animate?ModelImporterAvatarSetup.CreateFromThisModel:ModelImporterAvatarSetup.NoAvatar;
            importer.motionNodeName="Motion";
            importer.importAnimation=animate;
            importer.importCameras=importer.importLights=false;
            importer.materialImportMode=ModelImporterMaterialImportMode.None;
            importer.maxBonesPerVertex=4;
        }
    }

    internal static class WildlifeAssetBuilder
    {
        internal const string Source="Assets/VectorLogistics/Art/Wildlife/Resources/Wildlife";

        [MenuItem("Vector Logistics/Build Wildlife Prefabs")]
        public static void Build()
        {
            foreach(string species in new[]{"Crow","RoeDeer"})
            {
                string id=species=="Crow"?WildlifeRig.Crow:WildlifeRig.Deer;
                string materialPath=Source+"/"+species+".mat";
                var material=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                if(material==null)
                {
                    material=new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    AssetDatabase.CreateAsset(material,materialPath);
                }
                material.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Source+"/"+species+".png"));
                material.SetFloat("_Smoothness",.14f);
                EditorUtility.SetDirty(material);
                foreach(string level in new[]{"Low","Medium","High"})
                {
                    var paths=new[]{Source+"/"+species+"-"+level+".fbx",Source+"/"+species+"-Distant.fbx"};
                    var root=Create(id,paths,material);
                    try{PrefabUtility.SaveAsPrefabAsset(root,Source+"/"+species+"-"+level+"-View.prefab");}
                    finally{Object.DestroyImmediate(root);}
                }
            }
            AssetDatabase.SaveAssets();
        }

        internal static GameObject Create(string id,string[] paths,Material material)
        {
            bool crow=id==WildlifeRig.Crow;
            var root=new GameObject(id,typeof(LODGroup),typeof(WildlifeRig));
            root.SetActive(false);
            try
            {
                var shape=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(paths[0]),root.transform);
                shape.name="Model";
                var player=root.GetComponent<WildlifeRig>();
                player.Animator=shape.GetComponent<Animator>();
                if(player.Animator==null)throw new InvalidOperationException("Wildlife Animator missing: "+paths[0]);
                player.Animator.applyRootMotion=false;
                var names=crow?WildlifeRig.CrowClips:WildlifeRig.DeerClips;
                var imported=AssetDatabase.LoadAllAssetsAtPath(paths[0]).OfType<AnimationClip>().ToArray();
                player.Clips=names.Select(clip=>imported.SingleOrDefault(a=>WildlifeRig.ClipName(a.name)==clip)).ToArray();
                if(!player.IsReady(id))throw new InvalidOperationException("Invalid wildlife animation: "+paths[0]+
                    " ("+string.Join(", ",imported.Select(a=>a.name))+")");
                var near=shape.GetComponentInChildren<SkinnedMeshRenderer>(true);
                if(near==null||near.rootBone==null)throw new InvalidOperationException("Wildlife skin missing: "+paths[0]);
                var bones=shape.GetComponentsInChildren<Transform>(true).ToDictionary(bone=>bone.name);
                var lods=new LOD[paths.Length];
                var bounds=crow?WildlifeRig.CrowBounds:
                    new Bounds(new Vector3(0,.53f,0),new Vector3(.65f,1.30f,1.60f));
                ulong previous=ulong.MaxValue;
                for(int i=0;i<paths.Length;i++)
                {
                    var skin=near;
                    if(i>0)
                    {
                        var model=AssetDatabase.LoadAssetAtPath<GameObject>(paths[i]);
                        var far=model.GetComponentInChildren<SkinnedMeshRenderer>(true);
                        var go=new GameObject("LOD"+i);
                        go.transform.SetParent(shape.transform,false);
                        go.transform.localPosition=far.transform.localPosition;
                        go.transform.localRotation=far.transform.localRotation;
                        go.transform.localScale=far.transform.localScale;
                        skin=go.AddComponent<SkinnedMeshRenderer>();
                        skin.sharedMesh=far.sharedMesh;
                        skin.bones=far.bones.Select(b=>bones[b.name]).ToArray();
                        skin.rootBone=bones[far.rootBone.name];
                    }
                    var mesh=skin.sharedMesh;
                    ulong triangles=0;
                    for(int sub=0;sub<mesh.subMeshCount;sub++)triangles+=mesh.GetIndexCount(sub)/3;
                    if(triangles>=previous)throw new InvalidOperationException("Wildlife LOD order: "+paths[i]);
                    previous=triangles;
                    skin.sharedMaterial=material;
                    skin.localBounds=bounds;
                    skin.shadowCastingMode=ShadowCastingMode.Off;
                    lods[i]=new LOD(i==paths.Length-1?.0015f:i==0?.025f:.008f,new Renderer[]{skin});
                    Debug.Log("WILDLIFE_LOD "+paths[i]+" triangles="+triangles+" modelScale="+skin.transform.lossyScale);
                }
                var lod=root.GetComponent<LODGroup>();
                lod.SetLODs(lods);
                lod.localReferencePoint=bounds.center;
                lod.size=Mathf.Max(bounds.size.x,Mathf.Max(bounds.size.y,bounds.size.z));
                root.SetActive(true);
                return root;
            }
            catch{Object.DestroyImmediate(root);throw;}
        }
    }
}
