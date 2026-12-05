#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    internal static class IndustryVisualAudit
    {
        public static IEnumerator Run(GameHost host,string output,bool m4=false,bool withRival=false,bool releaseUi=false)
        {
            var difficulty=m4?IndustryDifficulty.Normal:IndustryDifficulty.Easy;
            var demo=new IndustryDemo(difficulty,m4?4u:6u,false,m4?EventRules.Config(difficulty):null);
            for(int i=0;i<1350;i++)demo.Step();
            var opened=demo.Simulation.Capture();
            LogicalSnapshot trade=null, fire=null, repair=null, crisis=null, strike=null;
            while(demo.Simulation.Result==Outcome.Running)
            {
                var result=demo.Step();
                if(trade==null&&result.Events.Any(e=>e.Code=="TradeComplete"))trade=demo.Simulation.Capture();
                if(m4&&result.Events.Any(e=>e.Code=="RegionalStarted"))
                {
                    var current=demo.Simulation.Capture();
                    if(EventRules.Active(current.State.Events.Fire))fire=current;
                    if(EventRules.Active(current.State.Events.Accident))repair=current;
                    if(EventRules.Active(current.State.Events.Crisis))crisis=current;
                }
            }
            if(demo.Simulation.Result!=Outcome.Won)throw new InvalidOperationException("Industry visual witness did not win.");
            if(m4&&!withRival)
            {
                var strikeDemo=new IndustryDemo(difficulty,1,false,EventRules.Config(difficulty),true);
                while(strikeDemo.Simulation.Result==Outcome.Running&&strike==null)
                {
                    var result=strikeDemo.Step();
                    if(!result.Events.Any(e=>e.Code=="RegionalStarted"))continue;
                    var sample=strikeDemo.Simulation.Capture();
                    if(sample.State.Events.Strikes.Any(EventRules.Active))strike=sample;
                }
                if(fire==null||repair==null||crisis==null||strike==null)
                    throw new InvalidOperationException("Missing active M4 visual witness");
            }

            var first=Simulation.Restore(demo.Simulation.Config,opened);
            var trading=Simulation.Restore(demo.Simulation.Config,trade);
            RivalSnapshot running=null,won=null,loss=null,error=null;
            if(withRival)
            {
                var configuration=demo.Simulation.Config;
                uint seed=opened.State.Seed;
                var rival=RivalSession.Start(configuration,seed);
                rival.Advance(18000,18000,double.PositiveInfinity);
                running=rival.Capture();
                while(!rival.Summary.Finished)
                {
                    rival.Advance(configuration.DeadlineTicks,240,double.PositiveInfinity);
                    yield return null;
                }
                if(rival.Summary.Outcome!=Outcome.Won)throw new InvalidOperationException("M5 visual rival did not win");
                won=rival.Capture();
                var idle=new Simulation(configuration,seed);
                while(idle.Result==Outcome.Running)
                {
                    for(int i=0;i<240&&idle.Result==Outcome.Running;i++)idle.Step();
                    yield return null;
                }
                loss=new RivalSnapshot{World=idle.Capture().State,ConfirmedTick=idle.CurrentTick};
                error=new RivalSnapshot{Failure=RivalFailure.Simulation,ConfirmedTick=18000};
            }
            string[] views=withRival?new[]{"new","rival-running","rival-won","rival-loss","rival-error","rival-detail"}:
                m4?new[]{"new","survey","inspector","route","market","outcome","events","fire","repair","crisis","strike"}:
                new[]{"new","survey","inspector","route","market","outcome"};
            if(releaseUi)views=views.Concat(new[]{"settings","tutorial","help","report","credits"}).ToArray();
            var reports=new List<object>();
            var bounds=new Vector3[4];
            int errors=0;
            host.Settings.Weather=false;
            host.Settings.ReducedMotion=true;
            foreach(string language in new[]{"ru","en"})
            foreach(var size in new[]{new Vector2Int(800,600),new Vector2Int(1280,720),new Vector2Int(1920,1080),new Vector2Int(2560,1440)})
            foreach(int scale in new[]{100,125,150})
            {
                host.SetLanguage(language);
                var camera=Camera.main;
                var canvas=host.Ui.Canvas;
                var scaler=canvas.GetComponent<CanvasScaler>();
                var target=new RenderTexture(size.x,size.y,24);
                target.Create();
                camera.targetTexture=target;
                camera.aspect=(float)size.x/size.y;
                canvas.renderMode=RenderMode.ScreenSpaceCamera;
                canvas.worldCamera=camera;canvas.planeDistance=.5f;
                scaler.uiScaleMode=CanvasScaler.ScaleMode.ConstantPixelSize;
                scaler.scaleFactor=size.y/720f*scale/100f;

                host.InstallSimulation(first);host.SetSpeed(0);
                foreach(string view in views)
                {
                    string page=view;
                    if(page=="inspector")
                    {
                        host.Selection=host.State.Industry.Deposits.Last(d=>d.Revealed).Id;
                        host.Center(host.Selection);
                    }
                    if(page=="route"){host.InstallSimulation(trading);host.SetSpeed(0);}
                    if(page=="outcome")
                    {
                        host.InstallSimulation(demo.Simulation);
                        host.SetSpeed(0);
                    }
                    if(view.StartsWith("rival-",StringComparison.Ordinal))
                    {
                        var configuration=demo.Simulation.Config;
                        var sample=view=="rival-running"?running:view=="rival-loss"?loss:view=="rival-error"?error:won;
                        host.InstallSimulation(demo.Simulation,null,RivalSession.Restore(configuration,sample));
                        host.SetSpeed(0);page=view=="rival-detail"?"contract":"outcome";
                    }
                    if(page=="fire"||page=="repair")
                    {
                        var fixture=page=="fire"?fire:repair;
                        if(fixture==null)continue;
                        host.InstallSimulation(Simulation.Restore(demo.Simulation.Config,fixture));host.SetSpeed(0);
                        if(page=="fire"){host.CenterEventZone(fixture.State.Events.Fire.Center);page="events";}
                        else
                        {
                            host.Selection=fixture.State.Events.Accident.TargetId;
                            host.Center(host.Selection);page="inspector";
                        }
                    }
                    if(page=="crisis")
                    {
                        host.InstallSimulation(Simulation.Restore(demo.Simulation.Config,crisis));
                        host.SetSpeed(0);page="market";
                    }
                    if(page=="strike")
                    {
                        host.InstallSimulation(Simulation.Restore(demo.Simulation.Config,strike));host.SetSpeed(0);
                        host.Selection=strike.State.Events.Strikes.Last().TargetId;
                        host.Center(host.Selection);page="inspector";
                    }
                    host.Ui.Show(page);
                    host.CameraController.Snap();
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    Canvas.ForceUpdateCanvases();
                    camera.Render();
                    var prior=RenderTexture.active;RenderTexture.active=target;
                    var pixels=new Texture2D(size.x,size.y,TextureFormat.RGBA32,false);
                    pixels.ReadPixels(new Rect(0,0,size.x,size.y),0,0);pixels.Apply();
                    string name=$"{language}-{size.x}x{size.y}-{scale}-{view}.png";
                    File.WriteAllBytes(Path.Combine(output,name),pixels.EncodeToPNG());
                    UnityEngine.Object.Destroy(pixels);
                    RenderTexture.active=prior;
                    var overflows=canvas.GetComponentsInChildren<TMP_Text>()
                        .Where(t=>t.isActiveAndEnabled&&t.isTextOverflowing)
                        .Select(t=>new{t.text,mode=t.overflowMode.ToString(),masked=t.GetComponentInParent<RectMask2D>()!=null}).ToArray();
                    errors+=overflows.Count(o=>!o.masked&&o.mode!="Ellipsis");
                    var rivalText=canvas.GetComponentsInChildren<TMP_Text>().FirstOrDefault(text=>text.name=="Rival status");
                    bool rivalPresent=rivalText!=null&&!string.IsNullOrWhiteSpace(rivalText.text);
                    if(view.StartsWith("rival-",StringComparison.Ordinal)&&!rivalPresent)errors++;
                    bool rivalInViewport=false;
                    var comparison=canvas.GetComponentsInChildren<TMP_Text>().FirstOrDefault(text=>text.name=="Rival comparison");
                    bool comparisonInViewport=comparison!=null&&InViewport(comparison);
                    if(rivalPresent)
                    {
                        rivalInViewport=InViewport(rivalText);
                        if(size.x==1280&&size.y==720&&scale==100&&
                            (!rivalInViewport || comparison!=null&&!comparisonInViewport))errors++;
                    }
                    reports.Add(new{page,language,width=size.x,height=size.y,scale,file=name,overflows,rivalPresent,
                        rivalInViewport,comparisonPresent=comparison!=null,comparisonInViewport});
                }
                camera.targetTexture=null;target.Release();UnityEngine.Object.Destroy(target);
            }

            using(var art=new FreightArt(host.Content.WorldShader))
            {
                var geometry=new List<object>();
                foreach(var recipe in demo.Simulation.Config.Industry.Recipes.Where(r=>IndustryArt.HasModel(r.Building.Kind)))
                    foreach(var stage in new[]{Stage.Site,Stage.Frame,Stage.Ready})
                    foreach(bool low in new[]{false,true})
                    {
                        var mesh=IndustryArt.Build(art,recipe.Building.Kind,stage,low,out var solids);
                        geometry.Add(new{recipe.Building.Kind,stage,low,triangles=mesh.GetIndexCount(0)/3,parts=solids.Length});
                    }
                File.WriteAllText(Path.Combine(output,"geometry.json"),SystemJson.Write(geometry));
            }
            File.WriteAllText(Path.Combine(output,"visual.json"),SystemJson.Write(new{
                passed=errors==0,errors,reports,scope="RenderTexture with screen-space Camera UI",buildId=host.Content.BuildId
            }));
            Application.Quit(errors==0?0:1);

            bool InViewport(TMP_Text text)
            {
                var mask=text.GetComponentInParent<RectMask2D>();
                if(mask==null)return false;
                var viewport=mask.rectTransform;
                text.rectTransform.GetWorldCorners(bounds);
                return bounds.All(corner=>viewport.rect.Contains((Vector2)viewport.InverseTransformPoint(corner)));
            }
        }
    }
}
#endif
