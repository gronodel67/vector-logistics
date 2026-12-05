#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    internal sealed class FenceAuditRunner:MonoBehaviour
    {
        private static readonly Vector3[] Directions={Vector3.left,Vector3.right,Vector3.back,Vector3.forward};
        private static readonly string[] Sides={"west","east","south","north"};
        private readonly List<object> maps=new List<object>(),captures=new List<object>();
        private GameHost host;
        private string output;
        private bool passed=true;
        private readonly HashSet<int> covered=new HashSet<int>();

        public void Initialize(GameHost game,string directory)
        {
            host=game;
            output=directory;
            StartCoroutine(Run());
        }

        private void View(Vector3 point,float distance,float yaw)
        {
            host.CameraController.Target=host.World.LocalPoint(point);
            host.CameraController.Distance=distance;
            host.CameraController.Yaw=host.World.InitialYaw+yaw;
            host.CameraController.Snap();
        }

        private IEnumerator Frame(string name)
        {
            yield return new WaitForSecondsRealtime(.28f);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));
            captures.Add(new{name,seed=host.State.Seed,width=Screen.width,height=Screen.height,
                low=host.World.LowProfile,camera=Camera.main.transform.position.ToString()});
            yield return null;
        }

        private MeshRenderer Water()=>host.World.transform.Find("River and lake surface").GetComponent<MeshRenderer>();

        private void Measure()
        {
            var world=host.World;
            var fence=world.Boundary;
            float Ground(Vector3 p)=>world.GroundHeight(world.LocalPoint(p));
            var sections=fence.GetComponentsInChildren<MeshFilter>();
            int materials=sections.Select(m=>m.GetComponent<MeshRenderer>().sharedMaterial).Distinct().Count();
            float gate=host.State.Buildings.First(b=>b.Kind==BuildingKind.Gate).Access.Y*4;
            float length=0,steepest=0;
            int submergedPanels=0,footings=0,wetFootings=0;
            bool clearGate=true,grounded=true,submerged=true;
            foreach(var section in sections)
            {
                var mesh=section.sharedMesh;
                var vertices=mesh.vertices;
                var flags=new List<Vector2>();
                mesh.GetUVs(1,flags);
                for(int i=0;i<vertices.Length;i+=4)
                {
                    var p=vertices[i];
                    if(flags[i].x>0)
                    {
                        var q=vertices[i+3];
                        length+=Vector2.Distance(new Vector2(p.x,p.z),new Vector2(q.x,q.z));
                        steepest=Mathf.Max(steepest,Mathf.Abs(p.y-q.y));
                        if(Mathf.Abs(p.x-fence.Minimum)<.001f&&Mathf.Abs(q.x-fence.Minimum)<.001f)
                            clearGate&=Mathf.Max(p.z,q.z)<=gate-6.399f||Mathf.Min(p.z,q.z)>=gate+6.399f;
                        if(flags[i].x>1.5f)
                        {
                            submergedPanels++;
                            submerged&=p.y<=Ground(p)-.11f&&q.y<=Ground(q)-.11f&&
                                vertices[i+1].y>=WaterLandscape.Level+1.17f&&vertices[i+2].y>=WaterLandscape.Level+1.17f;
                        }
                    }
                    else if(flags[i].y==2)
                    {
                        var box=new Bounds(vertices[i],Vector3.zero);
                        var post=new Bounds(vertices[i+20],Vector3.zero);
                        for(int j=1;j<20;j++){box.Encapsulate(vertices[i+j]);post.Encapsulate(vertices[i+20+j]);}
                        float bed=Ground(box.center);
                        footings++;
                        if(bed<WaterLandscape.Level-.045f)wetFootings++;
                        grounded&=box.min.y<=bed-.30f&&Mathf.Abs(box.max.y-bed-.17f)<.003f&&
                            post.min.y<box.max.y&&post.max.y>=Mathf.Max(bed,WaterLandscape.Level)+1.26f;
                        i+=16;
                    }
                }
            }
            int colliders=fence.GetComponentsInChildren<Collider>().Length;
            bool continuous=Mathf.Abs(length-(512*4-12.8f))<.025f;
            bool valid=continuous&&clearGate&&grounded&&submerged&&submergedPanels>0&&wetFootings>0&&
                materials==1&&sections.Length==16&&fence.TriangleCount<12000&&colliders==0;
            passed&=valid;
            maps.Add(new{seed=host.State.Seed,orientation=WorldGenerator.QuarterTurns(host.State.Seed),
                valid,continuous,clearGate,grounded,submerged,submergedPanels,wetFootings,footings,
                steepest,colliders,length,triangles=fence.TriangleCount,sections=sections.Length,materials});
        }

        private IEnumerator Crossings()
        {
            var mesh=Water().GetComponent<MeshFilter>().sharedMesh;
            var fields=new List<Vector4>();
            mesh.GetUVs(0,fields);
            var vertices=mesh.vertices;
            for(int side=0;side<Directions.Length;side++)
            {
                var direction=Directions[side];
                float edge=side%2==0?2:510;
                var wet=vertices.Where((p,i)=>fields[i].w>.5f&&fields[i].z>.06f&&
                    Mathf.Abs(Vector3.Dot(direction,p)-edge)<.001f).ToArray();
                if(wet.Length==0)continue;
                int worldSide=Array.FindIndex(Directions,v=>Vector3.Dot(v,WorldFrame.Rotation(host.State.Seed)*direction)>.99f);
                if(!covered.Add(worldSide))continue;
                var center=wet.Aggregate(Vector3.zero,(sum,p)=>sum+p)/wet.Length;
                float yaw=Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
                View(center-direction*6,75,yaw+17);
                yield return Frame("river-"+Sides[worldSide]);
                if(worldSide!=1)continue;
                View(center-direction*2,25,yaw+34);
                yield return Frame("river-medium");
                var water=Water();
                water.enabled=false;
                try{yield return Frame("river-bed-inspection");}
                finally{water.enabled=true;}
                host.Settings.Quality=GraphicsPreset.Low;
                host.ApplySettings();
                yield return Frame("river-low");
                host.Settings.Quality=GraphicsPreset.Medium;
                host.ApplySettings();
            }
        }

        private IEnumerator Run()
        {
            host.HarnessMode=true;
            host.Settings.Width=1280;
            host.Settings.Height=720;
            host.Settings.Quality=GraphicsPreset.Medium;
            host.Settings.Weather=false;
            host.Settings.Animations=2;
            host.ApplyDiagnosticSettings();
            yield return new WaitForSecondsRealtime(.3f);
            bool sameHash=true,profiles=true;
            foreach(uint seed in new[]{1u,2u,3u,6u})
            {
                host.NewM0DiagnosticGame(seed);
                host.SetSpeed(0);
                host.Ui.Close();
                host.Ui.HideForBenchmark();
                var hash=host.Simulation.ComputeLogicalHash();
                Measure();
                var fence=host.World.Boundary;
                var section=fence.GetComponentInChildren<MeshFilter>();
                var mesh=section.sharedMesh;
                var material=section.GetComponent<MeshRenderer>().sharedMaterial;
                fence.SetLow(true);
                profiles&=!material.IsKeywordEnabled("_FENCE_DETAIL");
                fence.SetLow(false);
                profiles&=material.IsKeywordEnabled("_FENCE_DETAIL")&&section.sharedMesh==mesh;
                View(new Vector3(3,2,64),22,252);
                yield return Frame("entry-q"+WorldGenerator.QuarterTurns(seed));
                yield return Crossings();
                sameHash&=hash.SequenceEqual(host.Simulation.ComputeLogicalHash());
            }
            View(new Vector3(3,2,3),24,222);
            yield return Frame("corner-medium");
            var night=CalendarMetadata.FromStart(new DateTimeOffset(2026,11,3,23,20,0,TimeSpan.FromHours(7)),CalendarOrigin.TestClock);
            host.SetCalendarForDiagnostics(night);
            View(new Vector3(3,2,64),24,247);
            host.World.Boundary.SetEmphasis(true);
            yield return Frame("entry-night");
            passed&=sameHash&&profiles&&covered.Count==4;
            File.WriteAllText(Path.Combine(output,"fence-audit.json"),SystemJson.Write(new{
                passed,build=host.Content.BuildId,profiles,simulationUnchanged=sameHash,maps,captures,
                waterLevel=WaterLandscape.Level,railHeight=WorldBoundaryView.RailHeight,
                api=SystemInfo.graphicsDeviceType.ToString(),gpu=SystemInfo.graphicsDeviceName
            }));
            Application.Quit(passed?0:1);
        }
    }
}
#endif
