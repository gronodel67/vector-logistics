using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace VectorLogistics.Runtime
{
    // A short unscaled reveal. An open report has no idle animation or rebuilds.
    public sealed class OutcomeMotion : MonoBehaviour
    {
        private const float Duration=1.45f;
        private RectTransform frame,root;
        private CanvasGroup opacity;
        private OutcomeEmblem emblem;
        private LayoutElement hero;
        private TMP_Text title;
        private Material glow;
        private Image steel,profit;
        private float steelGoal,profitGoal,elapsed;
        private bool reduce,settled;
        private Vector2 lastSize;

        public void Initialize(RectTransform frame,OutcomeEmblem emblem,LayoutElement hero,TMP_Text title,
            Color accent,bool reduce,Image steel,float steelGoal,Image profit,float profitGoal)
        {
            root=(RectTransform)transform;
            opacity=gameObject.AddComponent<CanvasGroup>();
            this.frame=frame;this.emblem=emblem;this.hero=hero;this.title=title;this.reduce=reduce;
            this.steel=steel;this.steelGoal=steelGoal;this.profit=profit;this.profitGoal=profitGoal;
            if(title.fontSharedMaterial.HasProperty("_UnderlayColor"))
            {
                glow=new Material(title.fontSharedMaterial){name="Outcome title glow"};
                glow.EnableKeyword("UNDERLAY_ON");
                glow.SetColor("_UnderlayColor",new Color(accent.r,accent.g,accent.b,.49f));
                glow.SetFloat("_UnderlayDilate",.31f);
                glow.SetFloat("_UnderlaySoftness",.67f);
                title.fontSharedMaterial=glow;
                title.extraPadding=true;
                title.UpdateMeshPadding();
            }
            Fit();
            if(Static)Finish();else Present(0);
        }

        private bool Static=>reduce||UiTheme.MotionMode!=0||UiTheme.SystemReduced;
        private void Fit()
        {
            Vector2 size=root.rect.size;
            if(size==lastSize)return;
            lastSize=size;
            frame.sizeDelta=new Vector2(Mathf.Clamp(size.x-24,1,576),Mathf.Clamp(size.y-24,1,542));
            bool compact=frame.sizeDelta.y<470;
            hero.preferredHeight=compact?88:150;
            title.fontSize=title.fontSizeMax=compact?44:58;
            title.GetComponent<LayoutElement>().minHeight=compact?50:66;
        }
        private void Update()
        {
            if(root==null)return;
            Fit();
            if(settled)return;
            elapsed+=Time.unscaledDeltaTime;
            if(Static||elapsed>=Duration)Finish();else Present(elapsed);
        }
        private void Finish(){Present(Duration);settled=true;}
        private static float Ease(float t){t=1-Mathf.Clamp01(t);return 1-t*t*t;}
        private void Present(float time)
        {
            float enter=Ease(time/.34f),heading=Ease((time-.13f)/.38f);
            opacity.alpha=enter;
            frame.anchoredPosition=Vector2.down*(10*(1-enter));
            title.alpha=heading;
            title.rectTransform.localScale=Vector3.one*Mathf.Lerp(.94f,1,heading);
            emblem.Reveal(Ease(time/.58f),Mathf.Clamp01(time/Duration));
            Fill(steel,steelGoal*Ease((time-.27f)/.7f));
            Fill(profit,profitGoal*Ease((time-.34f)/.7f));
        }
        private static void Fill(Image bar,float progress)
        {
            bar.enabled=progress>.0001f;
            bar.rectTransform.anchorMax=new Vector2(progress,1);
        }
#if UNITY_EDITOR || VL_INTERNAL_BUILD
        // Sample the same reveal as a fixed pose, without altering OS or profile settings.
        public void CaptureRevealAt(float seconds){Present(Mathf.Clamp(seconds,0,Duration));settled=true;}
#endif
        private void OnDestroy(){if(glow!=null)Destroy(glow);}
    }
}
