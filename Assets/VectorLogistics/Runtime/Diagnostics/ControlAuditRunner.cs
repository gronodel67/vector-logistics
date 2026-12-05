#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    internal sealed class ControlAuditRunner:MonoBehaviour
    {
        private GameHost host;
        private string output;
        private Mouse mouse;
        private Keyboard keyboard;
        public void Initialize(GameHost game,string directory)
        {
            host=game;
            output=directory;
            StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            host.HarnessMode=true;
            host.Settings.Animations=2;
            host.Settings.ReducedMotion=true;
            host.ApplySettings();
            host.NewM0DiagnosticGame(20261101);
            host.SetSpeed(0);
            host.Ui.Close();
            float deadline=Time.realtimeSinceStartup+5;
            while(!Application.isFocused&&Time.realtimeSinceStartup<deadline)yield return null;
            bool focused=Application.isFocused;
            mouse=InputSystem.AddDevice<Mouse>();
            keyboard=InputSystem.AddDevice<Keyboard>();
            host.HarnessMode=false;
            var controller=host.CameraController;
            var initial=controller.Target;
            var hash=host.Simulation.ComputeLogicalHash();
            var overlay=host.GetComponent<FramePacingOverlay>();
            yield return KeyState(Key.F3);
            bool overlayToggled=overlay.Visible;
            yield return KeyState();
            var text=overlay.transform.Find("Frame diagnostics").GetComponentInChildren<TMP_Text>();
            text.ForceMeshUpdate();
            var glyph=text.textInfo.characterInfo.First(character=>character.isVisible);
            Vector2 start=RectTransformUtility.WorldToScreenPoint(null,text.transform.TransformPoint((glyph.bottomLeft+glyph.topRight)*.5f));
            Vector2 end=start+new Vector2(75,-22);
            bool passive=!host.Ui.IsPointerOver(start)&&!host.Ui.IsPointerOver(end)&&!text.raycastTarget;
            host.SetBuildTool(BuildingKind.Warehouse);
            yield return Point(start);
            yield return Frame("01-drag-start");
            yield return Point(start,MouseButton.Right);
            yield return Point(end,MouseButton.Right);
            yield return Point(end);
            float dragged=Vector3.Distance(initial,controller.Target);
            bool keptTool=host.BuildTool==BuildingKind.Warehouse;
            yield return Frame("02-drag-end");

            var beforeTap=controller.Target;
            yield return Point(end,MouseButton.Right);
            yield return Point(end);
            bool tapCancelled=host.BuildTool==null&&controller.Target==beforeTap;
            bool logicalStateUnchanged=hash.SequenceEqual(host.Simulation.ComputeLogicalHash());

            var yawBefore=controller.Yaw;
            yield return Point(start,MouseButton.Middle);
            yield return Point(end,MouseButton.Middle,motion:new Vector2(75,-22));
            yield return Point(end);
            bool orbitUnderOverlay=Mathf.Abs(Mathf.DeltaAngle(yawBefore,controller.Yaw))>1;
            var zoomBefore=controller.Distance;
            yield return Point(start,scroll:120);
            yield return new WaitForEndOfFrame();
            bool zoomUnderOverlay=controller.Distance<zoomBefore;

            host.SetBuildTool(BuildingKind.Warehouse);
            yield return Point(start,MouseButton.Right);
            yield return Point(end,MouseButton.Right);
            yield return KeyState(Key.Home);
            yield return Point(end);
            var access=host.World.Position(host.State.Buildings.Single(b=>b.Kind==BuildingKind.Gate).Access);
            bool focusAbortsDrag=host.BuildTool==BuildingKind.Warehouse&&
                Vector2.Distance(new Vector2(access.x,access.z),new Vector2(controller.Target.x,controller.Target.z))<.05f;
            yield return KeyState();

            host.Ui.Show("build");
            host.SetBuildTool(BuildingKind.Warehouse);
            yield return null;
            Canvas.ForceUpdateCanvases();
            var panel=host.Ui.CurrentPanel;
            Vector2 inside=RectTransformUtility.WorldToScreenPoint(null,panel.TransformPoint(panel.rect.center));
            var beforeUi=controller.Target;
            yield return Point(inside,MouseButton.Right);
            yield return Point(end,MouseButton.Right);
            yield return Point(end);
            bool uiStartIgnored=controller.Target==beforeUi&&host.BuildTool==BuildingKind.Warehouse;

            host.Ui.ShowSettingsTab(GameUi.ControlsTab);
            var drag=host.Bindings.Slots.Single(s=>s.Action.name=="Drag");
            host.Ui.CurrentPanel.GetComponentsInChildren<Button>().Single(b=>b.name==drag.Label).onClick.Invoke();
            yield return null;
            yield return Point(end,MouseButton.Middle);
            bool rejectedConflict=drag.Path=="<Mouse>/rightButton"&&host.Ui.BindingInputBlocked;
            yield return Point(end);
            yield return Point(end,MouseButton.Back);
            yield return Point(end);
            bool rebound=drag.Path=="<Mouse>/backButton";
            yield return Frame("03-controls");

            host.Ui.Close();
            var beforeRebound=controller.Target;
            yield return Point(start,MouseButton.Right);
            yield return Point(end,MouseButton.Right);
            yield return Point(end);
            bool oldButtonIgnored=controller.Target==beforeRebound;
            yield return Point(start,MouseButton.Back);
            yield return Point(end,MouseButton.Back);
            yield return Point(end);
            bool newButtonMoves=Vector3.Distance(beforeRebound,controller.Target)>1;

            host.Ui.ShowSettingsTab(GameUi.ControlsTab);
            var pause=host.Bindings.Slots.Single(s=>s.Action.name=="Pause");
            host.Ui.CurrentPanel.GetComponentsInChildren<Button>().Single(b=>b.name==pause.Label).onClick.Invoke();
            yield return null;
            yield return KeyState(Key.P);
            bool capturedQuietly=pause.Path=="<Keyboard>/p"&&host.Clock.Speed==0;
            yield return KeyState();
            host.Ui.Close();
            yield return KeyState(Key.Space);
            bool oldPauseIgnored=host.Clock.Speed==0;
            yield return KeyState(Key.P);
            bool newPauseWorks=host.Clock.Speed==1;
            host.SetSpeed(0);
            yield return KeyState();
            host.Ui.ShowSettingsTab(GameUi.ControlsTab);
            var overlaySlot=host.Bindings.Slots.Single(s=>s.Action.name=="FrameOverlay");
            host.Ui.CurrentPanel.GetComponentsInChildren<Button>().Single(b=>b.name==overlaySlot.Label).onClick.Invoke();
            yield return null;
            yield return KeyState(Key.F4);
            yield return KeyState();
            host.Ui.Close();
            yield return KeyState(Key.F3);
            bool oldOverlayIgnored=overlay.Visible;
            yield return KeyState();
            yield return KeyState(Key.F4);
            bool newOverlayWorks=!overlay.Visible;
            yield return KeyState();
            yield return KeyState(Key.F4);
            yield return KeyState();
            var camp=host.State.Buildings.First(b=>b.Kind==BuildingKind.Camp);
            var identity=host.World.GetComponentsInChildren<EntityIdentity>().FirstOrDefault(id=>id.Id==camp.Id);
            var collider=identity==null?null:identity.GetComponentInChildren<Collider>();
            bool selectedUnderOverlay=false;
            if(collider!=null)
            {
                var at=collider.bounds.center;
                controller.Distance=20;
                controller.SnapTo(at);
                for(int i=0;i<3;i++)
                {
                    var ray=Camera.main.ScreenPointToRay(start);
                    if(new Plane(Vector3.up,at).Raycast(ray,out float distance))
                        controller.SnapTo(controller.Target+at-ray.GetPoint(distance));
                }
                host.BuildTool=null;
                yield return Point(start,MouseButton.Left);
                yield return Point(start);
                selectedUnderOverlay=host.Selection==camp.Id;
                host.Ui.Close();
            }
            controller.Distance=44;controller.Yaw=47;
            controller.SnapTo(host.World.InitialFocus+new Vector3(12,0,15));
            var saved=controller.Target;
            host.Save("quick");
            while(host.IoBusy)yield return null;
            controller.SnapTo(host.World.InitialFocus);
            host.Load("quick");
            while(host.IoBusy||host.Ui.UnlockGuardActive)yield return null;
            bool savedCameraRestored=Vector2.Distance(new Vector2(saved.x,saved.z),
                new Vector2(controller.Target.x,controller.Target.z))<.003f&&controller.Distance==44&&controller.Yaw==47;
            host.HarnessMode=true;
            InputSystem.RemoveDevice(mouse);
            InputSystem.RemoveDevice(keyboard);
            bool passed=focused&&dragged>1&&keptTool&&tapCancelled&&logicalStateUnchanged&&uiStartIgnored&&
                rejectedConflict&&rebound&&oldButtonIgnored&&newButtonMoves&&capturedQuietly&&oldPauseIgnored&&newPauseWorks&&
                overlayToggled&&passive&&orbitUnderOverlay&&zoomUnderOverlay&&focusAbortsDrag&&oldOverlayIgnored&&newOverlayWorks&&
                selectedUnderOverlay&&savedCameraRestored;
            File.WriteAllText(Path.Combine(output,"controls-audit.json"),SystemJson.Write(new{
                passed,build=host.Content.BuildId,focused,width=Screen.width,height=Screen.height,dragged,keptTool,tapCancelled,
                logicalStateUnchanged,uiStartIgnored,rejectedConflict,rebound,oldButtonIgnored,newButtonMoves,
                capturedQuietly,oldPauseIgnored,newPauseWorks,overlayToggled,passive,orbitUnderOverlay,zoomUnderOverlay,
                focusAbortsDrag,oldOverlayIgnored,newOverlayWorks,selectedUnderOverlay,savedCameraRestored,
                graphics=SystemInfo.graphicsDeviceType.ToString(),
                gpu=SystemInfo.graphicsDeviceName,platform=SystemInfo.operatingSystem
            }));
            Application.Quit(passed?0:1);
        }

        private IEnumerator Point(Vector2 position,MouseButton? button=null,Vector2 motion=default,float scroll=0)
        {
            var state=new MouseState{position=position,delta=motion,scroll=Vector2.up*scroll};
            if(button.HasValue)state=state.WithButton(button.Value);
            InputSystem.QueueStateEvent(mouse,state);
            yield return null;
        }

        private IEnumerator KeyState(params Key[] keys)
        {
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(keys));
            yield return null;
        }

        private IEnumerator Frame(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));
            yield return null;
        }
    }
}
#endif
