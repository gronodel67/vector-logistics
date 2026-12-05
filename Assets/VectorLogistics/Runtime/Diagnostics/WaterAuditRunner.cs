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
    internal sealed class WaterAuditRunner:MonoBehaviour
    {
        private static readonly int[] Distances={0,8,20,38,62,94,136,190,260,350,470,620,760,940};
        private static readonly Vector3[] Directions={Vector3.left,Vector3.right,Vector3.back,Vector3.forward};
        private static readonly string[] SideNames={"west","east","south","north"};
        private GameHost host;
        private string output;
        private readonly List<object> captures=new List<object>(),mouths=new List<object>();

        public void Initialize(GameHost game,string directory)
        {
            host=game;
            output=directory;
            StartCoroutine(Run());
        }

        private void View(Vector3 local,float distance,float yaw)
        {
            host.CameraController.Target=host.World.LocalPoint(local);
            host.CameraController.Distance=distance;
            host.CameraController.Yaw=host.World.InitialYaw+yaw;
            host.CameraController.Snap();
        }

        private IEnumerator Frame(string name)
        {
            yield return null;
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));
            captures.Add(new{name,seed=host.State.Seed,width=Screen.width,height=Screen.height,
                low=host.World.LowProfile,waterTime=Shader.GetGlobalFloat("_VLWaterTime"),
                camera=Camera.main.transform.position.ToString(),target=host.CameraController.Target.ToString()});
            yield return null;
        }

        private MeshFilter Water()
        {
            return host.World.transform.Find("River and lake surface").GetComponent<MeshFilter>();
        }

        private (Vector3 point,Vector4 field)[] WaterVertices()
        {
            var mesh=Water().sharedMesh;
            var field=new List<Vector4>();
            mesh.GetUVs(0,field);
            return mesh.vertices.Select((position,index)=>(position,field[index])).ToArray();
        }

        private IEnumerator Run()
        {
            host.HarnessMode=true;
            host.Settings.Width=1280;
            host.Settings.Height=720;
            host.Settings.Quality=GraphicsPreset.Medium;
            host.Settings.Animations=0;
            host.Settings.ReducedMotion=false;
            host.Settings.Weather=true;
            host.ApplyDiagnosticSettings();
            yield return new WaitForSecondsRealtime(.3f);
            var covered=new HashSet<int>();
            bool continuity=true,logicalStateUnchanged=true,exteriorLandscape=true;
            var exterior=new List<object>();
            foreach(uint seed in new[]{1u,2u,42u,20261101u})
            {
                host.NewM0DiagnosticGame(seed);
                host.SetSpeed(0);
                host.Ui.Close();
                var hash=host.Simulation.ComputeLogicalHash();
                var points=WaterVertices();
                var land=host.World.transform.Find("Unplayable landscape backdrop").GetComponent<MeshFilter>().sharedMesh.vertices;
                float edge=host.State.WorldSize*4-2;
                bool Outside(Vector3 p)=>p.x<-2||p.x>edge||p.z<-2||p.z>edge;
                int lakeCorners=points.Count(p=>Outside(p.point)&&p.field.w==0&&p.field.z>.1f);
                float summit=land.Where(Outside).Max(p=>p.y);
                var cover=host.World.ExteriorSceneryCounts();
                exteriorLandscape&=summit>20&&lakeCorners>0&&cover.trees>0&&cover.grass>0&&cover.rocks>0;
                exterior.Add(new{seed,summit,lakeCorners,cover.trees,cover.grass,cover.rocks});
                for(int side=0;side<Directions.Length;side++)
                {
                    var direction=Directions[side];
                    float seam=side%2==0?2:510;
                    var stream=points.Where(p=>p.field.w>.5&&p.field.z>.06f).ToArray();
                    var opening=stream.Where(p=>Mathf.Abs(Vector3.Dot(direction,p.point)-seam)<.001f).ToArray();
                    if(opening.Length==0)continue;
                    int[] rows=Distances.Select(distance=>stream.Count(p=>Mathf.Abs(Vector3.Dot(direction,p.point)-seam-distance)<.001f)).ToArray();
                    bool continuous=rows.All(n=>n>=opening.Length);
                    continuity&=continuous;
                    int worldSide=Array.FindIndex(Directions,v=>Vector3.Dot(v,WorldFrame.Rotation(seed)*direction)>.99f);
                    var center=opening.Select(p=>p.point).Aggregate(Vector3.zero,(sum,p)=>sum+p)/opening.Length;
                    mouths.Add(new{seed,side=SideNames[side],worldSide=SideNames[worldSide],rows,continuous});
                    if(covered.Add(worldSide))
                    {
                        float yaw=Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
                        View(center-direction*6,104,yaw);
                        yield return Frame("border-"+SideNames[worldSide]);
                    }
                }
                logicalStateUnchanged&=hash.SequenceEqual(host.Simulation.ComputeLogicalHash());
            }

            var vertices=WaterVertices();
            var river=vertices.Where(p=>p.field.w==1&&p.field.z>.24f&&p.field.z<.61f&&
                p.point.x>26&&p.point.x<480&&p.point.z>26&&p.point.z<480)
                .OrderBy(p=>(p.point-new Vector3(248,0,248)).sqrMagnitude).First();
            var lake=vertices.Where(p=>p.field.w==0&&p.field.z>.34f&&
                p.point.x>26&&p.point.x<480&&p.point.z>26&&p.point.z<480)
                .OrderBy(p=>(p.point-new Vector3(340,0,330)).sqrMagnitude).First();
            var filter=Water();
            var mesh=filter.sharedMesh;
            var material=filter.GetComponent<MeshRenderer>().sharedMaterial;
            View(river.point,31,24);
            yield return Frame("river-medium-a");
            float firstTime=Shader.GetGlobalFloat("_VLWaterTime");
            yield return new WaitForSecondsRealtime(.8f);
            yield return Frame("river-medium-b");
            bool pausedWaterMoves=Shader.GetGlobalFloat("_VLWaterTime")>firstTime+.1f;
            host.Settings.Quality=GraphicsPreset.Low;
            host.ApplySettings();
            bool lowVariant=!material.IsKeywordEnabled("_WATER_DETAIL");
            yield return Frame("river-low");
            host.Settings.Quality=GraphicsPreset.Medium;
            host.ApplySettings();
            bool sharedGeometry=material.IsKeywordEnabled("_WATER_DETAIL")&&filter.sharedMesh==mesh;
            View(lake.point,51,38);
            yield return Frame("lake-medium");
            View(river.point,31,24);
            host.Weather.DiagnosticMotion=0;
            host.Weather.DiagnosticFrame=new WeatherFrame(WeatherKind.Rain,.8f);
            yield return Frame("river-rain");
            host.Weather.DiagnosticFrame=null;
            var night=CalendarMetadata.FromStart(new DateTimeOffset(2026,11,3,23,20,0,TimeSpan.FromHours(7)),CalendarOrigin.TestClock);
            host.SetCalendarForDiagnostics(night);
            yield return Frame("river-night");
            host.Settings.Animations=2;
            host.ApplySettings();
            yield return null;
            float stoppedTime=Shader.GetGlobalFloat("_VLWaterTime");
            yield return new WaitForSecondsRealtime(.2f);
            bool motionOff=Shader.GetGlobalFloat("_VLWaterTime")==stoppedTime;
            bool passed=covered.Count==4&&continuity&&logicalStateUnchanged&&pausedWaterMoves&&lowVariant&&sharedGeometry&&motionOff&&exteriorLandscape;
            File.WriteAllText(Path.Combine(output,"water-audit.json"),SystemJson.Write(new{
                passed,build=host.Content.BuildId,continuity,logicalStateUnchanged,pausedWaterMoves,lowVariant,sharedGeometry,motionOff,exteriorLandscape,exterior,
                meshVertices=mesh.vertexCount,meshTriangles=mesh.GetIndexCount(0)/3,
                backdropTriangles=host.World.transform.Find("Unplayable landscape backdrop").GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0)/3,
                extensionDistances=Distances,mouths,captures,api=SystemInfo.graphicsDeviceType.ToString(),gpu=SystemInfo.graphicsDeviceName
            }));
            Application.Quit(passed?0:1);
        }
    }
}
#endif
