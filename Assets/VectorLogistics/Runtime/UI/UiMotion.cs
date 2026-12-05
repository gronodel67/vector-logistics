using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
namespace VectorLogistics.Runtime
{
    public sealed class UiVolumeSlider:Slider
    {
        private RectTransform fill;
        private TMP_Text readout;
        private System.Func<int,string> format;
        private float shown;

        public void Initialize(RectTransform meter,TMP_Text number,System.Func<int,string> percent)
        {
            fill=meter;
            readout=number;
            format=percent;
            SetFill(normalizedValue);
            onValueChanged.AddListener(UpdateReadout);
        }

        internal void ShowLevel(int level)
        {
            SetValueWithoutNotify(level);
            UpdateReadout(value);
        }

        private void UpdateReadout(float level)=>readout.text=format(Mathf.RoundToInt(level));

        private void SetFill(float level)
        {
            shown=level;
            fill.anchorMax=new Vector2(level,1);
            fill.gameObject.SetActive(level>0);
        }

        private void LateUpdate()
        {
            if(fill==null||shown==normalizedValue)return;
            float duration=UiTheme.Duration(.14f);
            SetFill(duration==0?normalizedValue:Mathf.MoveTowards(shown,normalizedValue,Time.unscaledDeltaTime/duration));
        }
    }

