using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
        private readonly Stack<MenuLocation> menuHistory = new Stack<MenuLocation>();
        private readonly Dictionary<string, MenuLocation> mainTabs = new Dictionary<string, MenuLocation>();
        private RectTransform menuHeader, menuUnderlay, menuShade;
        private Button menuFullscreen;
        private string headerLanguage, mainTab = "menu";
        private bool headerCompact, headerIconOnly, keepMenuUnderlay, returningInMenu, mainTabNavigation, dismissMenuDialog;
        private MenuLocation restoreMenuLocation, deferredMenuLocation;
        private GameObject deferredMenuFocus;
        private Selectable preferredMenuFocus;
        private RectTransform connectionBadge;
        private bool? menuConnection;
        private string renderedArticleKind, renderedArticleKey, renderedArticleAnchor;
        private int renderedSettingsTab;
        private int menuInputFrame = -1;

        private sealed class MenuLocation
        {
            public string Page, Focus, ArticleKind, ArticleKey, ArticleAnchor;
            public Vector2 Scroll;
            public int SettingsTab;
        }

        private static bool IsMenuDialog(string name) => name is "leave" or "quit" or "replaceContract"
            or "overwriteSave" or "replaceLoad" or "settingsReset" or "displayConfirm" or "graphicsChange"
            or "onlineExternal" or "cloudConflict" or "cloudDelete" or "deleteAccount";

        private static bool IsMenuPage(string name) => IsMenuDialog(name) || name is "menu" or "new" or "save"
            or "settings" or "credits" or "about" or "help" or "controlsHelp" or "assistant" or "profile"
            or "cloud" or "cloudHistory" or "profileView" or "statistics" or "statisticsImport" or "news" or "onlineArticle" or "tutorial"
            or "report" or "benchmarkSetup" or "leaderboard" or "rankedContracts" or "rankedConsent" or "rankedProfile" or "rankedPlayerStatistics";

        private bool MainHeaderVisible => host.Simulation == null && IsMenuPage(page) && host.ActiveBenchmark == null;
        private bool PauseMenuOpen => host.Simulation != null && (page == "menu" || menuHistory.Any(x => x.Page == "menu"));
        internal bool HoldsGameForMenu => PauseMenuOpen || IsMenuDialog(page);
        internal bool MenuOwnsInput => IsMenuPage(page);
        private bool CompactMenu => layoutRoot.rect.width < 880;
        private bool CompactHeader => layoutRoot.rect.width < 920;
        private bool IconOnlyMenu => layoutRoot.rect.width < 600;
        private float MenuHeaderHeight => CompactHeader ? 104 : 64;

        private static bool Available(Selectable item) => item != null && item.IsActive() && item.IsInteractable()
            && item.navigation.mode != Navigation.Mode.None;

        internal Selectable[] MenuFocusOrder()
        {
            if (drawer == null || !MenuOwnsInput) return null;
            var popup = ExpandedMenuDropdown();
            if (popup != null)
                return popup.GetComponentsInChildren<Toggle>().Where(Available).Cast<Selectable>().ToArray();
            var controls = drawer.GetComponentsInChildren<Selectable>().Where(Available);
            if (menuHeader != null && menuHeader.gameObject.activeInHierarchy && !IsMenuDialog(page))
                controls = menuHeader.GetComponentsInChildren<Selectable>().Where(Available).Concat(controls);
            if(Available(menuFullscreen))controls=controls.Append(menuFullscreen);
            return controls.ToArray();
        }

        private TMP_Dropdown ExpandedMenuDropdown() => drawer == null ? null :
            drawer.GetComponentsInChildren<TMP_Dropdown>().FirstOrDefault(x => x.IsExpanded);

        internal bool CloseMenuDropdown()
        {
            var popup = ExpandedMenuDropdown();
            if (popup == null) return false;
            menuInputFrame = Time.frameCount;
            popup.Hide();
            popup.Select();
            return true;
        }

        internal bool MenuInputConsumed => menuInputFrame == Time.frameCount;
        internal void CloseMenuFromKeyboard()
        {
            Close();
            menuInputFrame=Time.frameCount;
        }

        private static string FocusAddress(Transform target, Transform root)
        {
            if (target == null || root == null || !target.IsChildOf(root)) return null;
            var parts = new Stack<string>();
            for (var item = target; item != root; item = item.parent)
            {
                string id = FocusKey(item);
                int occurrence = 0;
                for (int i = 0; i < item.GetSiblingIndex(); i++)
                    if (FocusKey(item.parent.GetChild(i)) == id) occurrence++;
                parts.Push(id.Length + ":" + id + ":" + occurrence);
            }
            return string.Join("/", parts);
        }

        private static string FocusKey(Transform item)=>item.GetComponent<ScrollFocus>()?.SemanticId??item.name;

        private string MenuFocusAddress(Transform target)
        {
            var address = FocusAddress(target, drawer);
            if (address != null) return "page/" + address;
            address = FocusAddress(target, menuHeader);
            if(address!=null)return "header/"+address;
            address=FocusAddress(target,nav);
            if(address!=null)return "nav/"+address;
            address=FocusAddress(target,hud);
            return address==null?null:"hud/"+address;
        }

        private MenuLocation CaptureMenuLocation(string route)
        {
            var scroll = drawerScroll != null ? drawerScroll.GetComponent<ScrollRect>() : null;
            var focus = EventSystem.current?.currentSelectedGameObject;
            var previous = deferredMenuLocation;
            bool waiting = previous != null && previous.Page == route && focus == deferredMenuFocus;
            return new MenuLocation {
                Page = route,
                Focus = waiting ? previous.Focus : MenuFocusAddress(focus != null ? focus.transform : null),
                Scroll = waiting ? previous.Scroll : scroll != null ? scroll.normalizedPosition : new Vector2(0, 1),
                ArticleKind = renderedArticleKind, ArticleKey = renderedArticleKey, ArticleAnchor = renderedArticleAnchor,
                SettingsTab = renderedSettingsTab
            };
        }

        private void PrepareMenuNavigation(string previous, string next)
        {
            preferredMenuFocus = null;
            dismissMenuDialog=previous!=next&&IsMenuDialog(previous)&&!IsMenuDialog(next);
            keepMenuUnderlay = previous != next && IsMenuDialog(next) && !IsMenuDialog(previous);
            if (returningInMenu || mainTabNavigation) return;
            if (next == previous)
            {
                if (pushArticleRoute && next == "onlineArticle")
                {
                    menuHistory.Push(CaptureMenuLocation(previous));
                    return;
                }
                if (IsMenuPage(next) && drawer != null)
                    restoreMenuLocation = CaptureMenuLocation(previous);
                return;
            }
            if (!IsMenuPage(next))
            {
                if(next!="benchmarkRun"&&next!="benchmarkResults")menuHistory.Clear();
                return;
            }
            if (next == "menu")
            {
                menuHistory.Clear();
                mainTab = "menu";
                if(host.Simulation!=null)menuHistory.Push(CaptureMenuLocation(""));
                return;
            }
            if (previous == "menu" && host.Simulation == null && (next is "help" or "profile" or "news" or "settings"))
                mainTab = next;
            menuHistory.Push(CaptureMenuLocation(previous));
        }

        private void OpenMainTab(string name, bool brand = false)
        {
            if (!MainHeaderVisible || IsMenuDialog(page) || host.ModalInputLocked || UnlockGuardActive) return;
            if (name == mainTab && (!brand || page == "menu"))
            {
                host.Audio.ClaimGesture();
                return;
            }
            var origin = page == mainTab ? CaptureMenuLocation(page) : menuHistory.FirstOrDefault(x => x.Page == mainTab);
            if (origin != null) mainTabs[mainTab] = origin;
            mainTab = name;
            menuHistory.Clear();
            if (name != "menu")
                menuHistory.Push(mainTabs.TryGetValue("menu", out var home) ? home : new MenuLocation { Page = "menu", Scroll = Vector2.up });
            mainTabs.TryGetValue(name, out restoreMenuLocation);
            if (restoreMenuLocation != null && name == "settings") settingsTab = restoreMenuLocation.SettingsTab;
            mainTabNavigation = true;
            try { Show(name, true); }
            finally { mainTabNavigation = false; }
        }

        private bool ReturnInMenu()
        {
            if (!MenuOwnsInput || menuHistory.Count == 0) return false;
            var target = menuHistory.Pop();
            if (string.IsNullOrEmpty(target.Page))
            {
                restoreMenuLocation=target;
                return false;
            }
            if (target.Page == "onlineArticle")
            {
                contentKind = target.ArticleKind;
                contentKey = target.ArticleKey;
                contentAnchor = target.ArticleAnchor;
            }
            if (target.Page == "settings") settingsTab = target.SettingsTab;
            if (target.Page == "menu") mainTab = "menu";
            restoreMenuLocation = target;
            returningInMenu = true;
            try { Show(target.Page, true); }
            finally { returningInMenu = false; }
            return true;
        }

        internal void RestoreGameMenuFocus()
        {
            string requested=restoreMenuLocation?.Focus;
            restoreMenuLocation=null;
            if(requested!=null)
            {
                var target=canvas.GetComponentsInChildren<Selectable>().FirstOrDefault(x=>Available(x)&&MenuFocusAddress(x.transform)==requested);
                if(target!=null){target.Select();return;}
            }
            RestoreValidFocus();
        }

        internal void ReturnFromGraphics()
        {
            if(page!="graphicsChange"||!ReturnInMenu())ShowSettingsTab(GraphicsTab);
        }

        internal void ReturnFromBenchmark()
        {
            if(menuHistory.Count!=0&&menuHistory.Peek().Page=="settings")
            {
                var target=menuHistory.Pop();
                restoreMenuLocation=target;
                settingsTab=target.SettingsTab;
                returningInMenu=true;
                try{Show("settings",true);}
                finally{returningInMenu=false;}
            }
            else Show("settings");
        }

        private void ResetMenuContext()
        {
            menuHistory.Clear();
            mainTabs.Clear();
            restoreMenuLocation = deferredMenuLocation = null;
            mainTab = "menu";
            offeredSeed = null;
            offeredDifficulty = Core.IndustryDifficulty.Normal;
            saveSelection = saveName = null;
            saveError = Core.Reason.None;
            helpQuery = helpCategory = newsQuery = newsCategory = newsCursor = null;
            friendQuery="";
            statisticsDays=statisticsOutcome=statisticsQuery="";
            statisticsFilters.Clear();
            newsPosition = 1;
            pendingSave = pendingLoad = null;
            assistantArticle = null;
            assistantTurns.Clear();
            SyncMenuShell();
        }

        private void SyncMenuShell()
        {
            SyncMenuFullscreen();
            if (!MainHeaderVisible)
            {
                if (menuHeader != null) menuHeader.gameObject.SetActive(false);
                return;
            }
            if (menuHeader == null || headerCompact != CompactHeader || headerIconOnly != IconOnlyMenu || headerLanguage != L.Language)
                BuildMenuHeader();
            menuHeader.gameObject.SetActive(true);
            SyncMenuHeaderInput();
            foreach (var tab in menuTabButtons)
                SetMenuAccent(tab.Value, tab.Key == mainTab);
        }

        private void SyncMenuHeaderInput()
        {
            if(menuFullscreen!=null)menuFullscreen.interactable=CanActInMenu;
            if(menuHeader==null)return;
            var group=menuHeader.GetComponent<CanvasGroup>();
            bool enabled=!IsMenuDialog(page)&&!host.ModalInputLocked&&!UnlockGuardActive&&!host.IoBusy;
            group.interactable=group.blocksRaycasts=enabled;
        }

        private void SyncMenuFullscreen()
        {
            bool show=Application.platform==RuntimePlatform.Android&&page=="menu"&&MainHeaderVisible;
            if(show&&menuFullscreen==null)
            {
                menuFullscreen=ui.IconButton(layoutRoot,UiIcon.Window,L.Text("display.restoreFullscreen"),
                    ()=>{if(CanActInMenu)StartupSplash.ApplyAndroidFullscreen();},size:52);
                menuFullscreen.name="menu.fullscreen";
                menuFullscreen.image.sprite=UiTheme.Circular;
                menuFullscreen.image.type=Image.Type.Simple;
                var button=(RectTransform)menuFullscreen.transform;
                button.anchorMin=button.anchorMax=button.pivot=Vector2.right;
                button.anchoredPosition=new Vector2(-14,14);
                button.sizeDelta=new Vector2(52,52);
            }
            if(menuFullscreen==null)return;
            menuFullscreen.gameObject.SetActive(show);
            menuFullscreen.GetComponent<UiTip>().Text=L.Text("display.restoreFullscreen");
        }

        private readonly Dictionary<string, Button> menuTabButtons = new Dictionary<string, Button>();

        private void BuildMenuHeader()
        {
            DisposeMenuLayer(ref menuHeader);
            headerLanguage = L.Language;
            headerCompact = CompactHeader;
            headerIconOnly = IconOnlyMenu;
            menuTabButtons.Clear();
            menuHeader = ui.Box(layoutRoot, "Main menu header", UiTheme.Background);
            menuHeader.gameObject.AddComponent<MenuPanelMotion>().Open(0);
            AnchorMenuHeader(menuHeader, 0, MenuHeaderHeight);
            var brandRow = ui.Row(menuHeader);
            AnchorMenuHeader(brandRow, headerCompact?0:8, 48, 24);
            var brand = ui.Button(brandRow, L.Text("brand.title"), () => OpenMainTab("menu", true), icon: UiIcon.Logo);
            brand.name = "menu.brand";
            brand.image.color=UiTheme.Background;
            FixWidth(brand, headerCompact ? 212 : 240);
            var tabRow = headerCompact ? ui.Row(menuHeader) : brandRow;
            if (headerCompact) AnchorMenuHeader(tabRow, 48, 48, 16);
            AddTab("menu", "menu.home", UiIcon.Menu);
            AddTab("profile", "online.profile", UiIcon.Worker);
            AddTab("help", "ui.help", UiIcon.Help);
            AddTab("news", "online.news", UiIcon.Ledger);
            if (RankedNavigation) AddTab("leaderboard", "leaderboard.title", UiIcon.Contract);
            if(!headerCompact)
            {
                var space=new GameObject("Header spacer",typeof(RectTransform),typeof(LayoutElement));
                space.transform.SetParent(tabRow,false);
                space.GetComponent<LayoutElement>().flexibleWidth=1;
            }
            AddTab("settings", "nav.settings", UiIcon.Settings);
            connectionBadge=ui.Row(brandRow);
            connectionBadge.GetComponent<LayoutElement>().minWidth=104;
            ShowConnection(menuConnection);
            void AddTab(string route, string key, UiIcon icon)
            {
                var button = ui.Button(tabRow, L.Text(key), () => OpenMainTab(route), icon: icon);
                FixWidth(button, headerCompact ? 82 : route=="settings"?52:120, headerCompact);
                if (headerIconOnly || !headerCompact&&route=="settings")
                    ui.CenterButtonIcon(button);
                menuTabButtons.Add(route, button);
            }
        }

        private void ShowConnection(bool? online)
        {
            if(menuConnection==online&&connectionBadge!=null&&connectionBadge.childCount!=0)return;
            menuConnection=online;
            if(connectionBadge==null)return;
            Clear(connectionBadge);
            connectionBadge.gameObject.SetActive(online.HasValue);
            if(!online.HasValue)return;
            ui.Icon(connectionBadge,online.Value?UiIcon.Check:UiIcon.Error,18,online.Value?UiTheme.Accent:UiTheme.Muted);
            var label=ui.Label(connectionBadge,L.Text(online.Value?"online.connected":"online.offlineShort"),14,UiTheme.Muted);
            label.GetComponent<LayoutElement>().flexibleWidth=1;
            label.enableWordWrapping=false;
        }

        private static void AnchorMenuHeader(RectTransform rect, float top, float height, float side = 0)
        {
            rect.anchorMin = Vector2.up;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(side, -top - height);
            rect.offsetMax = new Vector2(-side, -top);
        }

        private static void FixWidth(Button button, float width, bool flexible = false)
        {
            var layout = button.GetComponent<LayoutElement>();
            layout.minWidth = flexible ? 44 : width;
            layout.preferredWidth = width;
            layout.flexibleWidth = flexible ? 1 : 0;
        }

        private RectTransform MenuPanel(string title)
        {
            RemoveDrawer();
            SyncMenuShell();
            bool modal = IsMenuDialog(page);
            bool home = page == "menu";
            if (host.Simulation != null || modal)
            {
                menuShade = ui.Box(layoutRoot, "Menu backdrop", new Color(.035f, .075f, .105f, modal ? .69f : .45f));
                UiFactory.Stretch(menuShade);
            }
            drawer = ui.Box(layoutRoot, title, home ? UiTheme.Background : UiTheme.Surface);
            SizeMenuPanel();
            var motion = drawer.gameObject.AddComponent<MenuPanelMotion>();
            motion.Open(restoreMenuLocation == null ? home ? .22f : modal ? .18f : .16f : 0,
                home?8:modal?0:6,modal);
            if (host.Simulation != null || modal) SetHudModal(true);
            var heading = ui.Row(drawer);
            AnchorMenuHeader(heading, 8, 52, 16);
            if (!home && !modal)
            {
                var back = ui.IconButton(heading, UiIcon.Undo, L.Text("online.back"), Close, true, 44);
                back.name = "menu.back";
            }
            ui.Icon(heading, modal ? UiIcon.Info : ui.Resolve(title), 27, UiTheme.Accent);
            var label = ui.Heading(heading, title, modal ? 26 : 34);
            label.GetComponent<LayoutElement>().flexibleWidth = 1;
            label.enableAutoSizing = true;
            label.fontSizeMin = 20;
            label.fontSizeMax = modal ? 26 : 34;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
            if(modal&&!host.IoBusy&&page!="graphicsChange")
                ui.IconButton(heading,UiIcon.Close,L.Text("action.close"),Close,true,44);
            var content = ui.Scroll(drawer);
            var scroll = content.GetComponentInParent<SmoothUiScroll>();
            scroll.inertia = UiTheme.MotionMode == 0 && !UiTheme.SystemReduced;
            scroll.MenuScroll = true;
            drawerScroll = (RectTransform)scroll.transform;
            UiFactory.Stretch(drawerScroll, 0, 64, 0, 0);
            scroll.viewport.GetComponent<Image>().color = Color.clear;
            return content;
        }

        private RectTransform MenuTabStrip(Transform parent,bool fixedHeader=false)
        {
            var root = ui.Box(parent, "Settings tabs", UiTheme.Background);
            if(fixedHeader)
            {
                AnchorMenuHeader(root,64,68,16);
                root.SetSiblingIndex(drawerScroll.GetSiblingIndex());
                drawerScroll.offsetMax=new Vector2(drawerScroll.offsetMax.x,-140);
            }
            else root.gameObject.AddComponent<LayoutElement>().minHeight = 68;
            var view = ui.Box(root, "Tab viewport", Color.clear);
            UiFactory.Stretch(view, 8, 4, 8, 20);
            view.gameObject.AddComponent<RectMask2D>();
            var row = ui.Row(view);
            row.anchorMin = Vector2.zero;
            row.anchorMax = Vector2.up;
            row.pivot = new Vector2(0, .5f);
            row.offsetMin = row.offsetMax = Vector2.zero;
            row.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = root.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = view;
            scroll.content = row;
            scroll.vertical = false;
            scroll.inertia = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            var track = ui.Box(root, "Tab scrollbar", UiTheme.Raised);
            track.anchorMin = Vector2.zero;
            track.anchorMax = Vector2.right;
            track.offsetMin = new Vector2(8, 0);
            track.offsetMax = new Vector2(-8, 20);
            var grip = ui.Box(track, "Tab scrollbar handle", UiTheme.Muted);
            UiFactory.Stretch(grip, 0, 6, 0, 6);
            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.handleRect = grip;
            bar.targetGraphic = grip.GetComponent<Image>();
            var navigation = bar.navigation;
            navigation.mode = Navigation.Mode.None;
            bar.navigation = navigation;
            scroll.horizontalScrollbar = bar;
            scroll.horizontalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            return row;
        }

        private void SizeMenuPanel()
        {
            float width = layoutRoot.rect.width;
            float top = MainHeaderVisible ? MenuHeaderHeight : 0;
            if (page == "menu")
            {
                drawer.anchorMin = Vector2.zero;
                drawer.anchorMax = Vector2.up;
                float column = Mathf.Min(width - 24, Mathf.Clamp(width * .29f, 268, 352));
                float inset = host.Simulation == null ? 0 : 24;
                drawer.offsetMin = new Vector2(inset, inset);
                drawer.offsetMax = new Vector2(inset + column, -top - inset);
                return;
            }
            float limit = IsMenuDialog(page) ? (page == "cloudConflict" ? 800 : 560) :
                page is "onlineArticle" or "report" ? 880 : 1120;
            float half = Mathf.Min(limit, width - 32) / 2;
            drawer.anchorMin = new Vector2(.5f, 0);
            drawer.anchorMax = new Vector2(.5f, 1);
            drawer.offsetMin = new Vector2(-half, 16);
            drawer.offsetMax = new Vector2(half, -top - 16);
            if (IsMenuDialog(page))
            {
                float height = layoutRoot.rect.height - top - 32;
                float inset = Mathf.Max(0, (height - (page == "cloudConflict" ? 440 : 340)) / 2);
                drawer.offsetMin += Vector2.up * inset;
                drawer.offsetMax -= Vector2.up * inset;
            }
        }

        private void PreferMenuFocus(Selectable control) => preferredMenuFocus = control;

        private void RestoreMenuView()
        {
            if (drawer == null || !MenuOwnsInput) return;
            renderedSettingsTab = settingsTab;
            renderedArticleKind = contentKind;
            renderedArticleKey = contentKey;
            renderedArticleAnchor = contentAnchor;
            var location = restoreMenuLocation;
            deferredMenuLocation = null;
            if (host.ModalInputLocked || UnlockGuardActive) return;
            restoreMenuLocation = null;
            var controls = MenuFocusOrder();
            var target = location?.Focus == null ? null : controls.FirstOrDefault(x => MenuFocusAddress(x.transform) == location.Focus);
            var fallback = Available(preferredMenuFocus) ? preferredMenuFocus :
                drawer.GetComponentsInChildren<Selectable>().FirstOrDefault(Available);
            (target ?? fallback)?.Select();
            tooltip.Hide();
            if (location != null && drawerScroll != null)
            {
                RestoreMenuScroll(location.Scroll);
                if (IsOnlineContentPage)
                {
                    deferredMenuLocation = location;
                    deferredMenuFocus = EventSystem.current?.currentSelectedGameObject;
                }
            }
        }

        private void CompleteMenuContent(Transform source)
        {
            if (drawer == null || source == null || !source.IsChildOf(drawer) || deferredMenuLocation == null) return;
            var location = deferredMenuLocation;
            deferredMenuLocation = null;
            if (EventSystem.current?.currentSelectedGameObject != deferredMenuFocus) return;
            var scroll = drawerScroll.GetComponent<ScrollRect>();
            if (Mathf.Abs(scroll.verticalNormalizedPosition - location.Scroll.y) > .02f &&
                scroll.verticalNormalizedPosition < .98f) return;
            var target = MenuFocusOrder()?.FirstOrDefault(x => MenuFocusAddress(x.transform) == location.Focus);
            target?.Select();
            RestoreMenuScroll(location.Scroll);
        }

        private void RestoreMenuScroll(Vector2 position)
        {
            UnityEngine.Canvas.ForceUpdateCanvases();
            var scroll = drawerScroll.GetComponent<ScrollRect>();
            scroll.StopMovement();
            if (scroll is SmoothUiScroll smooth) smooth.StopWheel();
            scroll.normalizedPosition = position;
        }

        private static void DisposeMenuLayer(ref RectTransform layer)
        {
            if (layer == null) return;
            layer.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(layer.gameObject);
            layer = null;
        }

        private void RemoveMenuLayers()
        {
            DisposeMenuLayer(ref menuShade);
            if (!IsMenuDialog(page) || keepMenuUnderlay) DisposeMenuLayer(ref menuUnderlay);
            if (!keepMenuUnderlay || drawer == null) return;
            keepMenuUnderlay = false;
            menuUnderlay = drawer;
            var group = menuUnderlay.GetComponent<CanvasGroup>();
            if(group==null)group=menuUnderlay.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = group.interactable = false;
            drawer = null;
        }

        internal void DisposeMenuRequests()=>StopContentOperation();
    }

    [RequireComponent(typeof(CanvasGroup))]
    internal sealed class MenuPanelMotion : MonoBehaviour
    {
        private CanvasGroup visibility;
        private float started, length, initial = 1;
        private bool closing, dialog;
        private float height, exitScale;
        private RectTransform artwork;

        internal void Open(float seconds,float distance=0,bool modal=false)
        {
            visibility = GetComponent<CanvasGroup>();
            started = Time.unscaledTime;
            length = seconds;
            dialog=modal;
            height=distance;
            if(distance!=0||modal)
            {
                var hit=GetComponent<Image>();
                var visual=new GameObject("Menu panel artwork",typeof(RectTransform),typeof(Image));
                artwork=(RectTransform)visual.transform;
                artwork.SetParent(transform,false);
                UiFactory.Stretch(artwork);
                var image=visual.GetComponent<Image>();
                image.sprite=hit.sprite;
                image.type=hit.type;
                image.color=hit.color;
                image.raycastTarget=false;
                hit.color=Color.clear;
            }
            visibility.alpha = UiTheme.Duration(length) == 0 ? 1 : .15f;
            enabled = length > 0;
            ApplyArtwork(enabled?0:1);
        }

        internal void Close()
        {
            visibility = GetComponent<CanvasGroup>();
            visibility.blocksRaycasts = visibility.interactable = false;
            initial = visibility.alpha;
            started = Time.unscaledTime;
            length = .12f;
            exitScale=artwork==null?1:artwork.localScale.x;
            closing = true;
            enabled = true;
        }

        private void Update()
        {
            if (visibility == null) return;
            float duration = UiTheme.Duration(length);
            float t = duration == 0 ? 1 : Mathf.Clamp01((Time.unscaledTime - started) / duration);
            float eased=1-Mathf.Pow(1-t,3);
            visibility.alpha = closing ? initial * (1 - t) : .15f+.85f*eased;
            ApplyArtwork(eased);
            if (t < 1) return;
            if (closing) Destroy(gameObject);
            else enabled = false;
        }

        private void ApplyArtwork(float progress)
        {
            if(artwork==null)return;
            bool fullMotion=UiTheme.MotionMode==0&&!UiTheme.SystemReduced;
            if(!fullMotion)progress=1;
            artwork.anchoredPosition=Vector2.down*height*(1-progress);
            float factor=!dialog||!fullMotion?1:closing?Mathf.Lerp(exitScale,.98f,progress):Mathf.Lerp(.98f,1,progress);
            artwork.localScale=Vector3.one*factor;
        }
    }
}
