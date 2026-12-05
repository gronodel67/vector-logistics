using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace VectorLogistics.Runtime
{
    public sealed class FramePacingOverlay : MonoBehaviour
    {
        private readonly float[] samples=new float[600],ordered=new float[600];
        private int cursor,count;
        private float nextRefresh;
        private GameHost host;
        private GameObject panel;
        private TMP_Text label;
        private CanvasScaler scaler;
        public bool Visible {get{return panel!=null&&panel.activeSelf;}}
        public void Initialize(GameHost game)
        {
            host=game;var root=new GameObject("Frame diagnostics",typeof(Canvas),typeof(CanvasScaler));root.transform.SetParent(transform,false);
            var canvas=root.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=-1;
            scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.matchWidthOrHeight=1;
            ApplyScale(host.Settings.UiScale);
            panel=new GameObject("F3",typeof(RectTransform));
            var rect=(RectTransform)panel.transform;rect.SetParent(root.transform,false);
            rect.anchorMin=rect.anchorMax=new Vector2(1,1);rect.pivot=new Vector2(1,1);rect.anchoredPosition=new Vector2(-16,-250);rect.sizeDelta=new Vector2(350,148);
            var factory=new UiFactory(host.Content.Font);
            label=factory.Label(rect,"",15,UiFactory.White);
            label.outlineColor=new Color32(9,12,17,255);
            label.outlineWidth=.18f;
            label.fontMaterial.EnableKeyword(ShaderUtilities.Keyword_Outline);
            label.UpdateMeshPadding();
            label.raycastTarget=false;
            UiFactory.Stretch(label.rectTransform,12,8,12,8);panel.SetActive(false);
        }
        public void Toggle(){panel.SetActive(!panel.activeSelf);nextRefresh=0;}
        internal void Hide(){panel.SetActive(false);}
        internal void ApplyScale(int scale){scaler.referenceResolution=new Vector2(1280,720)/(scale/100f);}
        private void Update()
        {
            if(host==null)return;samples[cursor]=Time.unscaledDeltaTime*1000;cursor=(cursor+1)%samples.Length;count=Math.Min(count+1,samples.Length);
            if(!Visible||Time.unscaledTime<nextRefresh)return;nextRefresh=Time.unscaledTime+0.5f;
            Array.Copy(samples,ordered,count);Array.Sort(ordered,0,count);float sum=0;for(int i=0;i<count;i++)sum+=samples[i];
            float average=sum/Math.Max(1,count),p99=ordered[Math.Max(0,(int)Math.Ceiling(count*0.99)-1)];
            label.text=host.L.Text("display.overlay",1000/Mathf.Max(average,0.01f),Time.unscaledDeltaTime*1000,p99,host.L.Text(QualitySettings.vSyncCount>0?"display.on":"display.off"),QualitySettings.vSyncCount,Screen.currentResolution.refreshRateRatio.value,Screen.width,Screen.height,host.L.Text(Screen.fullScreenMode==FullScreenMode.Windowed?"settings.window":"settings.fullscreen"));
        }
    }
}