    public sealed class UiPanelMotion:MonoBehaviour
    {
        private CanvasGroup group;private RectTransform rect;private Vector2 destination;private float elapsed;private bool closing;
        private void Awake(){rect=(RectTransform)transform;destination=rect.anchoredPosition;group=gameObject.AddComponent<CanvasGroup>();}
        public void Close(){closing=true;elapsed=0;group.blocksRaycasts=false;group.interactable=false;foreach(var selectable in GetComponentsInChildren<Selectable>(true))selectable.interactable=false;}
        private void Update(){float duration=UiTheme.Duration(UiTheme.Panel);elapsed+=Time.unscaledDeltaTime;float t=duration==0?1:Mathf.Clamp01(elapsed/duration);float ease=1-Mathf.Pow(1-t,3);group.alpha=closing?1-ease:ease;rect.anchoredPosition=destination+Vector2.left*(closing?ease:1-ease)*12;if(closing&&t>=1)Destroy(gameObject);}
    }
    public sealed class UiButtonMotion:MonoBehaviour,IPointerEnterHandler,IPointerExitHandler,ISelectHandler,IDeselectHandler
    {
        private bool hovered,focused;private Outline outline;private Button button;
        private void Awake(){button=GetComponent<Button>();outline=gameObject.AddComponent<Outline>();outline.effectDistance=new Vector2(1,-1);outline.effectColor=Color.clear;}
        public void OnPointerEnter(PointerEventData e){hovered=true;}public void OnPointerExit(PointerEventData e){hovered=false;}public void OnSelect(BaseEventData e){focused=true;outline.effectColor=UiTheme.Text;}public void OnDeselect(BaseEventData e){focused=false;outline.effectColor=Color.clear;}
        private void Update(){Color target=button.IsInteractable()?(focused?UiTheme.Text:hovered?UiTheme.Accent:Color.clear):Color.clear;if(outline.effectColor==target)return;float duration=UiTheme.Duration(.11f);float t=duration==0?1:Mathf.Min(1,Time.unscaledDeltaTime/duration);outline.effectColor=Color.Lerp(outline.effectColor,target,t);}
    }
    internal sealed class MenuFocusOutline:MonoBehaviour,ISelectHandler,IDeselectHandler
    {
        private Outline outline;
        private void Awake(){outline=gameObject.AddComponent<Outline>();outline.effectDistance=new Vector2(2,-2);outline.effectColor=Color.clear;}
        public void OnSelect(BaseEventData e){outline.effectColor=UiTheme.Text;}
        public void OnDeselect(BaseEventData e){outline.effectColor=Color.clear;}
    }
    public sealed class UiTip:MonoBehaviour,IPointerEnterHandler,IPointerExitHandler,ISelectHandler,IDeselectHandler
    {
        public string Text;public UiTooltip Hub;
        public void OnPointerEnter(PointerEventData e){if(Hub!=null)Hub.Show((RectTransform)transform,Text);}public void OnPointerExit(PointerEventData e){if(Hub!=null)Hub.Hide();}
        public void OnSelect(BaseEventData e){if(Hub!=null)Hub.Show((RectTransform)transform,Text);}public void OnDeselect(BaseEventData e){if(Hub!=null)Hub.Hide();}private void OnDisable(){if(Hub!=null)Hub.Hide();}
    }
    public sealed class UiTooltip:MonoBehaviour
    {
        private RectTransform box,root;private TMP_Text label;
        public void Initialize(UiFactory ui,RectTransform canvas){root=canvas;box=ui.Box(canvas,"Tooltip",UiTheme.Background);box.pivot=Vector2.zero;box.anchorMin=box.anchorMax=Vector2.zero;label=ui.Label(box,"",14,UiTheme.Text);UiFactory.Stretch(label.rectTransform,12,10,12,10);box.gameObject.SetActive(false);box.GetComponent<Image>().raycastTarget=false;}
        public void Show(RectTransform target,string text)
        {
            if(box==null||string.IsNullOrEmpty(text))return;label.text=text;float width=Mathf.Min(300,root.rect.width-32);var preferred=label.GetPreferredValues(text,width-24,0);box.sizeDelta=new Vector2(Mathf.Min(width,Mathf.Max(100,preferred.x+24)),preferred.y+20);
            var corners=new Vector3[4];target.GetWorldCorners(corners);Vector2 p=root.InverseTransformPoint(corners[1]);p-=root.rect.min;p.y+=8;p.x=Mathf.Clamp(p.x,12,Mathf.Max(12,root.rect.width-box.sizeDelta.x-12));p.y=Mathf.Clamp(p.y,12,Mathf.Max(12,root.rect.height-box.sizeDelta.y-12));box.anchoredPosition=p;box.SetAsLastSibling();box.gameObject.SetActive(true);
        }
        public void Hide(){if(box!=null)box.gameObject.SetActive(false);}
    }
    public sealed class SmoothUiScroll:ScrollRect
    {
        private bool wheel;private float target,speed,wheelFrom,wheelTime;
        internal bool MenuScroll;
        public override void OnScroll(PointerEventData e){if(content==null||viewport==null)return;float maximum=Mathf.Max(0,content.rect.height-viewport.rect.height);if(!wheel)target=content.anchoredPosition.y;target=Mathf.Clamp(target-e.scrollDelta.y*scrollSensitivity,0,maximum);wheel=true;wheelFrom=content.anchoredPosition.y;wheelTime=Time.unscaledTime;velocity=Vector2.zero;if(UiTheme.Duration(.18f)==0){content.anchoredPosition=new Vector2(content.anchoredPosition.x,target);wheel=false;}}
        public override void OnBeginDrag(PointerEventData e){wheel=false;base.OnBeginDrag(e);}public void StopWheel(){wheel=false;speed=0;}
        public void Reveal(float shift){target=Mathf.Clamp(content.anchoredPosition.y+shift,0,Mathf.Max(0,content.rect.height-viewport.rect.height));if(MenuScroll){StopWheel();content.anchoredPosition=new Vector2(content.anchoredPosition.x,target);}else wheel=true;}
        protected override void LateUpdate()
        {
            base.LateUpdate();
            if(!wheel||content==null)return;
            float duration=UiTheme.Duration(.18f);
            float y=target;
            if(duration>0)
            {
                if(MenuScroll)
                {
                    float t=Mathf.Clamp01((Time.unscaledTime-wheelTime)/duration);
                    y=Mathf.Lerp(wheelFrom,target,1-Mathf.Pow(1-t,3));
                }
                else y=Mathf.SmoothDamp(content.anchoredPosition.y,target,ref speed,duration,Mathf.Infinity,Time.unscaledDeltaTime);
            }
            content.anchoredPosition=new Vector2(content.anchoredPosition.x,y);
            velocity=Vector2.zero;
            if(Mathf.Abs(y-target)<.1f)StopWheel();
        }
    }
    public sealed class UiScrollHandle:MonoBehaviour,IPointerEnterHandler,IPointerExitHandler,IPointerDownHandler
    {
        public SmoothUiScroll Scroll;private bool hover;private RectTransform rect;private void Awake(){rect=(RectTransform)transform;}
        public void OnPointerEnter(PointerEventData e){hover=true;}public void OnPointerExit(PointerEventData e){hover=false;}public void OnPointerDown(PointerEventData e){Scroll.StopWheel();}
        private void Update(){rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,Mathf.Lerp(rect.rect.width,hover?12:7,UiTheme.Duration(.12f)==0?1:Time.unscaledDeltaTime*16));}
    }
}
