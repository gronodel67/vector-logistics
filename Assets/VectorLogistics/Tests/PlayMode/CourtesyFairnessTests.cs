using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class CourtesyFairnessTests
    {
        private sealed class BusyPlanner:IEnumerator
        {public object Current=>null;public bool MoveNext()=>true;public void Reset(){}}
        [Test]
        public void AnUnavailableHelperDoesNotStarveAReachableHelperInTheSamePassage()
        {
            var frame=new GameObject("Fair courtesy beside a long corridor");
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var starts=new[]{new Vector3(21.2f,0,20),new Vector3(22,0,20),new Vector3(28,0,20)};
            var walls=new[]{new PresentationTraffic.Box{Center=new Vector2(18.1f,18.5f),Half=new Vector2(9.1f,.1f),Bottom=0,Top=4},
                new PresentationTraffic.Box{Center=new Vector2(18.1f,21.5f),Half=new Vector2(9.1f,.1f),Bottom=0,Top=4}};
            try
            {
                traffic.Begin();foreach(var wall in walls)traffic.Solid(new Bounds(new Vector3(wall.Center.x,2,wall.Center.y),new Vector3(wall.Half.x*2,4,.2f)),900);
                for(int i=0;i<3;i++)
                {
                    var root=new GameObject("Worker "+i,typeof(VisualGeometry));root.transform.SetParent(frame.transform,false);root.transform.position=starts[i];
                    root.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up*.9f,new Vector3(.5f,1.8f,.5f));
                    traffic.Bind(i+1,root,i==0?new Vector3(32,0,20):starts[i],Quaternion.Euler(0,90,0),true,false,i>0,1.4f,coherentWalk:true,preserveSpawn:true,trackWalking:i==0);
                }
                traffic.End(false);var actors=traffic.Agents.ToArray();var requester=actors[0];var trapped=actors[1];var available=actors[2];
                for(int i=0;i<3;i++)Assert.That(Vector2.Distance(actors[i].Position,new Vector2(starts[i].x,starts[i].z)),Is.LessThan(.001f),"Exact initial physical placement");
                traffic.UpdatePinnedGoal(1,new Vector3(32,0,20),Quaternion.Euler(0,90,0),1.4f,false);requester.Waiting=2;requester.Search=new BusyPlanner();
                for(int step=0;step<5;step++){requester.Replan=1;traffic.Tick(1f/60,false,1);}
                Assert.That(Vector2.Distance(available.Goal,available.Raw),Is.GreaterThan(1.5f),"A helper with a clear approach must get a turn while an earlier helper exhausts unreachable candidates");
                Assert.That(trapped.YieldTime,Is.Zero,"The corridor helper still has no direct, legal side passage");
                requester.Search=null;requester.Replan=0;
                for(int step=0;step<3600;step++)
                {
                    var previous=actors.Select(a=>a.Position).ToArray();traffic.Tick(1f/60,false,1);
                    for(int i=0;i<3;i++)
                    {
                        Assert.That(Vector2.Distance(previous[i],actors[i].Position),Is.LessThan(.08f));
                        foreach(var wall in walls)Assert.That(actors[i].CurrentBox.Overlaps(wall,.05f),Is.False);
                        for(int k=i+1;k<3;k++)Assert.That(actors[i].CurrentBox.Overlaps(actors[k].CurrentBox,.08f),Is.False);
                    }
                    if(actors.All(a=>Vector2.Distance(a.Position,a.Raw)<.1f&&a.YieldTime<=0))break;
                }
                foreach(var a in actors){Assert.That(Vector2.Distance(a.Position,a.Raw),Is.LessThan(.1f));Assert.That(a.YieldTime,Is.Zero);}
                Assert.That(trapped.Raw,Is.EqualTo(new Vector2(22,20)));Assert.That(available.Raw,Is.EqualTo(new Vector2(28,20)));
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
