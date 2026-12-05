using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;
namespace VectorLogistics.Tests
{
    public sealed class QueueGapPromiseTests
    {
        [Test]
        public void ALongQueueCanLendTurningRoomFromItsRearThroughWaitingStraightFollowers()
        {
            var frame=new GameObject("Queue with one metre behind its last body");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var walls=new[]{
                new Bounds(new Vector3(38.5f,2,62.3f),new Vector3(43,4,1)),
                new Bounds(new Vector3(18.65f,2,68.2f),new Vector3(3.3f,4,1)),
                new Bounds(new Vector3(41.25f,2,68.2f),new Vector3(37.5f,4,1)),
                new Bounds(new Vector3(43.65f,2,65),new Vector3(1,4,10))};
            var roots=Enumerable.Range(0,6).Select(i=>new GameObject("Queue body "+i,typeof(VisualGeometry))).ToArray();
            try
            {
                traffic.Begin();foreach(var wall in walls)traffic.Solid(wall,100);
                traffic.Road(new Vector3(0,0,64),new Vector3(20.32f,0,64));traffic.Road(new Vector3(20.32f,0,64),new Vector3(100,0,64));traffic.Road(new Vector3(20.32f,0,64),new Vector3(20.32f,0,80));
                for(int i=0;i<roots.Length;i++)
                {
                    roots[i].transform.SetParent(frame.transform,false);roots[i].GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
                    traffic.Bind(200+i,roots[i],new Vector3(20+i*4,0,65.08f),Quaternion.Euler(0,270,0),false,false,false,8,designatedBay:i==0,pinnedRoute:true);
                }
                traffic.End(true);var actors=traffic.Agents.OrderBy(a=>a.Id).ToArray();
                for(int i=0;i<actors.Length;i++)
                {
                    Assert.That(Vector2.Distance(actors[i].Position,new Vector2(20+i*4,65.08f)),Is.LessThan(.002f),"Validate original occupied four-metre slots");
                    traffic.UpdatePinnedGoal(actors[i].Id,new Vector3(i==0?21.4f:16+i*4,0,65.08f),Quaternion.Euler(0,i==0?0:270,0),8,i==0?false:true,finalRoadStop:i>0);
                }
                Assert.That(actors[0].DesignatedBay,Is.True,"The leading manoeuvre owns its protected parking pose");
                for(int i=1;i<actors.Length;i++)Assert.That((bool)typeof(PresentationTraffic.Agent).GetField("TerminalStop",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(actors[i]),Is.True,"Followers have explicit final parking goals");
                var headCorner=new Vector2(21.4f,65.08f);var departure=new Vector2(21.4f,75);bool departed=false;
                Assert.That(Vector2.Distance(actors[0].Goal,headCorner),Is.LessThan(.001f),"The canonical corner must be the actual pending goal");
                Assert.That(actors[0].At(headCorner,0,0).Overlaps(actors[1].CurrentBox,.08f),Is.True,"The final turning pose actually needs its following car to retreat");
                Assert.That(Vector2.Distance(actors[5].Position,actors[0].Position),Is.GreaterThan(8),"The rear has no nearby turning head");
                for(int step=0;step<7200;step++)
                {
                    var before=actors.Select(a=>a.Position).ToArray();traffic.Tick(1f/60,false,1);
                    for(int i=0;i<actors.Length;i++)
                    {
                        Assert.That(Vector2.Distance(before[i],actors[i].Position),Is.LessThan(.4f),"No visible jumps");
                        for(int k=i+1;k<actors.Length;k++)Assert.That(actors[i].CurrentBox.Overlaps(actors[k].CurrentBox,.08f),Is.False,"Queue bodies must stay separate");
                        foreach(var wall in walls){var box=new PresentationTraffic.Box{Center=new Vector2(wall.center.x,wall.center.z),Half=new Vector2(wall.extents.x,wall.extents.z),Bottom=wall.min.y,Top=wall.max.y};Assert.That(actors[i].CurrentBox.Overlaps(box,.025f),Is.False,"Body must remain outside corridor walls");}
                    }
                    if(!departed&&Vector2.Distance(actors[0].Position,headCorner)<.02f&&Mathf.Abs(Mathf.DeltaAngle(actors[0].Yaw,0))<.1f)
                    {departed=true;traffic.UpdatePinnedGoal(200,new Vector3(departure.x,0,departure.y),Quaternion.identity,8,true,finalRoadStop:true);}
                    if(departed&&actors.All(a=>Vector2.Distance(a.Position,a.Raw)<.02f&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,a.DesiredYaw))<.1f))break;
                }
                Assert.That(departed,Is.True,"The physical head must finish its original corner before its departure is queued");
                for(int i=0;i<actors.Length;i++)
                {var destination=i==0?departure:new Vector2(16+i*4,65.08f);Assert.That(Vector2.Distance(actors[i].Position,destination),Is.LessThan(.02f),"Every follower must reach its unchanged destination: "+actors[i].Id);Assert.That(Mathf.Abs(Mathf.DeltaAngle(actors[i].Yaw,i==0?0:270)),Is.LessThan(.1f));}
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
