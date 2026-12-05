#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    internal sealed class FireVisualAudit : MonoBehaviour
    {
        private static readonly int FireParameters=Shader.PropertyToID("_Fire");

        internal void Initialize(GameHost host,string output,bool preview)
        {
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--m5-output="+output)<0)
                throw new InvalidDataException("Use the same isolated directory for --m0-output and --m5-output.");
            StartCoroutine(Run(host,output,preview));
        }

        private IEnumerator Run(GameHost host,string output,bool preview)
        {
            host.HarnessMode=true;
            var difficulty=IndustryDifficulty.Normal;
            var config=EventRules.Config(difficulty);
            var demo=new IndustryDemo(difficulty,31,eventConfig:config);
            var sim=demo.Simulation;
            while(sim.GetSnapshot().State.Events.Fire?.Phase!=RegionalEventPhase.Warning&&sim.CurrentTick<=config.Events.FireLastDay*config.DayTicks)
            {
                for(int n=0;n<90;n++)demo.Step();
                yield return null;
            }
            var warning=sim.GetSnapshot().State.Events.Fire;
            if(warning?.Phase!=RegionalEventPhase.Warning)throw new InvalidOperationException("Fire warning was not reached.");
            long start=warning.StartTick;
            if(preview)
                while(sim.CurrentTick<start){for(int n=0;n<48&&sim.CurrentTick<start;n++)demo.Step();yield return null;}

            host.Settings.Quality=preview?GraphicsPreset.High:GraphicsPreset.Medium;
            host.Settings.Weather=false;
            host.Settings.Animations=0;
            host.Settings.ReducedMotion=false;
            host.ApplySettings(false);
            host.InstallSimulation(sim);
            host.Clock.SetSpeed(0);
            bool ultra=preview&&Array.IndexOf(Environment.GetCommandLineArgs(),"--m0-fire-ultra")>=0;
            if(ultra)
            {
                host.SelectGraphicsPreset(GraphicsPreset.Ultra);
                double deadline=Time.realtimeSinceStartupAsDouble+45;
                while(host.GraphicsChanging&&!host.GraphicsPreview&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
                if(!host.GraphicsPreview)throw new InvalidOperationException("Ultra fire profile unavailable: "+host.GraphicsPresetFailure);
                host.ConfirmGraphics();
                host.Ui.Close();
            }
            var midday=CalendarMetadata.FromStart(new DateTimeOffset(2026,11,28,14,0,0,TimeSpan.Zero),CalendarOrigin.TestClock);
            midday.StartUtcUnixSeconds-=CalendarMetadata.SecondsPerTick*sim.CurrentTick;
            host.SetCalendarForDiagnostics(midday);
            host.CenterEventZone(warning.Center);
            host.CameraController.Distance=preview?77:57;
            host.CameraController.Yaw=host.World.InitialYaw-35;
            host.CameraController.Snap();

            ForestFireView Effects()=>host.World.GetComponentInChildren<ForestFireView>();
            IEnumerator Shot(string name)
            {
                yield return null;
                yield return CaptureOffscreen(Path.Combine(output,name+".png"));
                yield return null;
            }
            Vector4 Parameters(ForestFireView view)
            {
                var block=new MaterialPropertyBlock();
                view.GetComponent<MeshRenderer>().GetPropertyBlock(block);
                return block.GetVector(FireParameters);
            }

            if(preview)
            {
                yield return new WaitForSecondsRealtime(.8f);
                if(Effects()==null||Effects().Sources<1)throw new InvalidOperationException("Fire preview is missing.");
                yield return Shot("fire-preview");
                File.WriteAllText(Path.Combine(output,"ready.json"),SystemJson.Write(new{
                    seed=host.State.Seed,tick=sim.CurrentTick,phase=host.State.Events.Fire.Phase.ToString(),
                    sources=Effects().Sources,build=host.Content.BuildId,preset=host.AppliedGraphicsPreset.ToString()
                }));
                if(ultra){Application.Quit(0);yield break;}
                host.HarnessMode=false;
                yield break;
            }

            host.Ui.HideForBenchmark();
            yield return Shot("fire-warning");
            bool warningClear=Effects()==null;
            while(sim.CurrentTick<start){for(int n=0;n<48&&sim.CurrentTick<start;n++)demo.Step();yield return null;}
            host.RefreshState();
            string activeHash=CanonicalStateWriter.Hex(sim.ComputeLogicalHash());
            var observations=new List<object>();
            int lastSources=0;
            bool passed=warningClear;
            foreach(string preset in new[]{"low","medium","high"})
            {
                host.Settings.Quality=preset=="high"?GraphicsPreset.High:preset=="low"?GraphicsPreset.Low:GraphicsPreset.Medium;
                host.ApplySettings(false);
                yield return new WaitForSecondsRealtime(.36f);
                var effects=Effects();
                var mesh=effects?.GetComponent<MeshFilter>().sharedMesh;
                int sources=effects?.Sources??0, sparks=effects?.Sparks??0;
                bool shown=mesh!=null&&mesh.subMeshCount>2&&mesh.GetIndexCount(1)>0&&mesh.GetIndexCount(2)>0&&sources>lastSources;
                passed&=shown&&(preset=="low"?sparks==0:sparks>0)&&host.State.Events.Fire.Phase==RegionalEventPhase.Active;
                observations.Add(new{preset,sources,sparks,quads=(mesh?.vertexCount??0)/4,shown});
                lastSources=sources;
                yield return Shot("fire-"+preset);
            }
            yield return new WaitForSecondsRealtime(.8f);
            yield return Shot("fire-high-motion");
            host.CameraController.Distance=105;
            host.CameraController.Snap();
            yield return Shot("fire-high-overview");
            host.CameraController.Distance=57;
            host.CameraController.Snap();
            bool visualHashStable=activeHash==CanonicalStateWriter.Hex(sim.ComputeLogicalHash());
            host.Settings.Animations=2;
            host.ApplySettings(false);
            yield return null;
            Vector4 frozen=Parameters(Effects());
            yield return new WaitForSecondsRealtime(.32f);
            bool reduced=Effects().Sources==lastSources&&Effects().Sparks==0&&Parameters(Effects())==frozen;
            host.Settings.Animations=0;
            host.ApplySettings(false);
            long containment=start+sim.Config.Events.FireContainment+sim.Config.Events.FireDuration/6;
            while(sim.CurrentTick<containment){for(int n=0;n<48&&sim.CurrentTick<containment;n++)demo.Step();yield return null;}
            host.RefreshState();
            yield return Shot("fire-containment");
            bool fades=host.State.Events.Fire.Phase==RegionalEventPhase.Containment&&Parameters(Effects()).y<.5f;
            while(sim.CurrentTick<warning.EndTick){for(int n=0;n<48&&sim.CurrentTick<warning.EndTick;n++)demo.Step();yield return null;}
            host.RefreshState();
            yield return Shot("fire-completed");
            bool clears=host.State.Events.Fire.Phase==RegionalEventPhase.Completed&&Effects()==null;
            passed&=visualHashStable&&reduced&&fades&&clears;
            File.WriteAllText(Path.Combine(output,"forest-fire.json"),SystemJson.Write(new{
                passed,warningClear,visualHashStable,reduced,fades,clears,observations,api=SystemInfo.graphicsDeviceType.ToString(),
                host.Content.BuildId,warning.Center,fireStart=start,warning.EndTick,seed=host.State.Seed,width=Screen.width,height=Screen.height
            }));
            Application.Quit(passed?0:1);
        }

        private static IEnumerator CaptureOffscreen(string filePath)
        {
            var camera=Camera.main;
            if(camera==null)throw new InvalidOperationException("Main camera unavailable for "+filePath);
            int width=Mathf.Max(1280,Screen.width),height=Mathf.Max(720,Screen.height);
            var canvasStates=new List<(Canvas Canvas,RenderMode Mode,Camera WorldCam,float Plane,CanvasScaler Scaler,CanvasScaler.ScaleMode ScaleMode,float ScaleFactor)>();
            foreach(var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                var scaler=canvas.GetComponent<CanvasScaler>();
                canvasStates.Add((canvas,canvas.renderMode,canvas.worldCamera,canvas.planeDistance,scaler,
                    scaler!=null?scaler.uiScaleMode:CanvasScaler.ScaleMode.ScaleWithScreenSize,scaler!=null?scaler.scaleFactor:1));
                canvas.renderMode=RenderMode.ScreenSpaceCamera;
                canvas.worldCamera=camera;
                canvas.planeDistance=.5f;
                if(scaler!=null){scaler.uiScaleMode=CanvasScaler.ScaleMode.ConstantPixelSize;scaler.scaleFactor=height/720f;}
            }
            Canvas.ForceUpdateCanvases();
            var rt=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32);
            rt.Create();
            var prevTarget=camera.targetTexture;
            float prevAspect=camera.aspect;
            var prevActive=RenderTexture.active;
            Texture2D pixels=null;
            try
            {
                camera.targetTexture=rt;
                camera.aspect=(float)width/height;
                camera.Render();
                RenderTexture.active=rt;
                pixels=new Texture2D(width,height,TextureFormat.RGBA32,false);
                pixels.ReadPixels(new Rect(0,0,width,height),0,0);
                pixels.Apply();
                var data=pixels.GetPixels32();
                int minLum=255,maxLum=0;
                int stride=Mathf.Max(1,data.Length/512);
                for(int i=0;i<data.Length;i+=stride)
                {
                    int lum=(data[i].r*77+data[i].g*150+data[i].b*29)>>8;
                    if(lum<minLum)minLum=lum;
                    if(lum>maxLum)maxLum=lum;
                }
                if(maxLum<4||maxLum-minLum<4)throw new InvalidOperationException("Blank fire screenshot: "+filePath);
                Directory.CreateDirectory(Path.GetDirectoryName(filePath));
                File.WriteAllBytes(filePath,pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=prevActive;
                camera.targetTexture=prevTarget;
                camera.aspect=prevAspect;
                foreach(var s in canvasStates)
                {
                    if(s.Canvas==null)continue;
                    s.Canvas.renderMode=s.Mode;
                    s.Canvas.worldCamera=s.WorldCam;
                    s.Canvas.planeDistance=s.Plane;
                    if(s.Scaler!=null){s.Scaler.uiScaleMode=s.ScaleMode;s.Scaler.scaleFactor=s.ScaleFactor;}
                }
                if(pixels!=null)Destroy(pixels);
                rt.Release();
                Destroy(rt);
            }
            yield return null;
        }
    }
}
#endif
