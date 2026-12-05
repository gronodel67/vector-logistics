using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using NUnit.Framework;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using UnityEngine.Rendering;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class UltraCatalogValidationTests
    {
        [Test]
        public void RequiredVisualCatalogCovers97KeysIncludingWildlife()
        {
            Assert.That(UltraCatalog.RequiredVisualIds.Length,Is.EqualTo(97));
            Assert.That(UltraCatalog.RequiredVisualIds.Distinct(StringComparer.Ordinal).Count(),Is.EqualTo(97));

            string[] dioramaKeys=
            {
                "building.Warehouse.Default.Ready",
                "building.Bunkhouse.Default.Ready",
                "building.Steelworks.Default.Ready",
                "building.Mine.Default.Ready",
                "vehicle.Truck.Body.Visible",
                "vehicle.Machine.Body.Visible",
                WildlifeRig.Crow,
                WildlifeRig.Deer
            };
            foreach(string key in dioramaKeys)
                Assert.That(UltraCatalog.RequiredVisualIds,Does.Contain(key),key);
        }

        [Test]
        public void ValidateFailsWhenAnyRequiredKeyIsRemovedAndPassesWhenComplete()
        {
            var cleanup=new List<UnityEngine.Object>();
            try
            {
                var shader=Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard");
                var mat=new Material(shader);
                cleanup.Add(mat);

                var mesh=Mesh.Instantiate(Resources.GetBuiltinResource<Mesh>("Cube.fbx"));
                cleanup.Add(mesh);

                var template=new GameObject("MockUltra");
                template.AddComponent<MeshFilter>().sharedMesh=mesh;
                var mr=template.AddComponent<MeshRenderer>();
                mr.sharedMaterial=mat;
                var lod=template.AddComponent<LODGroup>();
                lod.SetLODs(new[]
                {
                    new LOD(.5f,new Renderer[]{mr}),
                    new LOD(.2f,new Renderer[]{mr}),
                    new LOD(.05f,new Renderer[]{mr})
                });
                template.AddComponent<UltraEnvelope>().Size=Vector3.one;
                cleanup.Add(template);

                var catalog=ScriptableObject.CreateInstance<UltraCatalog>();
                catalog.Version="test.1";
                catalog.Pilot=false;
                var pipelineField=typeof(UltraCatalog).GetField("Pipeline");
#if UNITY_EDITOR
                var pipelineAsset=AssetDatabase.LoadAssetAtPath("Assets/VectorLogistics/Art/Rendering/M0Medium.asset",pipelineField.FieldType);
                pipelineField.SetValue(catalog,pipelineAsset);
#endif
                var profileField=typeof(UltraCatalog).GetField("PostProcessing");
                var profile=ScriptableObject.CreateInstance(profileField.FieldType);
                profileField.SetValue(catalog,profile);
                cleanup.Add(profile);
                cleanup.Add(catalog);

                catalog.Visuals=UltraCatalog.RequiredVisualIds
                    .Select(id=>new UltraVisual{VisualId=id,Prefab=WildlifeRig.IsWildlife(id)?Animal(id):template,Humanoid=false})
                    .ToArray();

                Assert.DoesNotThrow(()=>catalog.Validate("test.1",false));
                Assert.That(catalog.HasRequiredVisuals(out string missingOk),Is.True);
                Assert.That(missingOk,Is.Null);
                var crow=catalog.Visuals.Single(v=>v.VisualId==WildlifeRig.Crow);
                var skin=(SkinnedMeshRenderer)crow.Prefab.GetComponent<LODGroup>().GetLODs()[2].renderers[0];
                var rootBone=skin.rootBone;
                skin.rootBone=null;
                Assert.That(Assert.Throws<InvalidOperationException>(()=>catalog.Validate("test.1",false)).Message,
                    Does.Contain("Ultra skinned bones"));
                skin.rootBone=rootBone;
                var complete=catalog.Visuals;
                catalog.Visuals=complete.Where(v=>v.VisualId!=WildlifeRig.Deer).ToArray();
                Assert.That(Assert.Throws<InvalidOperationException>(()=>catalog.Validate("test.1",false)).Message,
                    Does.Contain(WildlifeRig.Deer));
                catalog.Visuals=complete;
                catalog.Visuals=catalog.Visuals.Where(v=>v.VisualId!="vehicle.Truck.Body.Visible").ToArray();
                var error=Assert.Throws<InvalidOperationException>(()=>catalog.Validate("test.1",false));
                Assert.That(error.Message,Does.Contain("vehicle.Truck.Body.Visible"));

                GameObject Animal(string id)
                {
                    var animal=CreateAnimalFixture(id,mat,out var testMesh);
                    cleanup.Add(animal);
                    cleanup.Add(testMesh);
                    return animal;
                }
            }
            finally
            {
                foreach(var obj in cleanup)
                    if(obj!=null)UnityEngine.Object.DestroyImmediate(obj);
            }
        }

        internal static GameObject CreateAnimalFixture(string id,Material material,out Mesh fixtureMesh)
        {
            string species=id==WildlifeRig.Crow?"Crow":"RoeDeer";
            var animal=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Wildlife/"+species+"-High-View"));
            animal.AddComponent<UltraEnvelope>().Size=Vector3.one;
            var group=animal.GetComponent<LODGroup>();
            var lods=group.GetLODs();
            var far=(SkinnedMeshRenderer)lods[1].renderers[0];
            fixtureMesh=new Mesh
            {
                vertices=new[]{Vector3.zero,Vector3.right,Vector3.up},triangles=new[]{0,1,2},
                bindposes=Enumerable.Repeat(Matrix4x4.identity,far.bones.Length).ToArray()
            };
            var child=new GameObject("Third LOD");
            child.transform.SetParent(far.transform.parent,false);
            var smallest=child.AddComponent<SkinnedMeshRenderer>();
            smallest.sharedMaterial=material;smallest.sharedMesh=fixtureMesh;
            smallest.bones=far.bones;smallest.rootBone=far.rootBone;smallest.localBounds=far.localBounds;
            group.SetLODs(new[]{lods[0],lods[1],new LOD(.0005f,new Renderer[]{smallest})});
            return animal;
        }

        [Test]
        public void ReadAndVerifyReportsMonotonicByteCountsAndRejectsCorruption()
        {
            string root=Path.Combine(Application.temporaryCachePath,"vl-ultra-pkg-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                byte[] payload=new byte[300*1024];
                new System.Random(7).NextBytes(payload);
                File.WriteAllBytes(Path.Combine(root,UltraManifest.CatalogBundle),payload);

                string sha;
                using(var hasher=SHA256.Create())
                    sha=BitConverter.ToString(hasher.ComputeHash(payload)).Replace("-","").ToLowerInvariant();

                string json="{\"Schema\":1,\"UnityVersion\":\""+Application.unityVersion+"\",\"Platform\":\"Windows64\",\"CatalogVersion\":\"v1\",\"Bundles\":[{\"Name\":\"catalog.bundle\",\"Sha256\":\""+sha+"\",\"Bytes\":"+payload.Length+",\"Crc\":1,\"Dependencies\":[]}]}";
                File.WriteAllText(Path.Combine(root,UltraManifest.FileName),json);

                long reportedTotal=0;
                long verified=0;
                var manifest=UltraPackage.ReadAndVerify(root,"Windows64",Application.unityVersion,CancellationToken.None,
                    total=>reportedTotal=total,
                    delta=>Interlocked.Add(ref verified,delta));

                Assert.That(manifest.CatalogVersion,Is.EqualTo("v1"));
                Assert.That(verified,Is.EqualTo(reportedTotal));

                payload[10]^=0xFF;
                File.WriteAllBytes(Path.Combine(root,UltraManifest.CatalogBundle),payload);
                Assert.Throws<InvalidDataException>(()=>UltraPackage.ReadAndVerify(root,"Windows64",Application.unityVersion,CancellationToken.None));
            }
            finally
            {
                if(Directory.Exists(root))Directory.Delete(root,true);
            }
        }

        [Test]
        public void GraphicsPhaseLocalizationKeysExistAndMatchFormatAcrossLanguages()
        {
            var ruJson=File.ReadAllText("Assets/VectorLogistics/Content/Localization/ru.json");
            var enJson=File.ReadAllText("Assets/VectorLogistics/Content/Localization/en.json");
            var ru=new LocalizationCatalog(ruJson,"ru");
            var en=new LocalizationCatalog(enJson,"en");

            foreach(UltraLoadStage stage in Enum.GetValues(typeof(UltraLoadStage)))
            {
                string key=UltraTransitionHost.PhaseKey(stage);
                Assert.That(ru.Text(key),Is.Not.EqualTo(key),key);
                Assert.That(en.Text(key),Is.Not.EqualTo(key),key);
            }
            Assert.That(ru.Text("settings.graphicsPercent",42),Is.EqualTo("42%"));
            Assert.That(en.Text("settings.graphicsPercent",42),Is.EqualTo("42%"));
        }
    }
}
