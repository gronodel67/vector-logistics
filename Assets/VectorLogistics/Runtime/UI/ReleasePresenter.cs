using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VectorLogistics.Core;

namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
        private TMP_Text tutorialHeading, tutorialDescription, displayCountdown, windowSize;
        private Button tutorialAction;
        private int lastTutorialStep = -1;
        private long tutorialRefreshTick = -1;
        private bool tutorialAdvancePending;
        private double displayDeadline;
        private int previewWidth, previewHeight;
        private bool previewFullscreen;
        private int previousDisplayWidth,previousDisplayHeight;
        private FullScreenMode previousDisplayMode;
        public bool DisplayPreviewActive=>displayDeadline>0;
        private string reportSnapshot;
        private static readonly string[] TutorialSections = { "contract", "build", "hire", "route", "contract", "contract" };
        private static readonly string[] TutorialTopics = { "advance", "construction", "recruitment", "route", "shipment", "done" };

        public void OfferTutorial()
        {
            if (!host.Settings.HideTutorial && host.State != null && host.State.Tick < 10)
            {
                tutorialAdvancePending=true;
                Show("tutorial");
            }
        }

        private static int TutorialStep(GameState state)
        {
            if (state == null) return 0;
            if (state.Delivered > 0) return 5;
            if (state.Freight != null ? state.Freight.Carriers.Any(carrier =>
                    carrier.RouteId != 0 && state.Freight.Routes.Any(route=>route.Id==carrier.RouteId && route.Enabled))
                : state.Route.Enabled && state.Route.Stops.Count >= 2 && state.Vehicles.Any(vehicle=>vehicle.Assigned))
                return 4;
            if (!state.Buildings.Any(building=>building.Stage==Stage.Ready &&
                    (building.Kind==BuildingKind.Warehouse || building.Kind==BuildingKind.Bunkhouse ||
                    building.Kind==BuildingKind.Residence || IndustryRules.IsProduction(building.Kind))))
                return 1;
            return state.Orders.Any(order=>order.Kind==OrderKind.Hire) || (state.Town?.Recruitment.Count??0)>0 ? 3 : 2;
        }

        private void Tutorial()
        {
            var panel=Panel(L.Text("tutorial.title"));
            var card=ui.Card(panel);
            tutorialHeading=ui.Heading(card,"",20,UiTheme.Accent);
            tutorialDescription=ui.Label(card,"",16);
            tutorialAction=ui.Button(card,L.Text("tutorial.open"),OpenTutorialAction,icon:UiIcon.Center);
            ui.Button(panel,L.Text("tutorial.hide"),()=>{
                host.Settings.HideTutorial=true;host.PersistSettings();Close();
            },icon:UiIcon.Close);
            ui.Button(panel,L.Text("ui.help"),()=>Show("help"),icon:UiIcon.Help);
            lastTutorialStep=-1;
            tutorialRefreshTick=-1;
            UpdateTutorial();
        }

        private void OpenTutorialAction()
        {
            if (host.State != null && lastTutorialStep >= 0 && lastTutorialStep < TutorialSections.Length)
            {
                if(lastTutorialStep==0)tutorialAdvancePending=false;
                Show(TutorialSections[lastTutorialStep]);
            }
            else Show("help");
        }

        private void UpdateTutorial()
        {
            if (page!="tutorial" || tutorialDescription==null) return;
            long tick=host.State?.Tick??0;
            if (tutorialRefreshTick==tick) return;
            tutorialRefreshTick=tick;
            int step=tutorialAdvancePending&&tick<10?0:TutorialStep(host.State);
            if (step==lastTutorialStep) return;
            if(lastTutorialStep>=0&&step>lastTutorialStep)host.Audio.Play(SfxId.tutorial_step,step);
            lastTutorialStep=step;
            string key="tutorial."+TutorialTopics[step];
            tutorialHeading.text=L.Text(key);
            tutorialDescription.text=L.Text(key+".body");
            tutorialAction.interactable=host.State!=null && step<TutorialSections.Length;
        }

        private void PreviewDisplay(int width,int height,bool fullscreen)
        {
            var settings=host.Settings;
            if (settings.Width==width && settings.Height==height && settings.Fullscreen==fullscreen) return;
            previousDisplayWidth=Screen.width;
            previousDisplayHeight=Screen.height;
            previousDisplayMode=Screen.fullScreenMode;
            previewWidth=width;
            previewHeight=height;
            previewFullscreen=fullscreen;
            displayDeadline=Time.realtimeSinceStartupAsDouble+15;
            if(fullscreen)GameHost.ApplyDisplayMode(width,height,FullScreenMode.FullScreenWindow);
            else GameHost.ApplyDisplayMode(settings.PreferredWindowWidth,settings.PreferredWindowHeight,FullScreenMode.Windowed);
            Show("displayConfirm");
        }

        private void DisplayConfirmation()
        {
            var panel=Panel(L.Text("display.confirm"));
            displayCountdown=ui.Label(panel,"",17);
            var actions=Footer();
            PreferMenuFocus(ui.Button(actions,L.Text("display.revert"),CancelDisplayChange,icon:UiIcon.Undo));
            ui.Button(actions,L.Text("display.keep"),KeepDisplayChange,true,true,UiIcon.Check);
            UpdateDisplayConfirmation();
        }

        private void UpdateDisplayConfirmation()
        {
            if(page=="settings"&&windowSize!=null)
            {
                var size=new Vector2Int(Screen.width,Screen.height);
                if(lastWindowSize!=size){lastWindowSize=size;windowSize.text=L.Text("display.windowSize",size.x,size.y);}
            }
            if (displayDeadline<=0) return;
            double remaining=displayDeadline-Time.realtimeSinceStartupAsDouble;
            if (remaining<=0){CancelDisplayChange();return;}
            if (displayCountdown!=null)
                displayCountdown.text=L.Text("display.countdown",Math.Ceiling(remaining),Screen.width,Screen.height);
        }

        private void KeepDisplayChange()
        {
            if (displayDeadline<=0) return;
            displayDeadline=0;
            var settings=host.Settings;
            if(previewFullscreen)
            {
                if(previousDisplayMode==FullScreenMode.Windowed||previousDisplayMode==FullScreenMode.MaximizedWindow)
                    settings.RememberWindow(previousDisplayWidth,previousDisplayHeight);
                settings.Width=previewWidth;
                settings.Height=previewHeight;
            }
            else settings.RememberWindow(Screen.width,Screen.height);
            settings.Fullscreen=previewFullscreen;
            host.PersistSettings();
            host.Audio.Feedback(SfxId.ui_confirm,4);
            Rebuild();
            if(!ReturnInMenu())ShowSettingsTab(0);
        }

        public void CancelDisplayChange()
        {
            if (displayDeadline<=0) return;
            if(host.Audio.InGesture)host.Audio.Feedback(SfxId.ui_close,4);
            RestoreDisplayPreview();
            Rebuild();
            if(!ReturnInMenu())ShowSettingsTab(0);
        }

        private void RestoreDisplayPreview()
        {
            displayDeadline=0;
            GameHost.ApplyDisplayMode(previousDisplayWidth,previousDisplayHeight,previousDisplayMode);
        }

        private void OpenReport()
        {
            reportSnapshot=host.ErrorReport();
            Show("report",true);
        }

        private void ReportPanel()
        {
            var panel=Panel(L.Text("report.title"));
            ui.Label(panel,L.Text("report.contents"),15,UiTheme.Muted);
            var input=ui.Input(panel,reportSnapshot??(reportSnapshot=host.ErrorReport()),"",0);
            input.lineType=TMP_InputField.LineType.MultiLineNewline;
            input.readOnly=true;
            input.textComponent.enableWordWrapping=true;
            var layout=input.GetComponent<LayoutElement>();
            layout.preferredHeight=250;
            var actions=Footer();
            ui.Button(actions,L.Text("report.copy"),()=>{
                try
                {
                    GUIUtility.systemCopyBuffer=reportSnapshot;
                    bool copied=GUIUtility.systemCopyBuffer==reportSnapshot;
                    Toast(L.Text(copied?"report.copied":"report.copyFailed"));
                    host.Audio.Feedback(copied?SfxId.ui_confirm:SfxId.ui_denied,5);
                }
                catch (UnityException) { Toast(L.Text("report.copyFailed"));host.Audio.Feedback(SfxId.ui_denied,5); }
            },true,true,UiIcon.Check);
            ui.IconButton(actions,UiIcon.Undo,L.Text("report.refresh"),OpenReport);
        }
    }
}
