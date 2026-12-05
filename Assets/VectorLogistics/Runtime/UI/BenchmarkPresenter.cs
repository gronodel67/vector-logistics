using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VectorLogistics.Core;

namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
        private RectTransform benchmarkFrame;
        private RectTransform benchmarkStatus;
        private TMP_Text benchmarkStage, benchmarkPercent, benchmarkEvent;
        private Image benchmarkProgress;
        private int shownBenchmarkPhase, shownBenchmarkPercent;
        private RegionalEventKind? shownEventKind;
        private RegionalEventPhase? shownEventPhase;
        private bool benchmarkCompact;

        private void BenchmarkSetup()
        {
            var column=Panel(L.Text("benchmark.title"));
            ui.Label(column,L.Text("benchmark.intro"),16);
            ui.Label(column,L.Text("benchmark.isolated"),14,UiTheme.Muted);
            var actions=Footer();
            PreferMenuFocus(ui.Button(actions,L.Text("action.cancel"),Close,icon:UiIcon.Undo));
            ui.Button(actions,L.Text("benchmark.start"),host.StartPlayerBenchmark,!host.IoBusy,true,UiIcon.Play);
        }

        private void BenchmarkRun()
        {
            RemoveDrawer();
            drawer=ui.Box(layoutRoot,"Benchmark controls",Color.clear);
            drawer.GetComponent<Image>().raycastTarget=false;
            UiFactory.Stretch(drawer);
            var status=benchmarkStatus=ui.Card(drawer,12);
            status.anchorMin=status.anchorMax=status.pivot=Vector2.up;
            status.anchoredPosition=new Vector2(20,-18);
            status.sizeDelta=new Vector2(294,86);
            var row=ui.Row(status);
            row.GetComponent<LayoutElement>().minHeight=34;
            ui.Icon(row,UiIcon.Ledger,22,UiTheme.Accent);
            benchmarkStage=ui.Heading(row,"",15);
            benchmarkStage.GetComponent<LayoutElement>().flexibleWidth=1;
            benchmarkPercent=ui.Heading(row,"",14,UiTheme.Accent);
            benchmarkPercent.enableWordWrapping=false;
            benchmarkPercent.GetComponent<LayoutElement>().minWidth=44;
            benchmarkPercent.alignment=TextAlignmentOptions.Right;
            benchmarkProgress=ui.Progress(status,0);
            var eventRow=ui.Row(status);
            eventRow.GetComponent<LayoutElement>().minHeight=22;
            ui.Icon(eventRow,UiIcon.Error,18,UiTheme.Coral);
            benchmarkEvent=ui.Label(eventRow,"",13,UiTheme.Text);
            benchmarkEvent.GetComponent<LayoutElement>().flexibleWidth=1;
            eventRow.gameObject.SetActive(false);
            shownEventKind=null;
            shownEventPhase=null;
            shownBenchmarkPhase=shownBenchmarkPercent=-1;
            SetBenchmarkProgress(0,0,false,null);

            var stop=ui.Button(drawer,L.Text("benchmark.stop"),Close,icon:UiIcon.Close);
            var stopRect=(RectTransform)stop.transform;
            stopRect.anchorMin=stopRect.anchorMax=stopRect.pivot=Vector2.right;
            stopRect.anchoredPosition=new Vector2(-20,18);
            stopRect.sizeDelta=new Vector2(170,42);
        }

        internal void SetBenchmarkProgress(int phase,float progress,bool paused,RegionalEvent incident)
        {
            if(page!="benchmarkRun"||benchmarkStage==null)return;
            int marker=paused?-2:phase;
            if(marker!=shownBenchmarkPhase)
            {
                benchmarkStage.text=L.Text(paused?"benchmark.suspended":"benchmark.phase"+phase);
                shownBenchmarkPhase=marker;
            }
            if(shownEventKind!=incident?.Kind||shownEventPhase!=incident?.Phase)
            {
                shownEventKind=incident?.Kind;
                shownEventPhase=incident?.Phase;
                benchmarkEvent.transform.parent.gameObject.SetActive(incident!=null);
                benchmarkStatus.sizeDelta=new Vector2(294,incident==null?86:112);
                if(incident!=null)
                    benchmarkEvent.text=L.Text("event."+incident.Kind)+" · "+L.Text("event.phase."+incident.Phase);
            }
            int percent=Mathf.FloorToInt(Mathf.Clamp01(progress)*100);
            if(percent==shownBenchmarkPercent)return;
            shownBenchmarkPercent=percent;
            benchmarkPercent.text=L.Text("settings.volumePercent",percent);
            benchmarkProgress.rectTransform.anchorMax=new Vector2(percent/100f,1);
        }

        private void BenchmarkResults()
        {
            RemoveDrawer();
            var report=host.ActiveBenchmark.Report;
            drawer=ui.Box(layoutRoot,"Benchmark results",new Color(.028f,.043f,.06f,.53f));
            drawer.GetComponent<Image>().sprite=null;
            UiFactory.Stretch(drawer);
            var canvasSize=layoutRoot.rect.size;
            benchmarkCompact=canvasSize.x<760;
            benchmarkFrame=ui.Box(drawer,"Benchmark frame",UiTheme.Border);
            benchmarkFrame.anchorMin=benchmarkFrame.anchorMax=benchmarkFrame.pivot=new Vector2(.5f,.5f);
            SizeBenchmarkReport(canvasSize);
            var panel=ui.Box(benchmarkFrame,"Benchmark report",UiTheme.OutcomePanel);
            UiFactory.Stretch(panel,1,1,1,1);

            var header=ui.Row(panel);
            header.anchorMin=Vector2.up;header.anchorMax=Vector2.one;
            header.offsetMin=new Vector2(17,-56);header.offsetMax=new Vector2(-17,-9);
            ui.Icon(header,UiIcon.Ledger,28,UiTheme.Accent);
            var heading=ui.Heading(header,L.Text("benchmark.results"),26);
            heading.enableWordWrapping=false;
            heading.enableAutoSizing=true;
            heading.fontSizeMin=18;
            heading.fontSizeMax=26;
            heading.GetComponent<LayoutElement>().flexibleWidth=1;
            ui.IconButton(header,UiIcon.Close,L.Text("action.close"),Close,true,34);

            var column=ui.Scroll(panel);
            var scroll=column.GetComponentInParent<SmoothUiScroll>();
            UiFactory.Stretch((RectTransform)scroll.transform,13,58,12,64);
            scroll.viewport.GetComponent<Image>().color=Color.clear;
            var stack=column.GetComponent<VerticalLayoutGroup>();
            stack.padding=new RectOffset(4,1,2,3);stack.spacing=9;

            var stats=ui.Row(column);
            var time=TimeSpan.FromSeconds(report.Seconds);
            AddBenchmarkMetric(stats,"benchmark.average",L.Text("benchmark.oneDecimal",report.AverageFps),true);
            AddBenchmarkMetric(stats,"benchmark.minimum",L.Text("benchmark.oneDecimal",report.MinimumFps));
            if(benchmarkCompact)stats=ui.Row(column);
            AddBenchmarkMetric(stats,"benchmark.elapsed",L.Text("benchmark.timeValue",(int)time.TotalMinutes,time.Seconds));
            AddBenchmarkMetric(stats,"benchmark.frames",L.Text("benchmark.integer",report.Frames));
            BenchmarkRule(column,UiTheme.Accent);

            var tables=benchmarkCompact?column:ui.Row(column);
            if(!benchmarkCompact)tables.GetComponent<HorizontalLayoutGroup>().childAlignment=TextAnchor.UpperLeft;
            var system=BenchmarkTable(tables,"benchmark.system");
            AddBenchmarkRow(system,"benchmark.gameVersion",report.Version);
            AddBenchmarkRow(system,"benchmark.deviceModel",report.DeviceModel);
            AddBenchmarkRow(system,"benchmark.gpu",report.Gpu);
            AddBenchmarkRow(system,"benchmark.vram",MemoryLabel(report.Vram));
            AddBenchmarkRow(system,"benchmark.driver",report.Driver);
            AddBenchmarkRow(system,"benchmark.cpu",report.Cpu);
            AddBenchmarkRow(system,"benchmark.ram",MemoryLabel(report.Ram));
            AddBenchmarkRow(system,"benchmark.os",report.Os);
            AddBenchmarkRow(system,"benchmark.osVersion",report.OsVersion);
            AddBenchmarkRow(system,"benchmark.renderer",report.Renderer);

            var settings=BenchmarkTable(tables,"benchmark.gameSettings");
            AddBenchmarkRow(settings,"benchmark.preset",L.GraphicsName(report.Preset));
            if(report.UltraPilot)ui.Label(settings,L.Text("settings.ultraPilot"),13,UiFactory.Muted);
            if(report.PresetFailure!=null)
            {
                AddBenchmarkRow(settings,"benchmark.requestedPreset",L.GraphicsName(report.RequestedPreset));
                ui.Label(settings,L.Text(report.PresetFailure),13,UiFactory.Muted);
            }
            AddBenchmarkRow(settings,"benchmark.renderScale",L.Text("benchmark.scaleValue",report.RenderScale));
            AddBenchmarkRow(settings,"settings.resolution",L.Text("benchmark.resolution",report.Width,report.Height));
            AddBenchmarkRow(settings,"benchmark.windowMode",L.Text(report.WindowMode switch
            {
                FullScreenMode.Windowed=>"settings.window",
                FullScreenMode.ExclusiveFullScreen=>"benchmark.fullscreen",
                FullScreenMode.MaximizedWindow=>"benchmark.maximized",
                _=>"settings.fullscreen"
            }));
            AddBenchmarkRow(settings,"benchmark.vsync",L.Text(report.VSync>0?"display.on":"display.off"));
            string limit=L.Text(report.FpsLimit>0?"display.fps":"display.unlimited",report.FpsLimit);
            AddBenchmarkRow(settings,"display.frameLimit",report.VSync>0?L.Text("benchmark.inactiveLimit",limit):limit);
            AddBenchmarkRow(settings,"benchmark.weather",L.Text(report.Weather?"display.on":"display.off"));
            BenchmarkRule(column,UiTheme.Border);

            var graphHeader=ui.Row(column);
            graphHeader.GetComponent<LayoutElement>().minHeight=23;
            ui.Heading(graphHeader,L.Text("benchmark.frametime"),15).GetComponent<LayoutElement>().flexibleWidth=1;
            ui.Label(graphHeader,L.Text("benchmark.slowest",report.LongestFrame*1000),13,UiTheme.Muted)
                .alignment=TextAlignmentOptions.Right;
            var graph=new GameObject("Frametime history",typeof(RectTransform),typeof(LayoutElement),typeof(BenchmarkFrameGraph));
            graph.transform.SetParent(column,false);
            graph.GetComponent<LayoutElement>().preferredHeight=47;
            graph.GetComponent<BenchmarkFrameGraph>().SetHistory(report.FrameHistory,(float)report.LongestFrame*1000);

            var actions=ui.Row(panel);
            actions.anchorMin=Vector2.zero;actions.anchorMax=Vector2.right;
            actions.offsetMin=new Vector2(17,12);actions.offsetMax=new Vector2(-17,55);
            if(!benchmarkCompact)actions.GetComponent<HorizontalLayoutGroup>().childAlignment=TextAnchor.MiddleRight;
            var repeat=ui.Button(actions,L.Text("benchmark.repeat"),host.StartPlayerBenchmark,icon:UiIcon.Undo);
            var back=ui.Button(actions,L.Text("benchmark.back"),Close,true,true,UiIcon.Settings);
            if(!benchmarkCompact)
            {
                repeat.GetComponent<LayoutElement>().flexibleWidth=0;
                repeat.GetComponent<LayoutElement>().preferredWidth=165;
                back.GetComponent<LayoutElement>().flexibleWidth=0;
                back.GetComponent<LayoutElement>().preferredWidth=201;
            }
        }

        private void SizeBenchmarkReport(Vector2 viewport)
        {
            if(benchmarkFrame!=null)
                benchmarkFrame.sizeDelta=new Vector2(Mathf.Min(958,viewport.x-28),Mathf.Min(620,viewport.y-28));
        }

        private void AddBenchmarkMetric(Transform parent,string key,string value,bool primary=false)
        {
            var card=ui.Card(parent,8);
            card.GetComponent<LayoutElement>().flexibleWidth=1;
            card.GetComponent<LayoutElement>().preferredWidth=0;
            card.GetComponent<VerticalLayoutGroup>().spacing=0;
            var label=ui.Label(card,L.Text(key),13,UiTheme.Muted);
            label.alignment=TextAlignmentOptions.Center;
            var number=ui.Heading(card,value,30,primary?UiTheme.Accent:UiTheme.Text);
            number.alignment=TextAlignmentOptions.Center;
            number.enableWordWrapping=false;
            number.enableAutoSizing=true;
            number.fontSizeMin=18;
            number.fontSizeMax=30;
        }

        private RectTransform BenchmarkTable(Transform parent,string key)
        {
            var card=ui.Card(parent,9);
            card.GetComponent<LayoutElement>().flexibleWidth=1;
            card.GetComponent<LayoutElement>().preferredWidth=0;
            card.GetComponent<VerticalLayoutGroup>().spacing=0;
            ui.Heading(card,L.Text(key),16,UiTheme.Accent);
            return card;
        }

        private string MemoryLabel(int megabytes)=>megabytes>0?L.Text("benchmark.mb",megabytes):null;

        private void AddBenchmarkRow(Transform parent,string key,string value)
        {
            var row=ui.Row(parent);
            row.GetComponent<LayoutElement>().minHeight=24;
            var horizontal=row.GetComponent<HorizontalLayoutGroup>();
            horizontal.childAlignment=TextAnchor.MiddleLeft;
            var label=ui.Label(row,L.Text(key),13,UiTheme.Muted);
            var labelLayout=label.GetComponent<LayoutElement>();
            labelLayout.minWidth=labelLayout.preferredWidth=benchmarkCompact?125:148;
            var cell=ui.Label(row,string.IsNullOrWhiteSpace(value)?L.Text("benchmark.unavailable"):value.Trim(),14);
            cell.richText=false;
            cell.GetComponent<LayoutElement>().flexibleWidth=1;
            BenchmarkRule(parent,UiTheme.Border);
        }

        private void BenchmarkRule(Transform parent,Color color)
        {
            var rule=ui.Box(parent,"Divider",color);
            var image=rule.GetComponent<Image>();
            image.sprite=null;
            image.raycastTarget=false;
            rule.gameObject.AddComponent<LayoutElement>().preferredHeight=1;
        }
    }

    internal sealed class BenchmarkFrameGraph : MaskableGraphic
    {
        private float[] history;
        private float scale;

        internal void SetHistory(float[] samples,float longest)
        {
            history=samples;
            scale=Mathf.Max(20,Mathf.Ceil(longest/20)*20);
            raycastTarget=false;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            vertices.Clear();
            if(history==null)return;
            var rect=GetPixelAdjustedRect();
            for(int i=0;i<=2;i++)
            {
                float y=rect.yMin+rect.height*i/2f;
                Quad(vertices,new Vector2(rect.xMin,y),new Vector2(rect.xMax,y),UiTheme.Border,1);
            }
            Vector2 previous=default;
            bool connected=false;
            for(int i=0;i<history.Length;i++)
            {
                if(history[i]<=0){connected=false;continue;}
                var point=new Vector2(rect.xMin+rect.width*i/(history.Length-1),
                    rect.yMin+rect.height*Mathf.Clamp01(history[i]/scale));
                if(connected)Quad(vertices,previous,point,UiTheme.Accent,1.5f);
                previous=point;
                connected=true;
            }
        }

        private static void Quad(VertexHelper vertices,Vector2 from,Vector2 to,Color tint,float width)
        {
            var delta=to-from;
            var side=new Vector2(-delta.y,delta.x).normalized*width*.5f;
            int index=vertices.currentVertCount;
            vertices.AddVert(from-side,tint,Vector2.zero);
            vertices.AddVert(from+side,tint,Vector2.zero);
            vertices.AddVert(to+side,tint,Vector2.zero);
            vertices.AddVert(to-side,tint,Vector2.zero);
            vertices.AddTriangle(index,index+1,index+2);
            vertices.AddTriangle(index,index+2,index+3);
        }
    }
}
