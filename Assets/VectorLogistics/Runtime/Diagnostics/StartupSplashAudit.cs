#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System.Collections;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    internal sealed class StartupSplashAudit
    {
        private readonly string output;
        private readonly List<object> captures=new List<object>();
        private readonly Vector3[] corners=new Vector3[4];
        private float lastProgress;
        private bool monotone=true,layoutPassed=true,jinglePlaying;
        private int audioSamples, menuAudioSamples, clipSamples;
        private bool jingleAtMenu,menuReceivesPointer;
        private bool first,settled;

        public StartupSplashAudit(string[] arguments)
        {
            output=ReplayRunner.OutputDirectory(arguments);
            Directory.CreateDirectory(output);
        }

        public IEnumerator Sample(float elapsed,float displayed,float sceneProgress,TextMeshProUGUI title,
            TextMeshProUGUI footer,RectTransform studio,RectTransform track,AudioSource source,bool reduced,string language)
        {
            monotone&=displayed>=lastProgress&&displayed<=sceneProgress+.001f;
            lastProgress=displayed;
            ObserveAudio(source);
            string phase=null;
            if(!first&&elapsed>=.07f){first=true;phase="reveal";}
            else if(!settled&&elapsed>=(reduced?.14f:1f)){settled=true;phase="settled";}
            if(phase==null)yield break;

            yield return new WaitForEndOfFrame();
            Rect titleBox=Bounds(title.rectTransform),footerBox=Bounds(footer.rectTransform),studioBox=Bounds(studio),trackBox=Bounds(track);
            var titleText=title.GetRenderedValues();
            var footerText=footer.GetRenderedValues();
            bool valid=titleText.x>0&&footerText.x>0&&
                titleText.x<=title.rectTransform.rect.width+.5f&&footerText.x<=footer.rectTransform.rect.width+.5f&&
                Inside(titleBox)&&Inside(footerBox)&&Inside(studioBox)&&Inside(trackBox)&&
                !titleBox.Overlaps(studioBox)&&!footerBox.Overlaps(studioBox)&&!trackBox.Overlaps(studioBox);
            layoutPassed&=valid;
            ScreenCapture.CaptureScreenshot(Path.Combine(output,phase+".png"));
            captures.Add(new{phase,elapsed,displayed,sceneProgress,width=Screen.width,height=Screen.height,
                language,reduced,title=title.text,footer=footer.text,valid,
                titleBox=Values(titleBox),footerBox=Values(footerBox),studioBox=Values(studioBox),trackBox=Values(trackBox)});
        }

        public void ObserveAudio(AudioSource source)
        {
            if(source==null)return;
            jinglePlaying|=source.isPlaying;
            audioSamples=Mathf.Max(audioSamples,source.timeSamples);
            clipSamples=source.clip.samples;
        }

        public IEnumerator MenuVisible(AudioSource source)
        {
            ObserveAudio(source);
            jingleAtMenu=source!=null&&source.isPlaying;
            menuAudioSamples=source==null?0:source.timeSamples;
            yield return new WaitForEndOfFrame();
            var button=Object.FindFirstObjectByType<GameHost>()?.Ui.CurrentPanel?.GetComponentInChildren<Button>();
            if(button!=null&&EventSystem.current!=null)
            {
                var rect=(RectTransform)button.transform;
                var hits=new List<RaycastResult>();
                EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current)
                {
                    position=RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center))
                },hits);
                menuReceivesPointer=hits.Count>0&&hits[0].gameObject.transform.IsChildOf(rect);
            }
            ScreenCapture.CaptureScreenshot(Path.Combine(output,"menu.png"));
            yield return null;
        }

        public IEnumerator Complete()
        {
            yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();
            bool menu=host!=null&&host.Ui.Page=="menu"&&host.Simulation==null;
            bool passed=menu&&menuReceivesPointer&&first&&layoutPassed&&monotone;
            File.WriteAllText(Path.Combine(output,"startup.json"),SystemJson.Write(new{passed,menu,layoutPassed,monotone,
                menuReceivesPointer,jinglePlaying,jingleAtMenu,menuAudioSamples,audioSamples,clipSamples,build=host?.Content.BuildId,api=SystemInfo.graphicsDeviceType.ToString(),
                captures,scope="native Player frames; AudioSource playback telemetry, not a physical output recording"}));
            Application.Quit(passed?0:1);
        }

        private Rect Bounds(RectTransform transform)
        {
            transform.GetWorldCorners(corners);
            return Rect.MinMaxRect(corners[0].x,corners[0].y,corners[2].x,corners[2].y);
        }

        private static bool Inside(Rect bounds)=>bounds.xMin>=0&&bounds.yMin>=0&&bounds.xMax<=Screen.width&&bounds.yMax<=Screen.height;
        private static float[] Values(Rect bounds)=>new[]{bounds.xMin,bounds.yMin,bounds.xMax,bounds.yMax};
    }
}
#endif
