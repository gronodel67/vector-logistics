using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using VectorLogistics.Core;
namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
        private readonly GameHost host;private readonly UiFactory ui;private readonly Canvas canvas;private readonly CanvasScaler scaler;
        private readonly RectTransform layoutRoot;
        private RectTransform hud,nav,drawer,drawerScroll,toastBox,closingDrawer;private TMP_Text toast,details;private float toastUntil;private string page="";
        private readonly Queue<string> notifications=new Queue<string>();private readonly Dictionary<int,Button> speedButtons=new Dictionary<int,Button>();private readonly Dictionary<string,Button> navigation=new Dictionary<string,Button>();
        private long inspectedEntity;
        private TMP_Text calendarLabel,placementText;private Image calendarIcon;private UiTip calendarTip;
        private Vector2 layoutSize;
        private bool compactLayout;
        private int actionButtonSize;
        private RectTransform placementBox;private long calendarMinute=long.MinValue;private int calendarPeriod=-1;
        private RectTransform touchPlacement;
        private Button touchRotate;
        public void PlacementHint(string message){if(placementBox==null)return;placementBox.gameObject.SetActive(!string.IsNullOrEmpty(message));if(message!=null&&placementText.text!=message)placementText.text=message;}
        private void UpdateCalendar()
        {
            if(calendarLabel==null||host.Calendar==null||host.Simulation==null)return;
            var date=host.Calendar.At(host.Simulation.CurrentTick);long minute=date.ToUnixTimeSeconds()/60;
            if(minute!=calendarMinute){calendarLabel.text=L.Calendar(date);calendarMinute=minute;}
            int period=date.Hour<5||date.Hour>=19?0:date.Hour<7?1:date.Hour<17?2:3;
            if(period!=calendarPeriod){calendarPeriod=period;calendarIcon.sprite=IconLibrary.Get(period==0?UiIcon.Moon:UiIcon.Sun);calendarIcon.color=period==0?UiTheme.Muted:UiTheme.Accent;calendarTip.Text=L.Text(new[]{"calendar.night","calendar.dawn","calendar.day","calendar.dusk"}[period])+" \u00B7 "+L.Text("calendar.tip");}
        }
        private readonly TMP_Text[] metrics=new TMP_Text[5];private Image steelProgress,toastIcon;private UiTooltip tooltip;private float hudBottom=92;
        public string Page {get{return page;}}
        public Canvas Canvas {get{return canvas;}}
        public RectTransform CurrentPanel {get{return drawer;}}
        public void ClearNotifications(){notifications.Clear();toastUntil=0;toastBox.gameObject.SetActive(false);}
        private readonly List<RaycastResult> pointerHits=new List<RaycastResult>();
        public bool IsPointerOver(Vector2 point){if(EventSystem.current==null)return false;pointerHits.Clear();canvas.GetComponent<GraphicRaycaster>().Raycast(new PointerEventData(EventSystem.current){position=point},pointerHits);return pointerHits.Count>0;}
        private LocalizationCatalog L {get{return host.L;}}
        public GameUi(GameHost host)
        {
            this.host=host;IconLibrary.Configure(host.Content.ActionIcons);ui=new UiFactory(host.Content.Font){Catalog=host.L,UserAction=host.Audio.Gesture,MenuInputAllowed=()=>!MenuInputConsumed};
            var root=new GameObject("M0 UI",typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));canvas=root.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1280,720);scaler.matchWidthOrHeight=1;
            layoutRoot=(RectTransform)root.transform;
            if(Application.isMobilePlatform)
            {
                layoutRoot=new GameObject("Safe area",typeof(RectTransform)).GetComponent<RectTransform>();
                layoutRoot.SetParent(root.transform,false);
                UiFactory.Stretch(layoutRoot);
                UpdateSafeArea();
            }
            tooltip=root.AddComponent<UiTooltip>();tooltip.Initialize(ui,layoutRoot);ui.Tooltips=tooltip;
            toastBox=ui.Box(layoutRoot,"Notifications",UiFactory.Ink);toastBox.anchorMin=toastBox.anchorMax=toastBox.pivot=Vector2.one;toastBox.anchoredPosition=new Vector2(-16,-96);toastBox.sizeDelta=new Vector2(310,0);
            var group=toastBox.gameObject.AddComponent<VerticalLayoutGroup>();group.padding=new RectOffset(12,12,12,12);group.childControlWidth=group.childControlHeight=true;group.childForceExpandHeight=false;toastBox.gameObject.AddComponent<ContentSizeFitter>().verticalFit=ContentSizeFitter.FitMode.PreferredSize;
            var row=ui.Row(toastBox);toastIcon=ui.Icon(row,UiIcon.Info,24,UiTheme.Accent);toast=ui.Label(row,"",15);toast.GetComponent<LayoutElement>().flexibleWidth=1;surveyToast=ui.Button(toastBox,L.Text("industry.showDeposit"),OpenSurveyNotice,icon:UiIcon.Center);surveyToast.gameObject.SetActive(false);toastBox.gameObject.SetActive(false);BuildLoadingOverlay();Rebuild();
        }
        public void ApplyScale(int percent){var next=new Vector2(1280,720)/(percent/100f);if(scaler.referenceResolution==next)return;scaler.referenceResolution=next;Rebuild();ReloadPage();}
        private TMP_Text Metric(Transform parent,UiIcon icon,string caption)
        {
            var card=ui.Box(parent,"Metric "+icon,UiTheme.Raised);var layout=card.gameObject.AddComponent<LayoutElement>();layout.flexibleWidth=1;layout.minWidth=0;
            var group=card.gameObject.AddComponent<HorizontalLayoutGroup>();group.padding=new RectOffset(8,8,4,4);group.spacing=6;group.childControlWidth=group.childControlHeight=true;group.childForceExpandHeight=false;group.childForceExpandWidth=false;group.childAlignment=TextAnchor.MiddleLeft;
            ui.Icon(card,icon,24,UiTheme.Accent);var col=ui.Column(card,0,0);col.gameObject.AddComponent<LayoutElement>().flexibleWidth=1;
            var title=ui.Label(col,caption,12,UiFactory.Muted);title.enableWordWrapping=false;title.enableAutoSizing=true;title.fontSizeMin=8f;title.fontSizeMax=12;title.overflowMode=TextOverflowModes.Ellipsis;var value=ui.Heading(col,"",18);value.enableWordWrapping=false;value.enableAutoSizing=true;value.fontSizeMin=11;value.fontSizeMax=18;ui.Tip(card,caption);return value;
        }
        public void Rebuild()
        {
            ui.Catalog=L;tooltip.Hide();
            if(hud!=null){hud.gameObject.SetActive(false);UnityEngine.Object.Destroy(hud.gameObject);}
            if(nav!=null){nav.gameObject.SetActive(false);UnityEngine.Object.Destroy(nav.gameObject);}
            speedButtons.Clear();navigation.Clear();
            Canvas.ForceUpdateCanvases();layoutSize=layoutRoot.rect.size;bool compact=compactLayout=layoutSize.x<1180;calendarMinute=long.MinValue;calendarPeriod=-1;hudBottom=compact?156:92;hud=ui.Box(layoutRoot,"HUD",UiFactory.Paper);hud.anchorMin=new Vector2(0,1);hud.anchorMax=new Vector2(1,1);hud.pivot=new Vector2(.5f,1);hud.offsetMin=new Vector2(12,compact?-144:-80);hud.offsetMax=new Vector2(-12,-12);
            var row=ui.Row(hud);UiFactory.Stretch(row,8,6,8,compact?64:6);metrics[0]=Metric(row,UiIcon.Cash,L.Text("ui.cash"));metrics[1]=Metric(row,UiIcon.Profit,L.Text("ui.profit"));metrics[2]=Metric(row,host.State?.Industry==null?UiIcon.Steel:IconLibrary.ForKey(DeliveryKey(host.State)),L.Text(host.State?.Industry==null?"ui.steel":DeliveryKey(host.State)));metrics[3]=Metric(row,UiIcon.Deadline,L.Text("ui.deadline"));metrics[4]=host.State?.Town==null?null:Metric(row,UiIcon.Bunkhouse,L.Text("town.residents"));
            var steelCard=(RectTransform)metrics[2].transform.parent;steelProgress=ui.Progress(steelCard,0);steelProgress.transform.parent.GetComponent<LayoutElement>().preferredHeight=4;
            var speedRow=row;if(compact){speedRow=ui.Row(hud);speedRow.anchorMin=Vector2.zero;speedRow.anchorMax=new Vector2(1,0);speedRow.pivot=new Vector2(.5f,0);speedRow.offsetMin=new Vector2(8,6);speedRow.offsetMax=new Vector2(-8,58);}
            foreach(int speed in new[]{0,1,2,4}){int value=speed;speedButtons[speed]=ui.IconButton(speedRow,speed==0?UiIcon.Pause:speed==1?UiIcon.Play:speed==2?UiIcon.Fast2:UiIcon.Fast4,speed==0?L.Text("ui.pauseTip",host.BindingLabel("Pause")):L.Text("speed.x",speed),()=>host.SetSpeed(value),true,36);}
            var calendarCard=ui.Row(speedRow);calendarCard.name="Game calendar";calendarCard.gameObject.AddComponent<Image>().color=Color.clear;var calLayout=calendarCard.GetComponent<LayoutElement>();calLayout.minWidth=compact?160:190;calLayout.preferredWidth=compact?200:215;calLayout.flexibleWidth=compact?1:0;
            calendarIcon=ui.Icon(calendarCard,UiIcon.Sun,24,UiTheme.Accent);var clockColumn=ui.Column(calendarCard,0,0);clockColumn.gameObject.AddComponent<LayoutElement>().flexibleWidth=1;
            var clockTitle=ui.Label(clockColumn,L.Text("calendar.title"),11,UiTheme.Muted);clockTitle.enableWordWrapping=false;clockTitle.enableAutoSizing=true;clockTitle.fontSizeMin=9;clockTitle.fontSizeMax=11;clockTitle.overflowMode=TextOverflowModes.Ellipsis;
            calendarLabel=ui.Label(clockColumn,"",15);calendarLabel.name="Calendar value";calendarLabel.enableWordWrapping=false;calendarLabel.enableAutoSizing=true;calendarLabel.fontSizeMin=10;calendarLabel.fontSizeMax=15;calendarLabel.overflowMode=TextOverflowModes.Ellipsis;
            ui.Tip(calendarCard,L.Text("calendar.tip"));calendarTip=calendarCard.GetComponent<UiTip>();
            ui.IconButton(speedRow,UiIcon.Help,L.Text("ui.help"),()=>Show("help"),true,34);
            nav=ui.Box(layoutRoot,"Actions",UiFactory.Paper);nav.anchorMin=nav.anchorMax=new Vector2(.5f,0);nav.pivot=new Vector2(.5f,0);nav.anchoredPosition=new Vector2(0,12);int actionCount=ActionCount;int actionSize=actionButtonSize=ActionSize(layoutSize.x);nav.sizeDelta=new Vector2(actionCount*actionSize+(actionCount+1)*8,64);var actions=ui.Row(nav);UiFactory.Stretch(actions,8,8,8,8);
            string[] names={"build","route","market","hire","contract","ledger","save","settings","menu","survey","events"};for(int i=0;i<actionCount;i++){string action=names[i];navigation[action]=ui.IconButton(actions,i==10?UiIcon.Breakdown:i==9?UiIcon.Center:(UiIcon)i,L.Text("nav."+action),()=>Show(action),true,actionSize);}
            toastBox.anchoredPosition=new Vector2(-16,-hudBottom);
            if(placementBox!=null)UnityEngine.Object.Destroy(placementBox.gameObject);
            placementBox=ui.Box(layoutRoot,"Placement hint",UiTheme.Background);placementBox.anchorMin=placementBox.anchorMax=new Vector2(.5f,0);placementBox.pivot=new Vector2(.5f,0);placementBox.anchoredPosition=new Vector2(0,88);placementBox.sizeDelta=new Vector2(Mathf.Min(500,layoutRoot.rect.width-32),92);
            placementText=ui.Label(placementBox,"",14);UiFactory.Stretch(placementText.rectTransform,12,8,12,8);placementBox.gameObject.SetActive(false);
            if (Application.isMobilePlatform) BuildTouchPlacement();
            bool inGame=host.Simulation!=null&&host.ActiveBenchmark==null;
            hud.gameObject.SetActive(inGame);nav.gameObject.SetActive(inGame);
            if(hudModal)SetHudModal(true);
            SyncLoadingUi();
            Refresh();
        }
        private void BuildTouchPlacement()
        {
            if (touchPlacement != null) UnityEngine.Object.Destroy(touchPlacement.gameObject);
            touchPlacement = ui.Box(layoutRoot, "Touch placement", UiTheme.Background);
            touchPlacement.anchorMin = touchPlacement.anchorMax = new Vector2(.5f, 0);
            touchPlacement.pivot = new Vector2(.5f, 0);
            touchPlacement.anchoredPosition = new Vector2(0, 84);
            touchPlacement.sizeDelta = new Vector2(278, 54);
            var row = ui.Row(touchPlacement);
            UiFactory.Stretch(row, 6, 4, 6, 4);
            touchRotate = ui.Button(row, L.Text("build.touchRotate"), host.RotateTouchPlacement, icon: UiIcon.Undo);
            ui.Button(row, L.Text("action.cancel"), host.CancelTouchPlacement, icon: UiIcon.Close);
            touchPlacement.gameObject.SetActive(false);
            placementBox.anchoredPosition = new Vector2(0, 146);
        }
        private int ActionCount=>host.State?.Events!=null?11:host.State?.Industry==null?9:10;
        private int ActionSize(float width)=>Mathf.Clamp(Mathf.FloorToInt((width-36-8*(ActionCount+1))/ActionCount),32,48);

        private void UpdateSafeArea()
        {
            if(!Application.isMobilePlatform)return;
            var safe=Screen.safeArea;
            var viewport=new Rect(0,0,Screen.width,Screen.height);
            if(safe.width<=0||safe.height<=0||viewport.width<=0||viewport.height<=0)return;
            var minimum=Rect.PointToNormalized(viewport,safe.min);
            var maximum=Rect.PointToNormalized(viewport,safe.max);
            if(layoutRoot.anchorMin==minimum&&layoutRoot.anchorMax==maximum)return;
            layoutRoot.anchorMin=minimum;
            layoutRoot.anchorMax=maximum;
        }

        private void UpdateWindowLayout()
        {
            UpdateSafeArea();
            var size=layoutRoot.rect.size;
            if(size==layoutSize)return;
            if(page=="benchmarkResults")
            {
                layoutSize=size;
                if(benchmarkCompact!=(size.x<760))ReloadPage();
                else SizeBenchmarkReport(size);
                return;
            }
            if(page=="benchmarkRun"){layoutSize=size;return;}
            bool menuReflow=MenuOwnsInput&&((layoutSize.x<880)!=(size.x<880)||(layoutSize.x<600)!=(size.x<600)||(layoutSize.x<920)!=(size.x<920));
            if(host.Simulation!=null&&(compactLayout!=(size.x<1180)||actionButtonSize!=ActionSize(size.x)))Rebuild();
            else layoutSize=size;
            if(drawer!=null&&MenuOwnsInput)
            {
                if(menuReflow)ReloadPage();
                else SizeMenuPanel();
                return;
            }
            if(drawer!=null&&drawer.GetComponent<UiPanelMotion>()!=null)SizeDrawer(false);
        }
        private static void Active(Button button,bool selected)
        {
            var colour=selected?UiTheme.Accent:UiTheme.Raised;if(button.image.color==colour)return;button.image.color=colour;foreach(var image in button.GetComponentsInChildren<Image>())if(image!=button.image)image.color=selected?UiTheme.Background:UiTheme.Text;
        }
        public void Refresh()
        {
            Tick();if(host.State==null||host.ActiveBenchmark!=null)return;var s=host.State;var c=host.Config;
            RefreshTown();RefreshFreightPanel();UpdateInspectorStocks();UpdateOrderCards();UpdateContractCards();RefreshIndustryPanels();RefreshEvents();if(ledgerCash!=null){ledgerCash.text=L.Money(host.State.Cash);ledgerProfit.text=L.Money(host.State.Cash-host.State.Advance);}if(inspectorBar!=null){var inspected=host.State.Buildings.FirstOrDefault(x=>x.Id==host.Selection);if(inspected!=null)inspectorBar.rectTransform.anchorMax=new Vector2(Mathf.Clamp01((float)inspected.Work/Math.Max(1,host.Config.Definition(inspected.Kind).Work)),1);}
            metrics[0].text=L.Money(s.Cash);metrics[1].text=L.Money(s.Cash-s.Advance);metrics[1].color=s.Cash-s.Advance<0?UiTheme.Coral:UiTheme.Text;metrics[2].text=L.Text("ui.goal",s.Delivered,IndustryRules.DeliveryTarget(c,s));metrics[3].text=L.Text("ui.goal",Math.Max(0,c.DeadlineTicks-s.Tick)/600,Math.Max(1,c.DeadlineTicks/600));steelProgress.rectTransform.anchorMax=new Vector2(Mathf.Clamp01((float)s.Delivered/Math.Max(1,IndustryRules.DeliveryTarget(c,s))),1);
            if(metrics[4]!=null&&s.Town!=null)metrics[4].text=L.Text("town.hud",TownPopulation.Permanent(s),c.Town.TargetResidents,s.Workers.Count(w=>w.Employed));
            foreach(var pair in speedButtons)Active(pair.Value,host.Clock.Speed==pair.Key);foreach(var pair in navigation)Active(pair.Value,pair.Key==page);
            if(details!=null){if(page=="inspector")details.text=InspectorText();if(page=="ledger")details.text=LedgerText();if(page=="contract"||page=="outcome")details.text=ContractText(page=="outcome");if(page=="orders")details.text=OrderText();}
        }
        public void Tick()
        {
            UpdateWindowLayout();
            if(host.ActiveBenchmark!=null)return;
            UpdateKeyboardAvailability();
            UpdateDisplayConfirmation();UpdateGraphicsDialog();UpdateTutorial();SyncLoadingUi();
            UpdateCalendar();if(!host.BuildTool.HasValue && !host.FreightTool.HasValue)PlacementHint(null);
            if (touchPlacement != null)
            {
                touchPlacement.gameObject.SetActive(!host.ModalInputLocked && !hudModal && host.Simulation?.Result == Core.Outcome.Running &&
                    (host.BuildTool.HasValue || host.FreightTool.HasValue));
                touchRotate.gameObject.SetActive(host.BuildTool.HasValue && host.BuildTool != BuildingKind.Road);
            }
            if(toastUntil>0)
            {
                float remaining=toastUntil-Time.unscaledTime;
                if(remaining<=0){toastUntil=0;toastBox.gameObject.SetActive(false);if(notifications.Count>0)DisplayToast(notifications.Dequeue());}
                else
                {
                    float t=Mathf.Clamp01((4-remaining)/.24f);
                    float scale=UiTheme.MotionMode==0&&!UiTheme.SystemReduced&&t<1?1+.035f*Mathf.Sin(t*Mathf.PI):1;
                    toast.rectTransform.localScale=Vector3.one*scale;
                }
            }
        }
        private void DisplayToast(string message){toast.text=message;surveyToast.gameObject.SetActive(surveyNotice!=0&&message==L.Text("industry.surveyComplete"));if(surveyToast.gameObject.activeSelf)surveyToast.GetComponentInChildren<TMP_Text>().text=L.Text("industry.showDeposit");string key=L.KeyFor(message);toastIcon.sprite=IconLibrary.Get(key.StartsWith("reason.",StringComparison.Ordinal)?IconLibrary.ForKey(key):UiIcon.Info);toastIcon.color=key.StartsWith("reason.",StringComparison.Ordinal)?UiTheme.Coral:UiTheme.Accent;toastUntil=Time.unscaledTime+4;toastBox.gameObject.SetActive(true);toastBox.SetAsLastSibling();SyncModalLayerOrder();}
        public void Toast(string message){if(toastUntil>Time.unscaledTime){if(toast.text==message)return;if(notifications.Count<3&&!notifications.Contains(message))notifications.Enqueue(message);return;}DisplayToast(message);}
        private void RemoveDrawer(bool animateDismissal=false)
        {
            StopContentOperation();ResetEventsPanel();marketQuoteRefresh=null;marketSalesRefresh=null;surveyRefresh=null;
            CancelBindingCapture();tooltip.Hide();inspectorStocks.Clear();inspectorInventory=0;
            RemoveMenuLayers();
            if(closingDrawer!=null)
            {
                closingDrawer.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(closingDrawer.gameObject);
                closingDrawer=null;
            }
            if(drawer!=null)
            {
                if(hudModal)SetHudModal(false);
                var menuMotion=drawer.GetComponent<MenuPanelMotion>();
                var motion=drawer.GetComponent<UiPanelMotion>();
                if(dismissMenuDialog&&menuMotion!=null&&UiTheme.Duration(.12f)>0)
                {
                    closingDrawer=drawer;
                    menuMotion.Close();
                }
                else if(animateDismissal&&motion!=null&&drawer.gameObject.activeInHierarchy&&UiTheme.Duration(UiTheme.Panel)>0)
                {
                    closingDrawer=drawer;
                    motion.Close();
                }
                else
                {
                    drawer.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(drawer.gameObject);
                }
            }
            dismissMenuDialog=false;
            drawer=null;details=null;
        }
        internal void EnterGameplaySession()
        {
            routeMapPreview=false;
            if(host.World!=null){host.World.PreviewRoute(null);host.World.SetSectorOverlay(false);}
            page="";
            RemoveDrawer(false);
            ResetMenuContext();
            Rebuild();
        }

        public void Close()
        {
            if(host.ModalOverlayLoading||host.GraphicsCancelling||UnlockGuardActive||host.LeavingUi)return;
            if(host.GraphicsChanging){host.CancelGraphics(true);return;}
            if(host.ActiveBenchmark!=null){host.ClosePlayerBenchmark();return;}
            if(CloseMenuDropdown())return;
            if(page=="displayConfirm"&&displayDeadline>0){CancelDisplayChange();return;}
            if(host.IoBusy&&(IsMenuDialog(page)||page=="save"))return;
            if(host.Simulation==null&&page=="menu")return;
            if((page=="cloudDelete"||page=="deleteAccount")&&accountBusy)return;
            if(page=="cloudConflict"){if(accountBusy)return;cloudConflict=null;}
            if(page=="overwriteSave")pendingSave=null;
            if(page=="replaceLoad")pendingLoad=null;
            if(host.Audio.InGesture&&page!="")host.Audio.Feedback(SfxId.ui_close,4);
            if(ReturnInMenu())return;
            routeMapPreview=false;
            if(host.World!=null){host.World.PreviewRoute(null);host.World.SetSectorOverlay(false);}
            page="";
            RemoveDrawer(host.Simulation!=null);
            SyncMenuShell();
            if(host.Simulation==null)Show("menu");
            else RestoreGameMenuFocus();
            Refresh();
        }
        private bool onlineWide; private RectTransform Panel(string title,bool wide=false)
        {
            if(IsMenuPage(page))return MenuPanel(title);
            RemoveDrawer();Canvas.ForceUpdateCanvases();drawer=ui.Box(layoutRoot,title,UiFactory.Paper);
            onlineWide=wide && IsOnlineContentPage;SizeDrawer(true);
            var header=ui.Row(drawer);header.anchorMin=new Vector2(0,1);header.anchorMax=Vector2.one;header.pivot=new Vector2(.5f,1);header.offsetMin=new Vector2(16,-62);header.offsetMax=new Vector2(-16,-8);
            ui.Icon(header,page=="menu"?UiIcon.Logo:ui.Resolve(title),30,page=="menu"?Color.white:UiTheme.Accent);var heading=ui.Heading(header,title,23);heading.GetComponent<LayoutElement>().flexibleWidth=1;heading.enableWordWrapping=false;heading.enableAutoSizing=true;heading.fontSizeMin=17;heading.fontSizeMax=23;heading.overflowMode=TextOverflowModes.Ellipsis;
            if((host.Simulation!=null||page!="menu")&&!(ExitConfirmationOpen&&host.IoBusy)&&page!="graphicsChange")
                ui.IconButton(header,UiIcon.Close,L.Text("action.close"),Close,true,34);
            var content=ui.Scroll(drawer);drawerScroll=content.GetComponentInParent<SmoothUiScroll>().GetComponent<RectTransform>();UiFactory.Stretch(drawerScroll,0,64,0,0);drawer.gameObject.AddComponent<UiPanelMotion>();return content;
        }
        private void SizeDrawer(bool initial)
        {
            float rootWidth=layoutRoot.rect.width;
            if(onlineWide)
            {
                drawer.anchorMin=new Vector2(.5f,0);drawer.anchorMax=new Vector2(.5f,1);
                drawer.pivot=new Vector2(.5f,.5f);
                float half=Mathf.Min(460,(rootWidth-32)/2);
                drawer.offsetMin=new Vector2(-half,host.Simulation==null?20:92);
                drawer.offsetMax=new Vector2(half,host.Simulation==null?-20:-hudBottom);
                return;
            }
            if(host.Simulation==null)
            {
                float width=Mathf.Min(rootWidth-56,Mathf.Clamp(rootWidth*.44f,270,420));
                if(initial)
                {
                    drawer.anchorMin=drawer.anchorMax=new Vector2(0,.5f);
                    drawer.pivot=new Vector2(0,.5f);
                    drawer.anchoredPosition=new Vector2(28,0);
                    drawer.sizeDelta=new Vector2(width,Mathf.Min(570,scaler.referenceResolution.y-48));
                }
                else drawer.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,width);
            }
            else
            {
                drawer.anchorMin=Vector2.zero;
                drawer.anchorMax=Vector2.up;
                drawer.offsetMin=new Vector2(12,88);
                drawer.offsetMax=new Vector2(12+Mathf.Min(rootWidth-24,Mathf.Clamp(rootWidth*.44f,260,360)),-hudBottom);
            }
        }
        private RectTransform Footer(float height=60)
        {
            drawerScroll.offsetMin=new Vector2(0,height);var footer=ui.Box(drawer,"Panel actions",UiFactory.Paper);footer.anchorMin=Vector2.zero;footer.anchorMax=new Vector2(1,0);footer.pivot=new Vector2(.5f,0);footer.sizeDelta=new Vector2(0,height);var row=ui.Row(footer);UiFactory.Stretch(row,16,8,16,8);return row;
        }
        public void Show(string name)=>Show(name,false);
        internal void ReloadPage()=>Show(page,true);

        private void Show(string name,bool rebuild)
        {
            if(string.IsNullOrEmpty(name)||host.LeavingUi)return;
            bool sameContent=name switch
            {
                "inspector"=>inspectedEntity==host.Selection,
                "outcome"=>host.State?.Outcome==shownOutcome&&host.State?.TerminalTick==shownOutcomeTick,
                _=>true
            };
            if(!rebuild&&drawer!=null&&page==name&&sameContent)
            {
                host.Audio.ClaimGesture();
                return;
            }
            if(host.ActiveBenchmark!=null&&name!="benchmarkRun"&&name!="benchmarkResults")return;
            if(host.IoBusy&&name!=page&&(page=="save"||ExitConfirmationOpen)&&name!="outcome")return;
            if(host.ModalInputLocked&&!(name=="graphicsChange"&&host.GraphicsChanging)&&!(name=="menu"&&host.Simulation==null&&(page==""||page=="menu"&&rebuild))&&name!="outcome")return;
            if(host.GraphicsChanging&&name!="graphicsChange")
            {
                if(name!="outcome")return;
                host.CancelGraphics(false);
            }
            string previous=page;
            if(displayDeadline>0&&name!="displayConfirm")
            {
                if(name!="outcome")return;
                RestoreDisplayPreview();
            }
            PrepareMenuNavigation(previous,name);
            if(name!="route"){routeMapPreview=false;if(host.World!=null)host.World.PreviewRoute(null);}host.World?.SetSectorOverlay(name=="survey");page=name;
            switch(name){case "menu":Menu();break;case "leave":case "quit":ConfirmLeave();break;case "new":NewGame();break;case "replaceContract":ConfirmNewContract();break;case "overwriteSave":case "replaceLoad":ConfirmSlotOperation();break;case "build":Build();break;case "route":if(host.State?.Freight!=null)FreightRoutes();else RouteEditor();break;case "freightEdit":EditFreightRoute();break;case "market":Market();break;case "survey":SurveyPanel();break;case "events":EventsPanel();break;case "hire":Hire();break;case "town":TownHousing();break;case "orders":Orders();break;case "inspector":inspectedEntity=host.Selection;if(!InspectDeposit()&&!InspectFreight())Inspector();break;case "ledger":Ledger();break;case "contract":Contract();break;case "save":SaveLoad();break;case "settings":Settings();break;case "settingsReset":ConfirmSettingsReset();break;case "credits":Credits();break;case "outcome":Outcome();break;case "about":About();break;case "help":HelpLibrary();break;case "controlsHelp":ControlHelp();break;case "assistant":AssistantPanel();break;case "profile":case "profileView":ProfilePanel();break;case "cloud":case "cloudHistory":CloudPanel();break;case "cloudConflict":CloudConflictPanel();break;case "cloudDelete":CloudDeletePanel();break;case "deleteAccount":DeleteAccountPanel();break;case "statistics":StatisticsPanel();break;case "statisticsImport":StatisticsImport();break;case "news":NewsLibrary();break;case "onlineArticle":MaterialDetail();break;case "onlineExternal":ConfirmExternalMaterial();break;case "tutorial":Tutorial();break;case "report":ReportPanel();break;case "displayConfirm":DisplayConfirmation();break;}
            switch(name){case "graphicsChange":GraphicsChangePanel();break;case "benchmarkSetup":BenchmarkSetup();break;case "benchmarkRun":BenchmarkRun();break;case "benchmarkResults":BenchmarkResults();break;}
            switch (name)
            {
                case "leaderboard": LeaderboardPanel(); break;
                case "rankedContracts": RankedContractsPanel(); break;
                case "rankedConsent": RankedConsentPanel(); break;
                case "rankedProfile": RankedProfilePanel(); break;
                case "rankedPlayerStatistics": RankedPlayerStatistics(); break;
            }
            if(host.Audio.InGesture&&previous!=name&&!returningInMenu&&name!="outcome")host.Audio.Feedback(SfxId.ui_open,3);
            SyncMenuShell();
            SyncLoadingUi();
            tooltip.Hide();
            if(MenuOwnsInput)RestoreMenuView();
            else if(drawer!=null&&!host.ModalOverlayLoading&&!host.GraphicsCancelling&&!UnlockGuardActive)
                drawer.GetComponentsInChildren<Selectable>().FirstOrDefault(Available)?.Select();
            Refresh();
        }
        public void HideForBenchmark(){canvas.gameObject.SetActive(false);}
    }
}
