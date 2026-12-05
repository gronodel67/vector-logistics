using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VectorLogistics.Core;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class AnimationTests
    {
        [UnityTest]public IEnumerator ActivityPoolsEmitHoldFadeAndReleaseTheirMeshes()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();host.HarnessMode=true;host.SetSpeed(0);
            int before=Resources.FindObjectsOfTypeAll<Mesh>().Count(m=>m.name=="Activity billboard pool");
            var obj=UnityEngine.Object.Instantiate(host.Content.Models[4]);obj.transform.position=Camera.main.transform.position+Camera.main.transform.forward*15;
            var rig=new WorldObjectAnimation(obj,"Steelworks",123,host.Content.ActivityMaterial);rig.SetActivity(true);
            for(int i=0;i<100;i++)rig.Step(.02f,1,false);yield return null;yield return null;
            var effect=obj.GetComponentInChildren<WorldActivityEffect>();var mesh=effect.GetComponent<MeshFilter>().sharedMesh;var colors=mesh.colors;
            Assert.That(colors.Any(c=>c.a>0),Is.True,"active process must actually emit");rig.Step(5,4,true);yield return null;yield return null;
            CollectionAssert.AreEqual(colors,mesh.colors,"pause holds effect ages and opacity");
            rig.Step(.02f,1,false,0);yield return null;yield return null;Assert.That(effect.GetComponent<MeshRenderer>().enabled,Is.False,"decorative effects obey reduced motion off");
            UnityEngine.Object.Destroy(obj);yield return null;yield return null;
            Assert.That(Resources.FindObjectsOfTypeAll<Mesh>().Count(m=>m.name=="Activity billboard pool"),Is.EqualTo(before));
        }
        [UnityTest]public IEnumerator GaitWorkWheelsAndMechanismsAnimateEveryLodAndHoldOnPause()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();host.HarnessMode=true;host.SetSpeed(0);
            foreach(int model in new[]{7,35,5,8,6,3,4})foreach(int speed in new[]{1,2,4})
            {
                var obj=UnityEngine.Object.Instantiate(host.Content.Models[model]);obj.transform.position=Vector3.zero;obj.transform.rotation=Quaternion.identity;
                var rig=new WorldObjectAnimation(obj,host.Content.Models[model].name,1);rig.SetActivity(true,true);
                for(int i=0;i<40;i++){obj.transform.position+=Vector3.forward*.02f*speed;rig.Step(.02f,speed,false);}
                var transforms=obj.GetComponentsInChildren<Transform>(true);var before=transforms.Select(t=>t.localToWorldMatrix).ToArray();float phase=rig.TravelPhase;
                rig.Step(3,4,true);
                Assert.That(rig.TravelPhase,Is.EqualTo(phase));for(int i=0;i<transforms.Length;i++)Assert.That(transforms[i].localToWorldMatrix,Is.EqualTo(before[i]),"pause "+model);
                for(int i=0;i<21;i++){obj.transform.position+=Vector3.forward*.02f*speed;rig.Step(.02f,speed,false);}
                if(model==6||model==3||model==4)for(int i=0;i<60;i++)rig.Step(.02f,speed,false);
                string part=model==7||model==35?"LeftLeg":model==5||model==8?"LeftFrontWheel":model==6?"Boom":model==3?"Pulley":"Fan";
                for(int lod=0;lod<3;lod++)
                {
                    string name=(lod==0?"":"LOD"+lod+"_")+part;var t=transforms.First(x=>x.name==name);
                    Assert.That(Quaternion.Angle(Quaternion.identity,t.localRotation),Is.GreaterThan(.1f),name+" speed "+speed);
                }
                UnityEngine.Object.Destroy(obj);
            }
        }
        [UnityTest]public IEnumerator CargoIsIntermediateAfterTransferCoalescesAndFreezesAtEverySpeed()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();host.HarnessMode=true;host.SetSpeed(0);
            foreach(int speed in new[]{1,2,4})
            {
                var obj=UnityEngine.Object.Instantiate(host.Content.Models[5]);var rig=new WorldObjectAnimation(obj,"Truck",1);
                var mesh=host.Content.Models[18].GetComponent<MeshFilter>().sharedMesh;rig.Cargo.SetTarget(mesh,10,true);float full=rig.Cargo.Fill;
                rig.Cargo.SetTarget(null,0);rig.Step(.1f,speed,false);Assert.That(rig.Cargo.Fill,Is.InRange(.01f,full-.001f));Assert.That(rig.Cargo.Visible,Is.True);
                var cargo=obj.transform.Find("Cargo");var pose=cargo.localToWorldMatrix;float fill=rig.Cargo.Fill;rig.Step(10,speed,true);Assert.That(cargo.localToWorldMatrix,Is.EqualTo(pose));Assert.That(rig.Cargo.Fill,Is.EqualTo(fill));
                for(int i=0;i<50;i++)rig.Step(.02f,speed,false);Assert.That(rig.Cargo.Visible,Is.False);
                for(int i=0;i<200;i++){rig.Cargo.SetTarget(mesh,i%12+1);rig.Step(.005f,speed,false);}
                rig.Cargo.SetTarget(mesh,12);for(int i=0;i<200;i++)rig.Step(.02f,speed,false);
                Assert.That(rig.Cargo.InTransition,Is.False);Assert.That(rig.Cargo.Fill,Is.GreaterThan(full));Assert.That(rig.Cargo.Fill,Is.LessThanOrEqualTo(1));
                rig.Cargo.SetTarget(host.Content.Models[17].GetComponent<MeshFilter>().sharedMesh,3);
                for(int i=0;i<100;i++)rig.Step(.02f,speed,false);Assert.That(rig.Cargo.InTransition,Is.False);Assert.That(cargo.GetComponent<MeshFilter>().sharedMesh,Is.EqualTo(host.Content.Models[17].GetComponent<MeshFilter>().sharedMesh));
                // Every resource must settle on the actual bed despite its own pivot and fill.
                foreach(int resource in new[]{10,15,16,17,18})
                {
                    var payload=host.Content.Models[resource].GetComponent<MeshFilter>().sharedMesh;
                    foreach(int quantity in new[]{1,12})
                    {
                        rig.Cargo.SetTarget(payload,quantity,true);
                        float bottom=cargo.localPosition.y+payload.bounds.min.y*cargo.localScale.y;
                        Assert.That(bottom,Is.EqualTo(.985f).Within(.001f),"payload floor "+resource+" quantity "+quantity);
                    }
                }
                UnityEngine.Object.Destroy(obj);
            }
        }
        [UnityTest]
        public IEnumerator BoardsLeaveThroughTheOpenTailgateAtEverySpeed()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            host.HarnessMode=true;
            host.SetSpeed(0);
            var boards=host.Content.Models[18].GetComponent<MeshFilter>().sharedMesh;
            var steel=host.Content.Models[17].GetComponent<MeshFilter>().sharedMesh;
            foreach(int speed in new[]{1,2,4})
            {
                var truck=UnityEngine.Object.Instantiate(host.Content.Models[5]);
                truck.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
                var rig=new WorldObjectAnimation(truck,"Truck",1,groundHeight:_=>.2f);
                var cargo=truck.transform.Find("Cargo");
                var tailgate=truck.transform.Find("Tailgate");
                rig.Cargo.SetTarget(boards,10,true,Resource.Boards);
                var fullScale=cargo.localScale;
                rig.Cargo.SetTarget(boards,6,resource:Resource.Boards);
                rig.Step(.1f,speed,false);
                Assert.That(cargo.localScale,Is.EqualTo(fullScale),"the stack must keep its height while the gate opens");
                for(int frame=0;frame<20&&truck.transform.Find("Unloading boards")==null;frame++)rig.Step(.02f,speed,false);
                var departing=truck.transform.Find("Unloading boards");
                Assert.That(departing,Is.Not.Null);
                Assert.That(departing.gameObject.activeSelf,Is.True);
                Assert.That(Quaternion.Angle(tailgate.localRotation,Quaternion.Euler(-90,0,0)),Is.LessThan(.1f));
                var departingScale=departing.localScale;
                var remainingScale=cargo.localScale;
                Assert.That(departingScale.y+remainingScale.y,Is.EqualTo(fullScale.y).Within(.0001f));
                float startZ=departing.position.z;
                for(int frame=0;frame<12;frame++)rig.Step(.02f,speed,false);
                Assert.That(departing.position.z,Is.LessThan(startZ-.2f));
                var pose=departing.localToWorldMatrix;
                var gatePose=tailgate.localRotation;
                rig.Step(5,speed,true);
                Assert.That(departing.localToWorldMatrix,Is.EqualTo(pose));
                Assert.That(tailgate.localRotation,Is.EqualTo(gatePose));
                var gateMesh=tailgate.GetComponent<MeshFilter>().sharedMesh;
                var envelope=truck.GetComponent<VisualGeometry>().Body;
                foreach(var vertex in gateMesh.vertices)
                    Assert.That(envelope.Contains(tailgate.localPosition+tailgate.localRotation*vertex),Is.True);

                bool landed=false;
                float slideHeight=departing.position.y;
                for(int frame=0;frame<36&&departing.gameObject.activeSelf;frame++)
                {
                    rig.Step(.02f,speed,false);
                    if(!departing.gameObject.activeSelf)break;
                    Assert.That(departing.localScale,Is.EqualTo(departingScale));
                    Assert.That(cargo.localScale,Is.EqualTo(remainingScale));
                    if(departing.position.y<slideHeight-.001f&&truck.transform.position==Vector3.zero)
                    {
                        Assert.That(departing.localPosition.z+boards.bounds.max.z*departingScale.z,Is.LessThan(-1.57f));
                        // The dropped boards must no longer follow a departing truck.
                        var worldPosition=departing.position;
                        truck.transform.position+=Vector3.forward*3;
                        rig.Step(.02f,speed,false);
                        Assert.That(Vector3.Distance(departing.position,worldPosition),Is.LessThan(.25f));
                    }
                    if(Mathf.Abs(departing.position.y+boards.bounds.min.y*departingScale.y-.2f)<.001f)landed=true;
                }
                Assert.That(landed,Is.True);
                Assert.That(departing.gameObject.activeSelf,Is.False);

                rig.Cargo.SetTarget(null,0);
                for(int frame=0;frame<20&&!departing.gameObject.activeSelf;frame++)rig.Step(.02f,speed,false);
                Assert.That(departing.gameObject.activeSelf,Is.True);
                Assert.That(rig.Cargo.Visible,Is.False);
                rig.Cargo.SetTarget(steel,2,resource:Resource.Steel);
                for(int frame=0;frame<100;frame++)rig.Step(.02f,speed,false);
                Assert.That(departing.gameObject.activeSelf,Is.False);
                Assert.That(rig.Cargo.Visible,Is.True);
                Assert.That(rig.Cargo.InTransition,Is.False);
                Assert.That(cargo.GetComponent<MeshFilter>().sharedMesh,Is.EqualTo(steel));
                UnityEngine.Object.Destroy(truck);
            }
        }
        [UnityTest]public IEnumerator AnimatedMeshVerticesStayInsideReservedEnvelopeAndRigStepDoesNotAllocate()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();host.HarnessMode=true;host.SetSpeed(0);
            foreach(int model in new[]{7,35,5,8,6})
            {
                var obj=UnityEngine.Object.Instantiate(host.Content.Models[model]);obj.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
                var rig=new WorldObjectAnimation(obj,host.Content.Models[model].name,1);rig.SetActivity(true,true);
                rig.Cargo?.SetTarget(host.Content.Models[18].GetComponent<MeshFilter>().sharedMesh,12,true);
                var bounds=obj.GetComponent<VisualGeometry>().Body;bounds.Expand(.015f);
                var filters=obj.GetComponentsInChildren<MeshFilter>(true).Where(x=>x.sharedMesh!=null).ToArray();var vertices=filters.Select(f=>f.sharedMesh.vertices).ToArray();
                for(int frame=0;frame<240;frame++)
                {
                    if(frame>=80||model==5||model==8)obj.transform.position+=Vector3.forward*.12f;
                    rig.Step(.02f,4,false);
                    if(frame==80)rig.SetActivity(false,false);if(frame==160)rig.Cargo?.SetTarget(null,0);
                    for(int i=0;i<filters.Length;i++)if(filters[i].gameObject.activeInHierarchy)
                    {
                        var matrix=obj.transform.worldToLocalMatrix*filters[i].transform.localToWorldMatrix;
                        foreach(var vertex in vertices[i])if(!bounds.Contains(matrix.MultiplyPoint3x4(vertex)))Assert.Fail(host.Content.Models[model].name+" "+filters[i].name+" frame "+frame+" vertex "+matrix.MultiplyPoint3x4(vertex)+" bounds "+bounds);
                    }
                }
                for(int i=0;i<100;i++)rig.Step(.02f,1,false);
                long allocated=GC.GetAllocatedBytesForCurrentThread();for(int i=0;i<1000;i++)rig.Step(.02f,1,false);allocated=GC.GetAllocatedBytesForCurrentThread()-allocated;
                Assert.That(allocated,Is.Zero,"cached animation hot path");UnityEngine.Object.Destroy(obj);
            }
        }
    }
}
