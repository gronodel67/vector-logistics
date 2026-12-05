using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using NUnit.Framework;
using TMPro;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class UltraLoadingFlowTests : IPrebuildSetup, IPostBuildCleanup
    {
        private static string FixtureDir=>Path.Combine(Application.temporaryCachePath,"vl-ultra-pm-fixture");

        public void Setup()
        {
#if UNITY_EDITOR
            CreateSyntheticUltraBundleDirectory(FixtureDir);
#endif
        }

        public void Cleanup()
        {
            if(Directory.Exists(FixtureDir))
                Directory.Delete(FixtureDir,true);
        }

        private static string SettingsDir
        {
            get
            {
                const string prefix="--m5-output=";
                string path=Environment.GetCommandLineArgs().FirstOrDefault(arg=>arg.StartsWith(prefix,StringComparison.Ordinal));
                return path!=null?Path.Combine(Path.GetFullPath(path.Substring(prefix.Length)),"runtime-state","Settings"):
                    Path.Combine(Application.persistentDataPath,"VectorLogistics","Settings");
            }
        }
        private static string SettingsFile=>Path.Combine(SettingsDir,SettingsStore.ProfileName);
        private static string SettingsBak=>SettingsFile+".bak";
        private byte[] savedProfileBytes,savedBakBytes;

        [SetUp]
        public void SetUp()
        {
            savedProfileBytes=File.Exists(SettingsFile)?File.ReadAllBytes(SettingsFile):null;
            savedBakBytes=File.Exists(SettingsBak)?File.ReadAllBytes(SettingsBak):null;
            if(File.Exists(SettingsFile))File.Delete(SettingsFile);
            if(File.Exists(SettingsBak))File.Delete(SettingsBak);
        }

        [TearDown]
        public void TearDown()
        {
            GameHost.DiagnosticStageHold=null;
            GameHost.DiagnosticSupportsApi=null;
            GameHost.DiagnosticWriteSettingsError=null;
            GameHost.DiagnosticMissingKeyOverride=null;
            GameHost.DiagnosticUltraDirectory=null;
            WorldView.DiagnosticFailBinding=null;
            if(UltraTransitionHost.Active!=null)UltraTransitionHost.Active.ReleaseOverlay();
            foreach(var h in UnityEngine.Object.FindObjectsByType<GameHost>(FindObjectsSortMode.None))
                if(h!=null)UnityEngine.Object.DestroyImmediate(h.gameObject);
            AssetBundle.UnloadAllAssetBundles(true);
            Directory.CreateDirectory(SettingsDir);
            if(savedProfileBytes!=null)File.WriteAllBytes(SettingsFile,savedProfileBytes);
            else if(File.Exists(SettingsFile))File.Delete(SettingsFile);
            if(savedBakBytes!=null)File.WriteAllBytes(SettingsBak,savedBakBytes);
            else if(File.Exists(SettingsBak))File.Delete(SettingsBak);
        }

        private string CreateSyntheticUltraBundleDirectory(string targetDir=null,string catalogVersion="ultra.test.1")
        {
            string outDir=targetDir??FixtureDir;
            if(targetDir==null&&File.Exists(Path.Combine(outDir,UltraManifest.FileName)))
                return outDir;
#if UNITY_EDITOR
            if(Directory.Exists(outDir))Directory.Delete(outDir,true);
            string assetTemp="Assets/_UltraPlayModeTest_"+Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(assetTemp);
            AssetDatabase.Refresh();
            Directory.CreateDirectory(outDir);
            try
            {
                var shader=Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard");
                var mat=new Material(shader){enableInstancing=true};
                AssetDatabase.CreateAsset(mat,assetTemp+"/Mat.mat");

                var cube=Mesh.Instantiate(Resources.GetBuiltinResource<Mesh>("Cube.fbx"));
                AssetDatabase.CreateAsset(cube,assetTemp+"/Cube.asset");

                var staticGo=new GameObject("StaticMock");
                staticGo.AddComponent<MeshFilter>().sharedMesh=cube;
                var mr=staticGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial=mat;
                staticGo.AddComponent<LODGroup>().SetLODs(new[]
                {
                    new LOD(.5f,new Renderer[]{mr}),
                    new LOD(.2f,new Renderer[]{mr}),
                    new LOD(.05f,new Renderer[]{mr})
                });
                staticGo.AddComponent<UltraEnvelope>().Size=Vector3.one;
                var staticPrefab=PrefabUtility.SaveAsPrefabAsset(staticGo,assetTemp+"/StaticMock.prefab");
                UnityEngine.Object.DestroyImmediate(staticGo);

                // Find a real Humanoid worker avatar from project Art if present, or reuse valid FBX avatar.
                string humanoidPath=AssetDatabase.FindAssets("t:GameObject WorkerPilot")
                    .Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault(p=>p.EndsWith(".fbx",StringComparison.OrdinalIgnoreCase))
                    ??AssetDatabase.FindAssets("t:Avatar").Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault();
                Avatar avatar=null;
                GameObject humSrc=null;
                if(!string.IsNullOrEmpty(humanoidPath))
                {
                    humSrc=AssetDatabase.LoadAssetAtPath<GameObject>(humanoidPath);
                    avatar=AssetDatabase.LoadAllAssetsAtPath(humanoidPath).OfType<Avatar>().FirstOrDefault(a=>a.isHuman&&a.isValid);
                }

                GameObject humPrefab=staticPrefab;
                if(humSrc!=null&&avatar!=null)
                {
                    var clone=UnityEngine.Object.Instantiate(humSrc);
                    clone.AddComponent<UltraEnvelope>().Size=new Vector3(.6f,1.8f,.4f);
                    var anim=clone.GetComponent<Animator>()??clone.AddComponent<Animator>();
                    anim.avatar=avatar;
                    anim.applyRootMotion=false;
                    if(clone.GetComponent<LODGroup>()==null)
                    {
                        var renderers=clone.GetComponentsInChildren<Renderer>(true);
                        clone.AddComponent<LODGroup>().SetLODs(new[]
                        {
                            new LOD(.14f,renderers),
                            new LOD(.045f,renderers),
                            new LOD(.004f,renderers)
                        });
                    }
                    humPrefab=PrefabUtility.SaveAsPrefabAsset(clone,assetTemp+"/HumMock.prefab");
                    UnityEngine.Object.DestroyImmediate(clone);
                }

                var pipelineField=typeof(UltraCatalog).GetField("Pipeline");
                var pipeline=UnityEngine.Object.Instantiate(
                    AssetDatabase.LoadAssetAtPath("Assets/VectorLogistics/Art/Rendering/M0Medium.asset",pipelineField.FieldType));
                AssetDatabase.CreateAsset(pipeline,assetTemp+"/Pipeline.asset");

                var profileField=typeof(UltraCatalog).GetField("PostProcessing");
                var profile=ScriptableObject.CreateInstance(profileField.FieldType);
                AssetDatabase.CreateAsset(profile,assetTemp+"/Profile.asset");

                var variants=new ShaderVariantCollection();
                AssetDatabase.CreateAsset(variants,assetTemp+"/Variants.shadervariants");

                var animals=new Dictionary<string,GameObject>();
                foreach(string id in new[]{WildlifeRig.Crow,WildlifeRig.Deer})
                {
                    var instance=UltraCatalogValidationTests.CreateAnimalFixture(id,mat,out var mesh);
                    AssetDatabase.CreateAsset(mesh,assetTemp+"/"+id+".asset");
                    animals.Add(id,PrefabUtility.SaveAsPrefabAsset(instance,assetTemp+"/"+id+".prefab"));
                    UnityEngine.Object.DestroyImmediate(instance);
                }
                var catalog=ScriptableObject.CreateInstance<UltraCatalog>();
                catalog.Version=catalogVersion;
                catalog.Pilot=false;
                pipelineField.SetValue(catalog,pipeline);
                profileField.SetValue(catalog,profile);
                catalog.ShaderVariants=variants;
                catalog.Visuals=UltraCatalog.RequiredVisualIds.Select(id=>
                    new UltraVisual
                    {
                        VisualId=id,
                        Prefab=animals.TryGetValue(id,out var animal)?animal:
                            id.StartsWith("person.Worker.",StringComparison.Ordinal)&&avatar!=null?humPrefab:staticPrefab,
                        Humanoid=id.StartsWith("person.Worker.",StringComparison.Ordinal)&&avatar!=null
                    }).ToArray();
                AssetDatabase.CreateAsset(catalog,assetTemp+"/Catalog.asset");
                AssetDatabase.SaveAssets();

                var builds=new[]
                {
                    new AssetBundleBuild{assetBundleName="models.bundle",assetNames=animals.Values.Append(staticPrefab)
                        .Append(humPrefab).Select(AssetDatabase.GetAssetPath).Distinct().ToArray()},
                    new AssetBundleBuild{assetBundleName=UltraManifest.CatalogBundle,assetNames=new[]{assetTemp+"/Catalog.asset"},addressableNames=new[]{UltraManifest.CatalogAddress}}
                };
                var manifest=BuildPipeline.BuildAssetBundles(outDir,builds,BuildAssetBundleOptions.ChunkBasedCompression|BuildAssetBundleOptions.StrictMode,EditorUserBuildSettings.activeBuildTarget);
                Assert.That(manifest,Is.Not.Null);

                var entries=new[]{"models.bundle",UltraManifest.CatalogBundle}.Select(name=>
                {
                    string filePath=Path.Combine(outDir,name);
                    byte[] bytes=File.ReadAllBytes(filePath);
                    string sha;
                    using(var hasher=SHA256.Create())
                        sha=BitConverter.ToString(hasher.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
                    BuildPipeline.GetCRCForAssetBundle(filePath,out uint crc);
                    string deps=name==UltraManifest.CatalogBundle?"\"models.bundle\"":"";
                    return $"{{\"Name\":\"{name}\",\"Sha256\":\"{sha}\",\"Bytes\":{bytes.Length},\"Crc\":{crc},\"Dependencies\":[{deps}]}}";
                });
                string manifestJson=$"{{\"Schema\":1,\"UnityVersion\":\"{Application.unityVersion}\",\"Platform\":\"{UltraPackage.Platform}\",\"CatalogVersion\":\"{catalogVersion}\",\"Bundles\":[{string.Join(",",entries)}]}}";
                File.WriteAllText(Path.Combine(outDir,UltraManifest.FileName),manifestJson);
                return outDir;
            }
            finally
            {
                AssetDatabase.DeleteAsset(assetTemp);
                AssetDatabase.Refresh();
            }
#else
            return outDir;
#endif
        }

        [UnityTest]
        public IEnumerator StageHoldBlocksInputHoldsPercentBelow100AndShows100FrameBeforeConfirm()
        {
            string bundleDir=CreateSyntheticUltraBundleDirectory();
            GameHost.DiagnosticUltraDirectory=bundleDir;

            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            host.Settings.Quality=GraphicsPreset.High;
            host.ApplySettings(false);
            host.Ui.ShowSettingsTab(0);
            yield return null;

            var holdFiles=new TaskCompletionSource<bool>();
            var holdApplying=new TaskCompletionSource<bool>();
            var holdReady=new TaskCompletionSource<bool>();
            GameHost.DiagnosticStageHold=(reason,stage,ct)=>
            {
                if(stage==UltraLoadStage.Files&&!holdFiles.Task.IsCompleted)return holdFiles.Task;
                if(stage==UltraLoadStage.Applying&&!holdApplying.Task.IsCompleted)return holdApplying.Task;
                if(stage==UltraLoadStage.Ready&&!holdReady.Task.IsCompleted)return holdReady.Task;
                return Task.CompletedTask;
            };

            host.SelectGraphicsPreset(GraphicsPreset.Ultra);
            yield return null;
            Assert.That(host.ModalInputLocked,Is.True);
            Assert.That(host.Ui.Page,Is.EqualTo("graphicsChange"));
            Assert.That(host.LoadingPercent,Is.GreaterThan(0).And.LessThan(100));

            // Attempt background navigation & close hotkey simulation during held loading.
            host.Ui.Show("new");
            Assert.That(host.Ui.Page,Is.EqualTo("graphicsChange"));

            holdFiles.TrySetResult(true);
            double waitApp=Time.realtimeSinceStartupAsDouble+15;
            while(host.LoadingStage<UltraLoadStage.Applying&&Time.realtimeSinceStartupAsDouble<waitApp)yield return null;
            Assert.That(host.LoadingPercent,Is.GreaterThanOrEqualTo(82).And.LessThan(100));

            holdApplying.TrySetResult(true);
            double waitReadyHold=Time.realtimeSinceStartupAsDouble+15;
            while(host.LoadingPercent<99&&Time.realtimeSinceStartupAsDouble<waitReadyHold)yield return null;
            Assert.That(host.LoadingPercent,Is.EqualTo(99));
            Assert.That(host.GraphicsPreview,Is.False);

            holdReady.TrySetResult(true);
            bool saw100BeforePreview=false;
            for(int i=0;i<30&&host.GraphicsLoading;i++)
            {
                if(host.LoadingPercent==100&&!host.GraphicsPreview)saw100BeforePreview=true;
                yield return null;
            }
            Assert.That(saw100BeforePreview,Is.True);
            Assert.That(host.GraphicsPreview,Is.True);
            Assert.That(host.AppliedGraphicsPreset,Is.EqualTo(GraphicsPreset.Ultra));
            Assert.That(host.World.MenuDioramaCount,Is.EqualTo(6));
            Assert.That(host.World.UltraMenuDioramaCount,Is.EqualTo(6));
            Assert.That(host.World.VerifyUltraTargetReady(out _),Is.True);
        }

        [UnityTest]
        public IEnumerator MissingRequiredKeyAndBindingFailureRollBackCleanlyAndAllowRetry()
        {
            string bundleDir=CreateSyntheticUltraBundleDirectory();
            GameHost.DiagnosticUltraDirectory=bundleDir;

            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            host.Settings.Quality=GraphicsPreset.High;
            host.ApplySettings(false);
            host.Ui.ShowSettingsTab(0);
            yield return null;

            GameHost.DiagnosticMissingKeyOverride=k=>k=="vehicle.Truck.Body.Visible";
            host.SelectGraphicsPreset(GraphicsPreset.Ultra);
            double t=Time.realtimeSinceStartupAsDouble+15;
            while(host.GraphicsLoading&&Time.realtimeSinceStartupAsDouble<t)yield return null;
            yield return null;

            Assert.That(host.Settings.Quality,Is.EqualTo(GraphicsPreset.High));
            Assert.That(host.AppliedGraphicsPreset,Is.EqualTo(GraphicsPreset.High));
            Assert.That(host.GraphicsPresetFailure,Is.EqualTo("settings.ultraCorrupt"));
            Assert.That(host.CurrentPackageConsumerCount,Is.EqualTo(0));
            Assert.That(host.ModalInputLocked,Is.False);

            GameHost.DiagnosticMissingKeyOverride=null;
            WorldView.DiagnosticFailBinding=id=>id=="building.Warehouse.Default.Ready";
            host.SelectGraphicsPreset(GraphicsPreset.Ultra);
            t=Time.realtimeSinceStartupAsDouble+15;
            while(host.GraphicsLoading&&Time.realtimeSinceStartupAsDouble<t)yield return null;
            yield return null;

            Assert.That(host.AppliedGraphicsPreset,Is.EqualTo(GraphicsPreset.High));
            Assert.That(host.CurrentPackageConsumerCount,Is.EqualTo(0));
            WorldView.DiagnosticFailBinding=null;

            host.SelectGraphicsPreset(GraphicsPreset.Ultra);
            t=Time.realtimeSinceStartupAsDouble+15;
            while(host.GraphicsLoading&&Time.realtimeSinceStartupAsDouble<t)yield return null;
            Assert.That(host.GraphicsPreview,Is.True);
            host.ConfirmGraphics();
            yield return null;
            Assert.That(host.Settings.Quality,Is.EqualTo(GraphicsPreset.Ultra));
            Assert.That(host.World.UltraMenuDioramaCount,Is.EqualTo(6));
        }

        [UnityTest]
        public IEnumerator HeldEnterDoesNotTriggerButtonAfterModalUnlockAndNextPressWorks()
        {
            string bundleDir=CreateSyntheticUltraBundleDirectory();
            GameHost.DiagnosticUltraDirectory=bundleDir;

            var store=new SettingsStore(SettingsDir);
            store.Save(new HostSettings{Quality=GraphicsPreset.Ultra,PreviousQuality=GraphicsPreset.High});

            var hold=new TaskCompletionSource<bool>();
            GameHost.DiagnosticStageHold=(r,s,c)=>s==UltraLoadStage.Applying&&!hold.Task.IsCompleted?hold.Task:Task.CompletedTask;

            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            Assert.That(host.ModalInputLocked,Is.True);
            Assert.That(host.ModalOverlayLoading,Is.True);
            Assert.That(host.Ui.Page,Is.EqualTo("menu"));

            var bg=InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            var ed=InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            var kb=InputSystem.AddDevice<Keyboard>();
            try
            {
                // Hold Enter during non-cancellable startup loading unlock -> must NOT activate New/Continue upon unlock!
                InputSystem.QueueStateEvent(kb,new KeyboardState(Key.Enter));
                yield return null;
                hold.TrySetResult(true);
                double deadline=Time.realtimeSinceStartupAsDouble+15;
                while(host.ModalInputLocked&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
                yield return null;
                yield return null;
                Assert.That(host.ModalInputLocked,Is.False);
                Assert.That(host.Ui.Page,Is.EqualTo("menu"));
                Assert.That(host.Simulation,Is.Null);
                Assert.That(host.Ui.UnlockGuardActive,Is.True);

                // Release Enter -> guard clears and focus restores to menu!
                InputSystem.QueueStateEvent(kb,new KeyboardState());
                yield return null;
                yield return null;
                Assert.That(host.Ui.UnlockGuardActive,Is.False);
                Assert.That(EventSystem.current.currentSelectedGameObject,Is.Not.Null);

                // Independent confirmation / button invocation works cleanly.
                host.Ui.CurrentPanel.GetComponentsInChildren<Button>().Single(b=>b.name==host.L.Text("menu.new")).onClick.Invoke();
                yield return null;
                Assert.That(host.Ui.Page,Is.EqualTo("new"));
            }
            finally
            {
                InputSystem.RemoveDevice(kb);
                InputSystem.settings.backgroundBehavior=bg;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode=ed;
#endif
            }
        }

        [UnityTest]
        public IEnumerator ReturnToMainMenuKeepsSingleModalTransitionAcrossBootstrap()
        {
            string bundleDir=CreateSyntheticUltraBundleDirectory();
            GameHost.DiagnosticUltraDirectory=bundleDir;

            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            host.SelectGraphicsPreset(GraphicsPreset.Ultra);
            double t=Time.realtimeSinceStartupAsDouble+15;
            while(host.GraphicsLoading&&Time.realtimeSinceStartupAsDouble<t)yield return null;
            host.ConfirmGraphics();
            host.NewGame(20261101);
            yield return null;

            long prevOpId=-1;
            int maxPct=-1;
            bool sawBootstrapLocked=false;
            host.ReturnToMainMenu();
            double deadline=Time.realtimeSinceStartupAsDouble+20;
            while(Time.realtimeSinceStartupAsDouble<deadline)
            {
                if(UltraTransitionHost.Active!=null)
                {
                    if(prevOpId<0)prevOpId=UltraTransitionHost.Active.OperationId;
                    Assert.That(UltraTransitionHost.Active.OperationId,Is.EqualTo(prevOpId));
                    Assert.That(UltraTransitionHost.Active.Percent,Is.GreaterThanOrEqualTo(maxPct));
                    maxPct=UltraTransitionHost.Active.Percent;
                }
                var next=UnityEngine.Object.FindFirstObjectByType<GameHost>();
                if(next!=null&&next!=host)
                {
                    if(next.ModalInputLocked&&next.Ui?.Page=="menu")sawBootstrapLocked=true;
                    if(!next.ModalInputLocked&&next.World!=null&&next.Ui?.Page=="menu")
                    {
                        host=next;
                        break;
                    }
                }
                yield return null;
            }
            yield return null;
            Assert.That(sawBootstrapLocked,Is.True);
            Assert.That(host.AppliedGraphicsPreset,Is.EqualTo(GraphicsPreset.Ultra));
            Assert.That(host.World.MenuDioramaCount,Is.EqualTo(6));
            Assert.That(host.World.UltraMenuDioramaCount,Is.EqualTo(6));
            Assert.That(host.World.VerifyUltraTargetReady(out _),Is.True);
        }

        [UnityTest]
        public IEnumerator StartupCheckContinueRebuildAndGamepadInputStayLockedAndWorkersExpeditionRender()
        {
            string bundleDir=CreateSyntheticUltraBundleDirectory();
            GameHost.DiagnosticUltraDirectory=bundleDir;

            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();

            var hold=new TaskCompletionSource<bool>();
            GameHost.DiagnosticStageHold=(r,s,c)=>s==UltraLoadStage.Applying&&!hold.Task.IsCompleted?hold.Task:Task.CompletedTask;

            // Switch to Ultra via UI first so Settings can save Ultra cleanly for startup restore test.
            host.SelectGraphicsPreset(GraphicsPreset.Ultra);
            yield return null;
            Assert.That(host.ModalInputLocked,Is.True);

            var bg=InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            var ed=InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            var pad=InputSystem.AddDevice<Gamepad>();
            var mouse=InputSystem.AddDevice<Mouse>();
            try
            {
                // During modal loading, camera is blocked and gamepad/mouse buttons don't change UI page.
                Assert.That(host.CameraController.InputBlocked,Is.True);
                InputSystem.QueueStateEvent(pad,new UnityEngine.InputSystem.LowLevel.GamepadState{buttons=1u<<(int)UnityEngine.InputSystem.LowLevel.GamepadButton.South});
                InputSystem.QueueStateEvent(mouse,new UnityEngine.InputSystem.LowLevel.MouseState{buttons=1});
                yield return null;
                Assert.That(host.Ui.Page,Is.EqualTo("graphicsChange"));
                InputSystem.QueueStateEvent(pad,new UnityEngine.InputSystem.LowLevel.GamepadState());
                InputSystem.QueueStateEvent(mouse,new UnityEngine.InputSystem.LowLevel.MouseState());

                hold.TrySetResult(true);
                double t=Time.realtimeSinceStartupAsDouble+15;
                while(host.GraphicsLoading&&Time.realtimeSinceStartupAsDouble<t)yield return null;
                host.ConfirmGraphics();
                yield return null;
                GameHost.DiagnosticStageHold=null;

                // Simulate CheckContinue menu rebuild under active WorldTransition lock.
                host.Ui.Show("menu");
                yield return null;
                var startHold=new TaskCompletionSource<bool>();
                GameHost.DiagnosticStageHold=(r,s,c)=>s==UltraLoadStage.Applying&&!startHold.Task.IsCompleted?startHold.Task:Task.CompletedTask;
                host.StartNewContractFromUi(20261101,IndustryDifficulty.Normal);
                yield return null;
                Assert.That(host.ModalOverlayLoading,Is.True);
                host.Ui.ReloadPage(); // Must NOT steal focus to background menu!
                yield return null;
                Assert.That(EventSystem.current.currentSelectedGameObject,Is.Null);
                var keyboard=InputSystem.AddDevice<Keyboard>();
                try
                {
                    var target=host.CameraController.Target;
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Home));
                    yield return null;
                    Assert.That(host.CameraController.Target,Is.EqualTo(target));
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                    yield return null;
                }
                finally{InputSystem.RemoveDevice(keyboard);}
                startHold.TrySetResult(true);
                t=Time.realtimeSinceStartupAsDouble+15;
                while((host.IoBusy||host.ModalInputLocked)&&Time.realtimeSinceStartupAsDouble<t)yield return null;
                yield return null;

                // Advance live expedition to tick 65 -> both StarterReservedIds[16]/[18] & active workers bind cleanly!
                host.SetSpeed(0);
                for(int i=0;i<70;i++)host.Simulation.Step(true);
                host.RefreshState();
                host.World.Present(host.State,true);
                yield return null;

                var visuals=host.World.UltraBoundVisuals();
                Assert.That(visuals.ContainsKey("vehicle.Truck.Body.Visible"),Is.True);
                Assert.That(visuals.ContainsKey("vehicle.Machine.Body.Visible"),Is.True);
                Assert.That(host.World.VerifyUltraTargetReady(out string err),Is.True,err);
            }
            finally
            {
                InputSystem.RemoveDevice(pad);
                InputSystem.RemoveDevice(mouse);
                InputSystem.settings.backgroundBehavior=bg;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode=ed;
#endif
            }
        }
    }
}
