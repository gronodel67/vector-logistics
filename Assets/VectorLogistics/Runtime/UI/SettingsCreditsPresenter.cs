using System.Linq;
using UnityEngine;
using UnityEngine.UI;
namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
        private int settingsTab;
        private Vector2Int lastWindowSize;
        private TMPro.TMP_Text graphicsStatus,graphicsPercent;
        private Image graphicsProgress;
        private Button graphicsCancelButton;
        private int shownDialogPercent=-1;
        private UltraLoadStage shownDialogStage=(UltraLoadStage)(-1);
        private bool shownDialogPreview,shownDialogCancelling;
        private string BuildStatus=>host.Content.CheckedOn=="m6"?L.Text("release.status"):host.Content.CheckedOn;
        public const int SettingsTabCount=6;
        public const int ControlsTab=5;
        public const int GraphicsTab=3;
        public void ShowSettingsTab(int tab)
        {
            int next=Mathf.Clamp(tab,0,SettingsTabCount-1);
            bool changed=next!=settingsTab;
            settingsTab=next;
            Show("settings",changed);
        }
        private void Settings()
        {
            UpdateKeyboardAvailability(true);
            if(settingsTab<0||settingsTab>=SettingsTabCount||settingsTab==ControlsTab&&!KeyboardSettingsAvailable)
                settingsTab=2;
            var col=Panel(L.Text("nav.settings"));var settings=host.Settings;
            windowSize=null;
            var tabs=MenuTabStrip(drawer,true);
            var keys=new[]{"ui.screen","ui.audio","settings.interface","settings.graphics","settings.game","binding.title"};
            var icons=new[]{UiIcon.Window,UiIcon.Volume,UiIcon.Language,UiIcon.Build,UiIcon.Sun,UiIcon.Settings};
            ScrollFocus selectedTab=null;
            foreach(int index in new[]{2,0,GraphicsTab,1,4,ControlsTab})
            {
                if(index==ControlsTab&&!KeyboardSettingsAvailable)continue;
                int tab=index;
                var button=ui.Button(tabs,L.Text(keys[tab]),()=>ShowSettingsTab(tab),icon:icons[tab]);
                FixWidth(button,132);
                SetMenuAccent(button,tab==settingsTab);
                if(tab==settingsTab)selectedTab=button.GetComponent<ScrollFocus>();
            }
            var section=ui.Card(col,16);
            ui.Heading(section,L.Text(keys[settingsTab]),23);
            col=section;
            if(settingsTab==0)
            {
                if(Application.platform==RuntimePlatform.Android)
                {
                    ui.Label(col,L.Text("settings.nativeFullscreen"),16,UiTheme.Muted);
                    lastWindowSize=new Vector2Int(Screen.width,Screen.height);
                    windowSize=ui.Label(col,L.Text("display.windowSize",lastWindowSize.x,lastWindowSize.y),16);
                }
                else
                {
                ui.Label(col,L.Text("settings.windowMode"),16,UiTheme.Muted);
                ui.Dropdown(col,new[]{L.Text("settings.window"),L.Text("settings.fullscreen")},settings.Fullscreen?1:0,index=>PreviewDisplay(settings.Width,settings.Height,index==1)).name="display.mode";
                lastWindowSize=new Vector2Int(Screen.width,Screen.height);
                windowSize=ui.Label(col,L.Text("display.windowSize",lastWindowSize.x,lastWindowSize.y),16);
                if(settings.Fullscreen)
                {
                    ui.Label(col,L.Text("settings.resolution"),14,UiFactory.Muted);
                    var actual=Screen.resolutions.Select(resolution=>new Vector2Int(resolution.width,resolution.height)).Distinct().ToArray();
                    var current=new Vector2Int(settings.Width,settings.Height);
                    var choices=new[]{new Vector2Int(1280,720),new Vector2Int(1920,1080),new Vector2Int(2560,1440)}
                        .Where(size=>actual.Contains(size)||size==current).ToArray();
                    ui.Dropdown(col,choices.Select(size=>L.Text("settings.dimensions",size.x,size.y)).ToArray(),
                        System.Array.IndexOf(choices,current),index=>PreviewDisplay(choices[index].x,choices[index].y,true)).name="display.resolution";
                }
                else ui.Label(col,L.Text("display.windowResize"),14,UiFactory.Muted);
                }
                ui.Label(col,L.Text("display.vsync"),14,UiFactory.Muted);ui.Dropdown(col,new[]{L.Text("display.on"),L.Text("display.off")},settings.VSync?0:1,index=>{settings.VSync=index==0;host.ApplySettings();}).name="display.vsync";
                ui.Label(col,L.Text("display.frameLimit"),14,UiFactory.Muted);var limits=new[]{30,60,120,144,0};ui.Dropdown(col,limits.Select(value=>value==0?L.Text("display.unlimited"):L.Text("display.fps",value)).ToArray(),System.Array.IndexOf(limits,settings.FrameLimit),index=>{settings.FrameLimit=limits[index];host.ApplySettings();}).name="display.cap";ui.Label(col,L.Text("display.capHint"),14,UiFactory.Muted);
                ui.Button(col,L.Text("benchmark.title"),()=>Show("benchmarkSetup"),icon:UiIcon.Ledger);
            }
            else if(settingsTab==GraphicsTab)
            {
                var applied=ui.Label(col,L.Text("settings.graphicsApplied",L.GraphicsName(host.AppliedGraphicsPreset)),16,UiTheme.Muted);
                var presets=new[]{GraphicsPreset.Low,GraphicsPreset.Medium,GraphicsPreset.High};
                if(host.GraphicsUltraOffered)presets=presets.Append(GraphicsPreset.Ultra).ToArray();
                if(host.AppliedGraphicsPreset==GraphicsPreset.Ultra&&!presets.Contains(GraphicsPreset.Ultra))
                    presets=presets.Append(GraphicsPreset.Ultra).ToArray();
                TMPro.TMP_Dropdown quality=null;
                quality=ui.Dropdown(col,presets.Select(L.GraphicsName).ToArray(),(int)host.AppliedGraphicsPreset,index=>
                {
                    host.SelectGraphicsPreset(presets[index]);
                    if(quality!=null)quality.SetValueWithoutNotify((int)host.AppliedGraphicsPreset);
                    if(applied!=null)applied.text=L.Text("settings.graphicsApplied",L.GraphicsName(host.AppliedGraphicsPreset));
                });
                quality.name="graphics.preset";
                if(Application.isMobilePlatform&&presets.Contains(GraphicsPreset.Ultra))
                    ui.Label(col,L.Text("settings.ultraBattery"),15,UiTheme.OutcomeLoss);
                if(host.ActiveUltraPilot)ui.Label(col,L.Text("settings.ultraPilot"),14,UiFactory.Muted);
                ui.Button(col,L.Text("benchmark.title"),()=>Show("benchmarkSetup"),icon:UiIcon.Ledger);
            }
            else if(settingsTab==1)
                AudioSettings(col);
            else if(settingsTab==2)
            {
                var languages=new[]{LocalizationCatalog.SystemPreference,"ru","en"};
                ui.Label(col,L.Text("ui.language"),14,UiFactory.Muted);
                ui.Dropdown(col,new[]{L.Text("ui.systemLanguage"),L.Text("ui.ru"),L.Text("ui.en")},
                    System.Array.IndexOf(languages,settings.Language),index=>host.SetLanguage(languages[index])).name="interface.language";
                ui.Label(col,L.Text("settings.scale"),14,UiFactory.Muted);ui.Dropdown(col,new[]{"100%","125%","150%"},(settings.UiScale-100)/25,index=>{settings.UiScale=100+index*25;host.ApplySettings();}).name="interface.scale";
                ui.Label(col,L.Text("ui.animations"),14,UiFactory.Muted);ui.Dropdown(col,new[]{L.Text("ui.motionFull"),L.Text("ui.motionReduced"),L.Text("ui.motionOff")},settings.Animations,index=>{settings.Animations=index;settings.ReducedMotion=index>0;host.ApplySettings();ReloadPage();}).name="interface.motion";
                if(UiTheme.SystemReduced)ui.Label(col,L.Text("ui.systemMotion"),14,UiFactory.Muted);
                ui.Button(col,L.Text("ui.help"),()=>Show("help"),true,false,UiIcon.Help);
            }
            else if(settingsTab==4)
            {
                ui.Label(col,L.Text("weather.setting"),14,UiFactory.Muted);
                ui.Dropdown(col,new[]{L.Text("display.on"),L.Text("display.off")},settings.Weather?0:1,index=>{settings.Weather=index==0;host.ApplySettings();});
                ui.Label(col,L.Text("weather.hint"),14,UiFactory.Muted);
                var switches=new[]{L.Text("display.off"),L.Text("display.on")};
                ui.Label(col,L.Text("settings.minimizePause"),15);
                ui.Dropdown(col,switches,settings.PauseWhenMinimized?1:0,index=>{settings.PauseWhenMinimized=index==1;host.PersistSettings();});
                ui.Label(col,L.Text("settings.minimizeMusic"),15);
                ui.Dropdown(col,switches,settings.QuietMusicWhenMinimized?1:0,index=>{settings.QuietMusicWhenMinimized=index==1;host.PersistSettings();});
            }
            else if(settingsTab==ControlsTab)ControlSettings(col);
            var footer=Footer();
            ui.Button(footer,L.Text("ui.about"),()=>Show("about"),icon:UiIcon.Info);
            ui.Button(footer,L.Text("settings.resetAll"),()=>Show("settingsReset"),icon:UiIcon.Undo);
            selectedTab?.Reveal();
        }

        internal void ReloadGraphicsDialog()=>Show("graphicsChange",true);
        internal void RefreshGraphicsDialogNow()=>UpdateGraphicsDialog();

        private void GraphicsChangePanel()
        {
            var body=Panel(L.Text(host.GraphicsPreview?"settings.graphicsConfirm":"settings.graphicsLoading"));
            SetHudModal(true);
            shownDialogPercent=-1;
            shownDialogStage=(UltraLoadStage)(-1);
            shownDialogPreview=host.GraphicsPreview;
            shownDialogCancelling=host.GraphicsCancelling;
            graphicsPercent=null;
            graphicsProgress=null;
            if(host.GraphicsPreview)
            {
                graphicsStatus=ui.Label(body,"",17);
            }
            else
            {
                var card=ui.Card(body,14);
                var row=ui.Row(card);
                row.GetComponent<LayoutElement>().minHeight=26;
                graphicsStatus=ui.Label(row,"",16,UiTheme.Text);
                graphicsStatus.GetComponent<LayoutElement>().flexibleWidth=1;
                graphicsStatus.enableWordWrapping=false;
                graphicsStatus.overflowMode=TMPro.TextOverflowModes.Ellipsis;
                graphicsPercent=ui.Heading(row,"",16,UiTheme.Accent);
                graphicsPercent.enableWordWrapping=false;
                graphicsPercent.alignment=TMPro.TextAlignmentOptions.Right;
                graphicsPercent.GetComponent<LayoutElement>().minWidth=56;
                graphicsProgress=ui.Progress(card,0,UiTheme.Accent);
            }
            var actions=Footer();
            graphicsCancelButton=ui.Button(actions,L.Text("action.cancel"),()=>host.CancelGraphics(true),!host.GraphicsCancelling,icon:UiIcon.Close);
            if(host.GraphicsPreview)
                ui.Button(actions,L.Text("display.keep"),host.ConfirmGraphics,true,true,UiIcon.Check);
            PreferMenuFocus(graphicsCancelButton);
            UpdateGraphicsDialog();
        }

        private void UpdateGraphicsDialog()
        {
            if(page!="graphicsChange"||graphicsStatus==null)return;
            if(host.GraphicsPreview)
            {
                if(!shownDialogPreview)
                {
                    ReloadGraphicsDialog();
                    return;
                }
                graphicsStatus.text=L.Text("settings.graphicsCountdown",L.GraphicsName(host.AppliedGraphicsPreset),System.Math.Ceiling(host.GraphicsRemaining));
                return;
            }
            var stage=host.LoadingStage;
            int percent=host.LoadingPercent;
            if(shownDialogCancelling!=host.GraphicsCancelling&&graphicsCancelButton!=null)
            {
                shownDialogCancelling=host.GraphicsCancelling;
                graphicsCancelButton.interactable=!shownDialogCancelling;
            }
            if(shownDialogStage!=stage)
            {
                shownDialogStage=stage;
                graphicsStatus.text=L.Text(UltraTransitionHost.PhaseKey(stage));
            }
            if(shownDialogPercent!=percent)
            {
                shownDialogPercent=percent;
                if(graphicsPercent!=null)graphicsPercent.text=L.Text("settings.graphicsPercent",percent);
                if(graphicsProgress!=null)graphicsProgress.rectTransform.anchorMax=new Vector2(percent/100f,1);
            }
        }

        private void AudioSettings(Transform col)
        {
            string Percent(int value)=>L.Text("settings.volumePercent",value);
            var music=ui.VolumeSlider(col,L.Text("settings.music"),host.Settings.Music,Percent,value=>host.SetVolume(true,value));
            var effects=ui.VolumeSlider(col,L.Text("settings.sfx"),host.Settings.Sfx,Percent,value=>host.SetVolume(false,value));
            ui.Button(col,L.Text("settings.resetAudio"),()=>
            {
                var error=host.ResetAudioSettings();
                if(error!=Core.Reason.None){SettingsResetFailed(error);return;}
                music.ShowLevel(host.Settings.Music);
                effects.ShowLevel(host.Settings.Sfx);
                host.Audio.Feedback(SfxId.ui_confirm,4);
                Toast(L.Text("settings.audioRestored"));
            },icon:UiIcon.Undo);
        }

        private void ConfirmSettingsReset()
        {
            var col=Panel(L.Text("settings.resetTitle"));
            SetHudModal(true);
            var warning=ui.Card(col);
            var heading=ui.Row(warning);
            ui.Icon(heading,UiIcon.Error,22,UiTheme.OutcomeLoss);
            ui.Heading(heading,L.Text("settings.resetQuestion"),18,UiTheme.OutcomeLoss)
                .GetComponent<LayoutElement>().flexibleWidth=1;
            ui.Label(warning,L.Text("settings.resetBody"),15);
            ui.Label(warning,L.Text("settings.resetSaves"),14,UiFactory.Muted);
            var actions=Footer();
            var cancel=ui.Button(actions,L.Text("action.cancel"),Close,icon:UiIcon.Undo);
            MenuDanger(ui.Button(actions,L.Text("settings.resetConfirm"),()=>
            {
                var error=host.ResetSettings();
                if(error!=Core.Reason.None){SettingsResetFailed(error);return;}
                ReturnInMenu();
                host.Audio.Feedback(SfxId.ui_confirm,4);
                Toast(L.Text("settings.allRestored"));
            },icon:UiIcon.Check));
            PreferMenuFocus(cancel);
        }

        private void SettingsResetFailed(Core.Reason error)
        {
            host.Audio.Feedback(SfxId.ui_denied,5);
            Toast(L.Text("reason."+error));
        }
        private void About()
        {
            var col=Panel(L.Text("ui.about"));
            ui.Label(col,L.Text("ui.aboutBody",host.Content.BuildId,BuildStatus),16);
            ui.Button(col,L.Text("menu.credits"),()=>Show("credits"),icon:UiIcon.Info);
            ui.Button(col,L.Text("report.title"),OpenReport,icon:UiIcon.Info);
            #if UNITY_EDITOR || VL_INTERNAL_BUILD
            ui.Help(col,L.Text("trace.on"));
            ui.Dropdown(col,new[]{L.Text("trace.off"),L.Text("trace.on")},host.Settings.DiagnosticTrace?1:0,
                index=>{host.Settings.DiagnosticTrace=index==1;host.ApplySettings();});
            ui.Button(col,L.Text("settings.longStrings"),()=>{L.LongStrings=!L.LongStrings;ReloadPage();},icon:UiIcon.Window);
            #endif
        }
        private void Credits()
        {
            var col=Panel(L.Text("menu.credits"));
            var intro=ui.Card(col);
            ui.Heading(intro,"Leocallidus Games",22);
            ui.Label(intro,L.Text("credits.studio"),16);

            ui.Heading(col,L.Text("credits.sound"),19);
            foreach(string role in new[]{"menu","work","tension","critical","result"})
                ui.Label(col,L.Text("credits.music."+role),15);
            ui.Label(col,L.Text("credits.effects"),16);
            ui.Label(col,L.Text("credits.thanks"),16,UiFactory.Muted);
            ui.Help(col,L.Text("credits.licenses"));
            ui.Button(Footer(),L.Text("ui.about"),()=>Show("about"),icon:UiIcon.Info);
        }
    }
}
