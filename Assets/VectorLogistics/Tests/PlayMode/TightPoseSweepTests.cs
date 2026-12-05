using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class TightPoseSweepTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void ACompleteTightPoseCanBePlannedAndExecuted(bool escape)
        {
            var world=new GameObject("Recorded tight road pose");
            var traffic=new PresentationTraffic(world.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var positions=new[]{new Vector3(13.9225f,0,62.2558f),new Vector3(17.92f,0,62.92f)};
            var yaws=new[]{255f,90f};
            try
            {
                traffic.Begin();
                traffic.Solid(new Bounds(new Vector3(10,1.5f,64),new Vector3(3,3,40)),900);
                traffic.Solid(new Bounds(new Vector3(22,1.5f,64),new Vector3(3,3,40)),901);
                for(int i=0;i<2;i++)
                {
                    var root=new GameObject("Recorded road body "+i,typeof(VisualGeometry));root.transform.SetParent(world.transform,false);
                    root.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
                    traffic.Bind(i==0?155:322,root,positions[i],Quaternion.Euler(0,yaws[i],0),false,false,true,8,pinnedRoute:true);
                }
                traffic.End(true);var mover=traffic.Agents.Single(a=>a.Id==155);var other=traffic.Agents.Single(a=>a.Id==322);
                Assert.That(Vector3.Distance(mover.Root.position,positions[0]),Is.LessThan(.001f));
                var wall=new PresentationTraffic.Box{Center=new Vector2(10,64),Half=new Vector2(1.5f,20),Bottom=0,Top=3};
                for(int sample=0;sample<=1500;sample++)
                {
                    var body=mover.At(mover.Position,Mathf.LerpAngle(mover.Yaw,270,sample/1500f),0);
                    Assert.That(body.Overlaps(other.CurrentBox,.08f),Is.False,"The whole turn opens the existing vehicle gap");
                    Assert.That(body.Overlaps(wall,.05f),Is.False);
                }
                var sweep=typeof(PresentationTraffic).GetMethod("Sweep",BindingFlags.Instance|BindingFlags.NonPublic);
                Assert.That((bool)sweep.Invoke(traffic,new object[]{mover,mover.Position,mover.Yaw,mover.Position,270f,true}),Is.True,"Planning retains a complete clear turn");
                if(escape)
                {
                    var quarter=mover.Position+mover.CurrentBox.Forward*.25f;
                    Assert.That((bool)sweep.Invoke(traffic,new object[]{mover,mover.Position,mover.Yaw,quarter,mover.Yaw,true}),Is.True,"A quarter metre remains physically free beside the wall");
                    traffic.UpdatePinnedGoal(155,new Vector3(14.08f,0,65.08f),Quaternion.Euler(0,270,0),8,false);
                    typeof(PresentationTraffic).GetMethod("Plan",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(traffic,new object[]{mover,true});
                    int nodes=0;while(mover.Search.MoveNext()){Assert.That(++nodes,Is.LessThan(5000));}mover.Search=null;
                    Debug.Log("TIGHT_PATH "+VectorLogistics.Infrastructure.SystemJson.Write(new{nodes,path=mover.Path.Select(p=>p.ToString()).ToArray()}));
                    Assert.That(mover.Path,Is.Not.Empty,"The clear tight manoeuvre must not depend on the coroutine time budget");
                    for(int step=0;step<2400;step++)
                    {
                        traffic.Tick(1f/60,false,1);
                        Assert.That(mover.CurrentBox.Overlaps(other.CurrentBox,.08f),Is.False);
                        Assert.That(mover.CurrentBox.Overlaps(wall,.05f),Is.False);
                    }
                    Debug.Log("TIGHT_FINAL "+VectorLogistics.Infrastructure.SystemJson.Write(traffic.Describe(mover)));
                    Assert.That(Vector2.Distance(mover.Position,mover.Raw),Is.LessThan(.1f));
                    Assert.That(Mathf.Abs(Mathf.DeltaAngle(mover.Yaw,270)),Is.LessThan(.1f));return;
                }
                traffic.UpdatePinnedGoal(155,positions[0],Quaternion.Euler(0,270,0),8,false);
                for(int step=0;step<120;step++)
                {
                    traffic.Tick(1f/60,false,1);
                    Assert.That(mover.CurrentBox.Overlaps(other.CurrentBox,.08f),Is.False);
                    Assert.That(mover.CurrentBox.Overlaps(wall,.05f),Is.False);
                    Assert.That(Vector3.Distance(mover.Root.position,positions[0]),Is.LessThan(.001f));
                }
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(mover.Yaw,270)),Is.LessThan(.1f));
            }
            finally{Object.DestroyImmediate(world);}
        }
    }
}
