using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace VectorLogistics.Runtime
{
    public sealed class UiFactory
    {
        public static readonly Color Ink=UiTheme.Background,Paper=UiTheme.Surface,Muted=UiTheme.Muted,Accent=UiTheme.Accent,White=UiTheme.Text;
        private readonly TMP_FontAsset font;
        private readonly ITextPreprocessor emoji;
        public Action<Action> UserAction;public LocalizationCatalog Catalog;public UiTooltip Tooltips;
        internal Func<bool> MenuInputAllowed;
        public UiFactory(TMP_FontAsset font){this.font=font;emoji=EmojiText.Configure(font);}
        public RectTransform Box(Transform parent,string name,Color color)
        {var obj=new GameObject(name,typeof(RectTransform),typeof(Image));obj.transform.SetParent(parent,false);var image=obj.GetComponent<Image>();image.color=color;image.sprite=UiTheme.Rounded;image.type=Image.Type.Sliced;return obj.GetComponent<RectTransform>();}
        public TMP_Text Label(Transform parent,string text,float size=18,Color? color=null)
        {
            var obj=new GameObject("Label",typeof(RectTransform),typeof(TextMeshProUGUI),typeof(LayoutElement));obj.transform.SetParent(parent,false);var label=obj.GetComponent<TextMeshProUGUI>();label.font=font;label.textPreprocessor=emoji;label.fontSize=size;label.color=color??White;label.text=text;label.enableWordWrapping=true;label.raycastTarget=false;label.overflowMode=TextOverflowModes.Masking;
            label.lineSpacing=3;
            label.paragraphSpacing=7;
            var layout=obj.GetComponent<LayoutElement>();layout.minHeight=size+8;layout.preferredHeight=-1;layout.minWidth=0;return label;
        }
        public TMP_Text Heading(Transform parent,string text,float size=20,Color? color=null)
        {
            var label=Label(parent,text,size,color);
            label.fontStyle=FontStyles.Bold;
            return label;
        }
        public Image Icon(Transform parent,UiIcon icon,float size=24,Color? color=null)
        {
            var obj=new GameObject("Icon "+icon,typeof(RectTransform),typeof(Image),typeof(LayoutElement));obj.transform.SetParent(parent,false);var image=obj.GetComponent<Image>();image.sprite=IconLibrary.Get(icon);image.color=color??White;image.raycastTarget=false;image.preserveAspect=true;var layout=obj.GetComponent<LayoutElement>();layout.minWidth=layout.preferredWidth=size;layout.minHeight=layout.preferredHeight=size;layout.flexibleWidth=0;return image;
        }
        public UiIcon Resolve(string text){return IconLibrary.ForKey(Catalog==null?text:Catalog.KeyFor(text));}
        public void Tip(Component target,string text){var tip=target.gameObject.AddComponent<UiTip>();tip.Text=text;tip.Hub=Tooltips;}
        public Button Button(Transform parent,string text,Action action,bool enabled=true,bool accent=false,UiIcon icon=UiIcon.Auto)
        {
            var rect=Box(parent,text,accent?Accent:UiTheme.Raised);var button=rect.gameObject.AddComponent<Button>();button.targetGraphic=rect.GetComponent<Image>();rect.gameObject.AddComponent<ScrollFocus>();rect.gameObject.AddComponent<UiButtonMotion>();
            var colors=button.colors;colors.normalColor=Color.white;colors.highlightedColor=new Color(1.18f,1.18f,1.18f);colors.pressedColor=new Color(.76f,.84f,.87f);colors.selectedColor=Color.white;colors.disabledColor=new Color(.62f,.66f,.69f);colors.fadeDuration=UiTheme.Duration(UiTheme.Interaction);button.colors=colors;button.interactable=enabled;
            var glyph=Icon(rect,icon==UiIcon.Auto?Resolve(text):icon,24,accent?Ink:White);var gr=(RectTransform)glyph.transform;gr.anchorMin=gr.anchorMax=new Vector2(0,.5f);gr.pivot=new Vector2(0,.5f);gr.anchoredPosition=new Vector2(10,0);gr.sizeDelta=new Vector2(24,24);glyph.GetComponent<LayoutElement>().ignoreLayout=true;
            var label=Label(rect,text,16,accent?Ink:White);Stretch(label.rectTransform,42,6,10,6);label.alignment=TextAlignmentOptions.Center;label.enableAutoSizing=true;label.fontSizeMin=14;label.fontSizeMax=16;label.enableWordWrapping=false;label.overflowMode=TextOverflowModes.Ellipsis;
            bool menu=MenuControl(parent);
            if(menu)
            {
                label.alignment=TextAlignmentOptions.MidlineLeft;
                colors.fadeDuration=UiTheme.Duration(.11f);button.colors=colors;
                string key=Catalog?.KeyFor(text);
                if(key!=null&&key!="action")rect.GetComponent<ScrollFocus>().SemanticId=key;
            }
            var layout=rect.gameObject.AddComponent<LayoutElement>();layout.minHeight=menu?44:42;layout.preferredHeight=44;layout.minWidth=0;layout.flexibleWidth=1;
            button.onClick.AddListener(()=>{if(!menu||button.IsActive()&&button.IsInteractable()&&MenuInputAllowed?.Invoke()!=false)InvokeAction(action);});
            Tip(button,text);return button;
        }
        public Button IconButton(Transform parent,UiIcon icon,string tooltip,Action action,bool enabled=true,float size=42)
        {
            var button=Button(parent,tooltip,action,enabled,false,icon);CenterButtonIcon(button,size);
            var layout=button.GetComponent<LayoutElement>();layout.minWidth=layout.preferredWidth=size;layout.minHeight=layout.preferredHeight=size;layout.flexibleWidth=0;return button;
        }
        internal void CenterButtonIcon(Button button,float size=44)
        {
            button.GetComponentInChildren<TMP_Text>().gameObject.SetActive(false);
            foreach(var image in button.GetComponentsInChildren<Image>())
            {
                if(image==button.image)continue;
                var rect=(RectTransform)image.transform;
                rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f);
                rect.anchoredPosition=Vector2.zero;
                rect.sizeDelta=Vector2.one*Mathf.Min(32,size-10);
            }
        }
        private static bool MenuControl(Transform parent)=>parent.GetComponentInParent<MenuPanelMotion>()!=null;
        public RectTransform Card(Transform parent,int padding=12){var card=Box(parent,"Card",UiTheme.Raised);var group=card.gameObject.AddComponent<VerticalLayoutGroup>();group.padding=new RectOffset(padding,padding,padding,padding);group.spacing=8;group.childControlWidth=group.childControlHeight=true;group.childForceExpandHeight=false;card.gameObject.AddComponent<LayoutElement>().minWidth=0;return card;}
        public Image Progress(Transform parent,float value,Color? color=null)
        {
            var track=Box(parent,"Progress",Ink);track.gameObject.AddComponent<LayoutElement>().preferredHeight=8;var fill=Box(track,"Fill",color??Accent);fill.anchorMin=Vector2.zero;fill.anchorMax=new Vector2(Mathf.Clamp01(value),1);fill.offsetMin=fill.offsetMax=Vector2.zero;fill.GetComponent<Image>().raycastTarget=false;return fill.GetComponent<Image>();
        }
        internal UiVolumeSlider VolumeSlider(Transform parent,string title,int value,Func<int,string> percent,Action<int> change)
        {
            var card=Card(parent);
            var row=Row(card);
            Icon(row,UiIcon.Volume,24,Accent);
            Heading(row,title,17).GetComponent<LayoutElement>().flexibleWidth=1;
            var badge=Box(row,"Level",Ink);
            var badgeLayout=badge.gameObject.AddComponent<LayoutElement>();
            badgeLayout.minWidth=badgeLayout.preferredWidth=58;
            badgeLayout.minHeight=30;
            var number=Heading(badge,percent(value),15,Accent);
            Stretch(number.rectTransform);
            number.alignment=TextAlignmentOptions.Center;
            number.enableWordWrapping=false;

            var root=Box(card,title,Ink);
            var layout=root.gameObject.AddComponent<LayoutElement>();
            root.gameObject.AddComponent<ScrollFocus>();
            layout.minHeight=MenuControl(parent)?44:40;
            var rail=Box(root,"Track",UiTheme.Border);
            Stretch(rail,13,16,13,16);
            rail.GetComponent<Image>().raycastTarget=false;
            var fill=Box(rail,"Level fill",Accent);
            Stretch(fill);
            fill.GetComponent<Image>().raycastTarget=false;
            var handleArea=new GameObject("Handle travel",typeof(RectTransform)).GetComponent<RectTransform>();
            handleArea.SetParent(root,false);
            Stretch(handleArea,13,9,13,9);
            var handle=Box(handleArea,"Handle",White);
            handle.anchorMin=handle.anchorMax=new Vector2(0,.5f);
            handle.sizeDelta=new Vector2(18,0);

            var slider=root.gameObject.AddComponent<UiVolumeSlider>();
            if(MenuControl(parent))root.gameObject.AddComponent<MenuFocusOutline>();
            slider.handleRect=handle;
            slider.targetGraphic=handle.GetComponent<Image>();
            slider.maxValue=100;
            slider.wholeNumbers=true;
            var colors=slider.colors;
            colors.highlightedColor=Accent;
            colors.selectedColor=Accent;
            colors.pressedColor=UiTheme.OutcomeWin;
            colors.fadeDuration=UiTheme.Duration(UiTheme.Interaction);
            slider.colors=colors;
            slider.SetValueWithoutNotify(value);
            slider.Initialize(fill,number,percent);
            slider.onValueChanged.AddListener(v=>change(Mathf.RoundToInt(v)));
            return slider;
        }
        public void Help(Transform parent,string description)
        {
            var box=Card(parent,8);var button=Button(box,Catalog?.Text("ui.details")??"",()=>{},true,false,UiIcon.Help);var explanation=Label(box,description,14,Muted);explanation.gameObject.SetActive(false);button.onClick.AddListener(()=>explanation.gameObject.SetActive(!explanation.gameObject.activeSelf));
        }
        public TMP_InputField Input(Transform parent,string value,string placeholder,int limit=32)
        {
            var rect=Box(parent,"Input",Ink);var input=rect.gameObject.AddComponent<TMP_InputField>();input.richText=false;var viewport=new GameObject("Text viewport",typeof(RectTransform),typeof(RectMask2D)).GetComponent<RectTransform>();viewport.SetParent(rect,false);Stretch(viewport,10,5,10,5);var text=Label(viewport,value,16);text.textPreprocessor=null;Stretch(text.rectTransform);text.enableWordWrapping=false;
            rect.gameObject.AddComponent<ScrollFocus>();var prompt=Label(viewport,placeholder,16,Muted);Stretch(prompt.rectTransform);input.textViewport=viewport;input.textComponent=text;input.placeholder=prompt;input.characterLimit=limit;input.text=value;input.caretColor=Accent;input.selectionColor=new Color(.25f,.75f,.75f,.4f);
            bool menu=MenuControl(parent);
            var layout=rect.gameObject.AddComponent<LayoutElement>();layout.preferredHeight=layout.minHeight=menu?44:42;layout.minWidth=0;layout.flexibleWidth=1;
            if(menu)rect.gameObject.AddComponent<MenuFocusOutline>();
            return input;
        }
        public TMP_Dropdown Dropdown(Transform parent,string[] options,int value,Action<int> changed)
        {
            var root=Box(parent,"Dropdown",Ink);var dropdown=root.gameObject.AddComponent<TMP_Dropdown>();var glyph=Icon(root,options.Length==0?UiIcon.Empty:Resolve(options[Mathf.Clamp(value,0,options.Length-1)]),24);var gr=(RectTransform)glyph.transform;gr.anchorMin=gr.anchorMax=gr.pivot=new Vector2(0,.5f);gr.anchoredPosition=new Vector2(8,0);gr.sizeDelta=Vector2.one*24;glyph.GetComponent<LayoutElement>().ignoreLayout=true;
            var label=Label(root,"",15);Stretch(label.rectTransform,38,5,24,5);label.enableWordWrapping=false;label.overflowMode=TextOverflowModes.Ellipsis;dropdown.captionText=label;dropdown.captionImage=glyph;root.gameObject.AddComponent<ScrollFocus>();var arrow=Icon(root,UiIcon.Down,16,Muted);var ar=(RectTransform)arrow.transform;ar.anchorMin=ar.anchorMax=ar.pivot=new Vector2(1,.5f);ar.anchoredPosition=new Vector2(-6,0);ar.sizeDelta=Vector2.one*16;arrow.GetComponent<LayoutElement>().ignoreLayout=true;
            var template=Box(root,"Template",Paper);template.anchorMin=new Vector2(0,0);template.anchorMax=new Vector2(1,0);template.pivot=new Vector2(.5f,1);template.sizeDelta=new Vector2(0,200);
            var scroll=template.gameObject.AddComponent<SmoothUiScroll>();scroll.horizontal=false;scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=36;scroll.decelerationRate=.08f;
            var viewport=Box(template,"Viewport",Paper);Stretch(viewport,0,0,16,0);viewport.gameObject.AddComponent<RectMask2D>();scroll.viewport=viewport;
            var content=Box(viewport,"Content",Paper);content.anchorMin=new Vector2(0,1);content.anchorMax=new Vector2(1,1);content.pivot=new Vector2(.5f,1);content.sizeDelta=new Vector2(0,38);
            var item=Box(content,"Item",Paper);item.anchorMin=new Vector2(0,.5f);item.anchorMax=new Vector2(1,.5f);item.sizeDelta=new Vector2(0,38);var toggle=item.gameObject.AddComponent<Toggle>();toggle.targetGraphic=item.GetComponent<Image>();var check=Box(item,"Check",Accent);check.anchorMin=new Vector2(0,.5f);check.anchorMax=check.anchorMin;check.sizeDelta=new Vector2(3,24);check.anchoredPosition=new Vector2(3,0);toggle.graphic=check.GetComponent<Image>();
            var itemIcon=Icon(item,UiIcon.Check,22);var ir=(RectTransform)itemIcon.transform;ir.anchorMin=ir.anchorMax=ir.pivot=new Vector2(0,.5f);ir.anchoredPosition=new Vector2(10,0);ir.sizeDelta=Vector2.one*22;itemIcon.GetComponent<LayoutElement>().ignoreLayout=true;
            var itemText=Label(item,"",15);Stretch(itemText.rectTransform,38,3,6,3);itemText.enableWordWrapping=false;itemText.overflowMode=TextOverflowModes.Ellipsis;dropdown.itemText=itemText;dropdown.itemImage=itemIcon;dropdown.template=template;scroll.content=content;AddScrollbar(template,scroll);
            dropdown.ClearOptions();foreach(var option in options)dropdown.options.Add(new TMP_Dropdown.OptionData(option,IconLibrary.Get(Resolve(option))));dropdown.value=value;dropdown.RefreshShownValue();template.gameObject.SetActive(false);
            bool menu=MenuControl(parent);
            var layout=root.gameObject.AddComponent<LayoutElement>();layout.preferredHeight=layout.minHeight=menu?44:42;layout.minWidth=0;layout.flexibleWidth=1;
            if(menu)
            {
                root.gameObject.AddComponent<MenuFocusOutline>();
                toggle.gameObject.AddComponent<MenuFocusOutline>();
                toggle.gameObject.AddComponent<ScrollFocus>();
                scroll.inertia=UiTheme.MotionMode==0&&!UiTheme.SystemReduced;
                item.sizeDelta=new Vector2(0,44);
                dropdown.alphaFadeSpeed=UiTheme.Duration(.11f);
            }
            dropdown.onValueChanged.AddListener(v=>{if(!menu||dropdown.IsActive()&&dropdown.IsInteractable()&&MenuInputAllowed?.Invoke()!=false)InvokeAction(()=>changed(v));});return dropdown;
        }
        private void InvokeAction(Action action)
        {
            if(UserAction==null)action?.Invoke();else UserAction(action);
        }
        public RectTransform Column(Transform parent,int gap=8,int padding=16)
        {
            var rect=new GameObject("Column",typeof(RectTransform),typeof(VerticalLayoutGroup),typeof(ContentSizeFitter)).GetComponent<RectTransform>();rect.SetParent(parent,false);var group=rect.GetComponent<VerticalLayoutGroup>();group.spacing=gap;group.padding=new RectOffset(padding,padding,padding,padding);group.childControlWidth=group.childControlHeight=true;group.childForceExpandHeight=false;rect.GetComponent<ContentSizeFitter>().verticalFit=ContentSizeFitter.FitMode.PreferredSize;rect.anchorMin=new Vector2(0,1);rect.anchorMax=new Vector2(1,1);rect.pivot=new Vector2(.5f,1);rect.sizeDelta=Vector2.zero;return rect;
        }
        public RectTransform Row(Transform parent)
        {var rect=new GameObject("Row",typeof(RectTransform),typeof(HorizontalLayoutGroup),typeof(LayoutElement)).GetComponent<RectTransform>();rect.SetParent(parent,false);var group=rect.GetComponent<HorizontalLayoutGroup>();group.spacing=8;group.childControlWidth=group.childControlHeight=true;group.childForceExpandWidth=false;group.childForceExpandHeight=false;group.childAlignment=TextAnchor.MiddleLeft;rect.GetComponent<LayoutElement>().minHeight=36;return rect;}
        private void AddScrollbar(RectTransform parent,SmoothUiScroll scroll)
        {
            if(MenuControl(parent))
            {
                var hit=Box(parent,"Scrollbar",Color.clear);
                hit.anchorMin=Vector2.right;hit.anchorMax=Vector2.one;
                hit.offsetMin=new Vector2(-20,4);hit.offsetMax=new Vector2(0,-4);
                var h=Box(hit,"Thumb",Color.clear);Stretch(h);
                var grip=Box(h,"Grip",Muted);Stretch(grip,6,0,6,0);
                var control=hit.gameObject.AddComponent<Scrollbar>();control.direction=Scrollbar.Direction.BottomToTop;
                control.handleRect=h;control.targetGraphic=grip.GetComponent<Image>();
                var navigation=control.navigation;navigation.mode=Navigation.Mode.None;control.navigation=navigation;
                scroll.verticalScrollbar=control;scroll.verticalScrollbarVisibility=ScrollRect.ScrollbarVisibility.AutoHide;
                return;
            }
            var rect=Box(parent,"Scrollbar",new Color(.2f,.3f,.35f,.25f));rect.anchorMin=new Vector2(1,0);rect.anchorMax=Vector2.one;rect.pivot=new Vector2(1,.5f);rect.offsetMin=new Vector2(-7,4);rect.offsetMax=new Vector2(-2,-4);var bar=rect.gameObject.AddComponent<Scrollbar>();bar.direction=Scrollbar.Direction.BottomToTop;bar.size=.3f;var handle=Box(rect,"Handle",Muted);Stretch(handle);bar.handleRect=handle;bar.targetGraphic=handle.GetComponent<Image>();scroll.verticalScrollbar=bar;scroll.verticalScrollbarVisibility=ScrollRect.ScrollbarVisibility.AutoHide;var hover=rect.gameObject.AddComponent<UiScrollHandle>();hover.Scroll=scroll;
        }
        public RectTransform Scroll(Transform parent)
        {
            var rect=new GameObject("Scroll",typeof(RectTransform),typeof(SmoothUiScroll)).GetComponent<RectTransform>();rect.SetParent(parent,false);Stretch(rect);var viewport=Box(rect,"Viewport",Paper);Stretch(viewport,0,0,MenuControl(parent)?20:16,0);viewport.gameObject.AddComponent<RectMask2D>();var column=Column(viewport);var scroll=rect.GetComponent<SmoothUiScroll>();scroll.viewport=viewport;scroll.content=column;scroll.horizontal=false;scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=48;scroll.decelerationRate=.08f;AddScrollbar(rect,scroll);return column;
        }
        public static void Stretch(RectTransform rect,float left=0,float top=0,float right=0,float bottom=0){rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=new Vector2(left,bottom);rect.offsetMax=new Vector2(-right,-top);}
    }
}
