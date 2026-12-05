using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class InputBindingsTests
    {
        private const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        [Serializable] private sealed class LegacySettings : HostSettingsFields
        {
            public bool Medium,High;
        }

        [UnityTest]
        public IEnumerator CameraKeysLeavePanelFocusAndMenusStillSupportKeyboardNavigation()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            host.NewGame(42);
            host.SetSpeed(0);
            host.Ui.Show("build");
            yield return null;
            var selected=EventSystem.current.currentSelectedGameObject;
            Assert.That(selected,Is.Not.Null);
            var move=EventSystem.current.GetComponent<InputSystemUIInputModule>().move.action;
            var pan=host.CameraController.Controls.FindAction("Pan");
            var background=InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            var editorBehavior=InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            var keyboard=InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.W));
                yield return null;
                Assert.That(pan.ReadValue<Vector2>(),Is.EqualTo(Vector2.up));
                Assert.That(move.ReadValue<Vector2>(),Is.EqualTo(Vector2.zero));
                Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(selected));

                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.UpArrow));
                yield return null;
                Assert.That(pan.ReadValue<Vector2>(),Is.EqualTo(Vector2.up));
                Assert.That(move.ReadValue<Vector2>(),Is.EqualTo(Vector2.zero));
                Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(selected));

                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Tab));
                yield return null;
                Assert.That(EventSystem.current.currentSelectedGameObject,Is.Not.SameAs(selected));
                host.Ui.ShowSettingsTab(0);
                yield return null;
                Assert.That(host.CameraController.InputBlocked,Is.True);
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.DownArrow));
                yield return null;
                Assert.That(move.ReadValue<Vector2>(),Is.EqualTo(Vector2.down));
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior=background;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode=editorBehavior;
#endif
            }
        }

        [UnityTest]
        public IEnumerator CaptureRejectsAConflictPersistsAndRestoresDefaults()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            host.HarnessMode=true;
            host.NewGame(42);
            host.SetSpeed(0);
            string folder=Path.Combine(Path.GetTempPath(),"vl-controls-"+Guid.NewGuid().ToString("N"));
            var field=typeof(GameHost).GetField("settingsStore",Private);
            var previous=field.GetValue(host);
            var store=new SettingsStore(folder);
            field.SetValue(host,store);
            var background=InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            var editorBehavior=InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            var keyboard=InputSystem.AddDevice<Keyboard>();
            try
            {
                host.Ui.ShowSettingsTab(GameUi.ControlsTab);
                var pause=host.Bindings.Slots.Single(s=>s.Action.name=="Pause");
                var speed=host.Bindings.Slots.Single(s=>s.Action.name=="Speed4");
                Assert.That(pause.Path,Is.EqualTo("<Keyboard>/space"));
                Assert.That(speed.Path,Is.EqualTo("<Keyboard>/4"));
                var row=host.Ui.CurrentPanel.GetComponentsInChildren<Button>().Single(b=>b.name==pause.Label);
                row.onClick.Invoke();
                yield return null;
                Assert.That(EventSystem.current.sendNavigationEvents,Is.False);

                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Digit4));
                yield return null;
                Assert.That(pause.Path,Is.EqualTo("<Keyboard>/space"));
                Assert.That(File.Exists(Path.Combine(folder,SettingsStore.ProfileName)),Is.False);
                Assert.That(host.Clock.Speed,Is.Zero);

                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.P));
                yield return null;
                Assert.That(keyboard.pKey.isPressed,Is.True,"The test device must reach the game input update.");
                Assert.That(Keyboard.current,Is.SameAs(keyboard));
                Assert.That(pause.Path,Is.EqualTo("<Keyboard>/p"));
                Assert.That(host.Clock.Speed,Is.Zero);
                Assert.That(EventSystem.current.sendNavigationEvents,Is.False);
                yield return null;
                Assert.That(EventSystem.current.sendNavigationEvents,Is.True);

                var clone=UnityEngine.Object.Instantiate(host.Content.Controls);
                try
                {
                    var restored=new InputBindings(clone);
                    var saved=store.Load().ControlOverrides;
                    typeof(InputBindings).GetMethod("Load",Private).Invoke(restored,new object[]{saved});
                    Assert.That(restored.Slots.Single(s=>s.Action.name=="Pause").Path,Is.EqualTo("<Keyboard>/p"));
                }
                finally{UnityEngine.Object.Destroy(clone);}

                host.Ui.Close();
                host.HarnessMode=false;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                yield return null;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Space));
                yield return null;
                Assert.That(host.Clock.Speed,Is.Zero);
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.P));
                yield return null;
                Assert.That(host.Clock.Speed,Is.EqualTo(1));
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Digit4));
                yield return null;
                Assert.That(host.Clock.Speed,Is.EqualTo(4));
                host.HarnessMode=true;
                host.Ui.ShowSettingsTab(GameUi.ControlsTab);
                host.Ui.CurrentPanel.GetComponentsInChildren<Button>()
                    .Single(b=>b.name==host.L.Text("binding.reset")).onClick.Invoke();
                Assert.That(pause.Path,Is.EqualTo("<Keyboard>/space"));
                Assert.That(store.Load().ControlOverrides,Is.Empty);
            }
            finally
            {
                host.HarnessMode=true;
                field.SetValue(host,previous);
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior=background;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode=editorBehavior;
#endif
                Directory.Delete(folder,true);
            }
        }

        [Test]
        public void LegacyHomeMigratesWithoutDiscardingTheExistingProfile()
        {
            string folder=Path.Combine(Path.GetTempPath(),"vl-home-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
#if UNITY_EDITOR
            var source=UnityEditor.AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/VectorLogistics/Content/M0Controls.inputactions");
#else
            var source=Resources.FindObjectsOfTypeAll<InputActionAsset>().First(a=>a.FindAction("FocusEntrance")!=null);
#endif
            var clone=UnityEngine.Object.Instantiate(source);
            try
            {
                var bindings=new InputBindings(clone);
                var entrance=bindings.Slots.Single(s=>s.Action.name=="FocusEntrance");
                var overlay=bindings.Slots.Single(s=>s.Action.name=="FrameOverlay");
                var pause=bindings.Slots.Single(s=>s.Action.name=="Pause");
                Assert.That(entrance.Path,Is.EqualTo("<Keyboard>/home"));
                var legacy=new LegacySettings{Music=25,Medium=true,High=true,ControlOverrides=new[]{
                    new ControlOverride{Id=overlay.Id,Path="<Keyboard>/home"},
                    new ControlOverride{Id=pause.Id,Path="<Keyboard>/p"}}};
                File.WriteAllBytes(Path.Combine(folder,"settings-v6.json"),StrictJson.Encode(legacy));
                var store=new SettingsStore(folder);
                var profile=store.Load();
                bindings.Load(profile.ControlOverrides);
                Assert.That(profile.Music,Is.EqualTo(25));
                Assert.That(overlay.Path,Is.EqualTo("<Keyboard>/home"));
                Assert.That(pause.Path,Is.EqualTo("<Keyboard>/p"));
                Assert.That(entrance.Path,Is.Empty);
                profile.ControlOverrides=bindings.With(pause,"<Keyboard>/o");
                store.Save(profile);
                bindings.Load(Array.Empty<ControlOverride>());
                Assert.That(entrance.Path,Is.EqualTo("<Keyboard>/home"));
                bindings.Load(store.Load().ControlOverrides);
                Assert.That(entrance.Path,Is.Empty);
                Assert.That(overlay.Path,Is.EqualTo("<Keyboard>/home"));
                Assert.That(pause.Path,Is.EqualTo("<Keyboard>/o"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(clone);
                Directory.Delete(folder,true);
            }
        }

        [UnityTest]
        public IEnumerator EntranceCaptureClearResetAndPressedEdgeUseThePlayerPath()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            host.NewGame(42);host.SetSpeed(0);
            string folder=Path.Combine(Path.GetTempPath(),"vl-entrance-"+Guid.NewGuid().ToString("N"));
            var field=typeof(GameHost).GetField("settingsStore",Private);
            var previous=field.GetValue(host);
            var store=new SettingsStore(folder);
            field.SetValue(host,store);
            var background=InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            var editorBehavior=InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            var keyboard=InputSystem.AddDevice<Keyboard>();
            var entrance=host.Bindings.Slots.Single(s=>s.Action.name=="FocusEntrance");
            try
            {
                host.SaveBinding();
                host.Ui.ShowSettingsTab(GameUi.ControlsTab);
                var row=host.Ui.CurrentPanel.GetComponentsInChildren<Button>().Single(b=>b.name==entrance.Label);
                row.onClick.Invoke();
                yield return null;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.F3));
                yield return null;
                Assert.That(entrance.Path,Is.EqualTo("<Keyboard>/home"));
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.P));
                yield return null;
                Assert.That(entrance.Path,Is.EqualTo("<Keyboard>/p"));
                row.onClick.Invoke();
                yield return null;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Delete));
                yield return null;
                Assert.That(entrance.Path,Is.Empty);
                Assert.That(store.Load().ControlOverrides.Single().Path,Is.Empty);
                Assert.That(host.BindingLabel("FocusEntrance"),Is.EqualTo(host.L.Text("binding.none")));
                host.Ui.CurrentPanel.GetComponentsInChildren<Button>()
                    .Single(b=>b.name==host.L.Text("binding.reset")).onClick.Invoke();
                Assert.That(entrance.Path,Is.EqualTo("<Keyboard>/home"));

                var view=host.CameraController;
                view.SnapTo(host.World.InitialFocus);
                var start=view.Target;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Home));
                yield return null;
                Assert.That(view.Target,Is.EqualTo(start));
                host.Ui.Close();
                yield return null;
                Assert.That(view.Target,Is.EqualTo(start));
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                yield return null;
                var hash=host.Simulation.ComputeLogicalHash();
                host.Ui.Show("menu");
                yield return CheckBlocked("pause menu");
                host.Ui.Close();
                host.Ui.RequestExit(true);
                yield return CheckBlocked("exit confirmation");
                host.Ui.Close();
                var input=new GameObject("Focused text",typeof(RectTransform)).AddComponent<TMP_InputField>();
                input.transform.SetParent(host.Ui.Canvas.transform,false);
                EventSystem.current.SetSelectedGameObject(input.gameObject);
                yield return CheckBlocked("focused text field");
                EventSystem.current.SetSelectedGameObject(null);
                UnityEngine.Object.Destroy(input.gameObject);
                host.State.Outcome=Outcome.LostDeadline;
                host.Ui.Show("outcome");
                yield return CheckBlocked("outcome modal");
                host.State.Outcome=Outcome.Running;
                host.Ui.Close();
                host.SetBuildTool(BuildingKind.Warehouse);
                view.Yaw=270;view.Distance=8;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Home));
                yield return null;
                var gate=host.State.Buildings.Single(b=>b.Kind==BuildingKind.Gate);
                var at=host.World.Position(gate.Access);
                Assert.That(Vector2.Distance(new Vector2(at.x,at.z),new Vector2(view.Target.x,view.Target.z)),Is.LessThan(.05f));
                Assert.That(Camera.main.WorldToViewportPoint(at).z,Is.GreaterThan(0));
                Assert.That(view.Distance,Is.EqualTo(8));
                Assert.That(view.Yaw,Is.EqualTo(270));
                Assert.That(host.BuildTool,Is.EqualTo(BuildingKind.Warehouse));
                view.SnapTo(start);
                yield return null;
                Assert.That(view.Target,Is.EqualTo(start));
                Assert.That(host.Simulation.ComputeLogicalHash(),Is.EqualTo(hash));

                var buildings=host.State.Buildings;
                int gateIndex=buildings.IndexOf(gate);
                var access=gate.Access;
                try
                {
                    buildings.RemoveAt(gateIndex);
                    Assert.That(host.TryFocusEntrance(out var missing),Is.False);
                    Assert.That(missing,Is.EqualTo("gate missing"));
                    buildings.Insert(gateIndex,gate);
                    gate.Access=new CellPos(-1,access.Y);
                    Assert.That(host.TryFocusEntrance(out var invalid),Is.False);
                    Assert.That(invalid,Is.EqualTo("gate access out of bounds"));
                    Assert.That(view.Target,Is.EqualTo(start));
                }
                finally
                {
                    if(!buildings.Contains(gate))buildings.Insert(gateIndex,gate);
                    gate.Access=access;
                }

                IEnumerator CheckBlocked(string source)
                {
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Home));
                    yield return null;
                    Assert.That(view.Target,Is.EqualTo(start),source);
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                    yield return null;
                }
            }
            finally
            {
                host.HarnessMode=true;
                field.SetValue(host,previous);
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior=background;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode=editorBehavior;
#endif
                if(Directory.Exists(folder))Directory.Delete(folder,true);
            }
        }

        [Test]
        public void GrabTracksTheCursorAndTapDoesNotMoveTheCamera()
        {
            var obj=new GameObject("Drag test",typeof(Camera),typeof(CameraController));
            try
            {
                var view=obj.GetComponent<CameraController>();
                var camera=obj.GetComponent<Camera>();
                view.GroundSampler=_=>0;
                Vector2 start=camera.pixelRect.center;
                Vector2 end=start+new Vector2(40,-20);
                view.Target=new Vector3(250,2,250);
                view.Yaw=43;
                view.Snap();
                Assert.That(Drag(view,start,true,true,false,false),Is.EqualTo("Grab"));
                Assert.That(Drag(view,start+Vector2.right*2,false,false,true,false),Is.EqualTo("Tap"));
                Assert.That(view.Target,Is.EqualTo(new Vector3(250,2,250)));
                Assert.That(Drag(view,start,true,true,false,true),Is.EqualTo("None"));
                Assert.That(Drag(view,end,false,true,false,false),Is.EqualTo("None"));
                float near=CheckDrag(view,camera,start,end,40);
                float far=CheckDrag(view,camera,start,end,160);
                Assert.That(far/near,Is.EqualTo(4).Within(.02));

                view.Target=new Vector3(0,2,250);
                view.Yaw=0;
                view.Snap();
                Drag(view,start,true,true,false,false);
                Drag(view,start+Vector2.right*40,false,true,false,false);
                Assert.That(view.Target.x,Is.Zero);
                Assert.That(Drag(view,end,false,false,false,false),Is.EqualTo("None"));
            }
            finally{UnityEngine.Object.DestroyImmediate(obj);}
        }

        private static float CheckDrag(CameraController view,Camera camera,Vector2 start,Vector2 end,float distance)
        {
            view.Target=new Vector3(250,2,250);
            view.Distance=distance;
            view.Snap();
            var ray=camera.ScreenPointToRay(start);
            Assert.That(new Plane(Vector3.up,view.Target).Raycast(ray,out float entry),Is.True);
            Vector3 grabbed=ray.GetPoint(entry),target=view.Target;
            Drag(view,start,true,true,false,false);
            Assert.That(Drag(view,end,false,true,false,true),Is.EqualTo("Grab"));
            Assert.That(Vector2.Distance(camera.WorldToScreenPoint(grabbed),end),Is.LessThan(.02f));
            Assert.That(Drag(view,end,false,false,true,false),Is.EqualTo("Grab"));
            return Vector3.Distance(target,view.Target);
        }

        private static string Drag(CameraController view,Vector2 point,bool pressed,bool held,bool released,bool ui)
        {
            return typeof(CameraController).GetMethod("UpdateDrag",Private)
                .Invoke(view,new object[]{point,pressed,held,released,ui}).ToString();
        }
    }
}
