#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    internal sealed class UltraLoadingAudit : MonoBehaviour
    {
        private const double LoadAuditSeconds=180;
        private string output;
        private bool aborted;

        internal void Initialize(GameHost initialHost,string outputDir,string[] args)
        {
            DontDestroyOnLoad(gameObject);
            output=outputDir;
            Application.logMessageReceived+=OnLog;
            StartCoroutine(args.Contains("--m0-loading-cold")?RunColdStartupAudit(initialHost):RunFullLoadingAudit(initialHost));
        }

        private void OnLog(string message,string stack,LogType type)
        {
            if(aborted||(type!=LogType.Exception&&type!=LogType.Error))return;
            aborted=true;
            try
            {
                Directory.CreateDirectory(output);
                File.WriteAllText(Path.Combine(output,"runtime-error.txt"),message+"\n"+stack);
            }
            catch{}
            var host=ActiveHost();
            if(host!=null)host.HarnessMode=true;
            Application.Quit(1);
        }

        private void OnDestroy()
        {
            Application.logMessageReceived-=OnLog;
            GameHost.DiagnosticStageHold=null;
            GameHost.DiagnosticSupportsApi=null;
            GameHost.DiagnosticWriteSettingsError=null;
            GameHost.DiagnosticMissingKeyOverride=null;
            WorldView.DiagnosticFailBinding=null;
        }

        private static GameHost ActiveHost()=>FindFirstObjectByType<GameHost>();

        private static Button FindButtonByName(GameHost host,string key)=>
            host.Ui.CurrentPanel!=null
                ?host.Ui.CurrentPanel.GetComponentsInChildren<Button>(true)
                    .FirstOrDefault(b=>b.name==host.L.Text(key))
                :null;

        private IEnumerator RunColdStartupAudit(GameHost host)
        {
            var blockedClickAttempts=0;
            bool unlockedClean=false;
            string pageDuringLoad=null;
            bool menuLockedAtStart=host.ModalInputLocked&&host.ModalOverlayLoading;

            var holdRelease=new TaskCompletionSource<bool>();
            if(host.ModalInputLocked)
            {
                GameHost.DiagnosticStageHold=(reason,stage,ct)=>stage==UltraLoadStage.Ready?holdRelease.Task:Task.CompletedTask;
                yield return null;
                pageDuringLoad=host.Ui.Page;
                yield return UltraGraphicsAuditShot(output,"cold-loading-modal");
                foreach(var key in new[]{"menu.new","menu.load","menu.continue","nav.settings","ui.help","menu.credits","menu.exit"})
                {
                    var button=FindButtonByName(host,key);
                    if(button==null)continue;
                    button.onClick.Invoke();
                    if(host.Ui.Page==pageDuringLoad&&!host.IoBusy&&host.Simulation==null)blockedClickAttempts++;
                }
                holdRelease.TrySetResult(true);
            }
            GameHost.DiagnosticStageHold=null;

            double deadline=Time.realtimeSinceStartupAsDouble+LoadAuditSeconds;
            while(host.ModalInputLocked&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
            yield return null;

            bool noConfirmPrompt=!host.GraphicsPreview&&host.Ui.Page=="menu";
            string dErr=null;
            bool dioramaOk=host.World!=null&&host.World.MenuDioramaCount==6&&
                host.World.UltraMenuDioramaCount==6&&host.World.VerifyUltraTargetReady(out dErr);
            unlockedClean=!host.ModalInputLocked&&host.AppliedGraphicsPreset==GraphicsPreset.Ultra&&
                host.Settings.Quality==GraphicsPreset.Ultra&&EventSystem.current?.currentSelectedGameObject!=null;
            yield return UltraGraphicsAuditShot(output,"cold-first-unlocked-menu");

            bool passed=menuLockedAtStart&&pageDuringLoad=="menu"&&blockedClickAttempts>=6&&
                noConfirmPrompt&&dioramaOk&&unlockedClean;
            File.WriteAllText(Path.Combine(output,"cold-ultra-startup.json"),SystemJson.Write(new
            {
                passed,build=host.Content.BuildId,catalogVersion=host.CurrentCatalogVersion,
                menuLockedAtStart,pageDuringLoad,blockedClickAttempts,noConfirmPrompt,dioramaOk,dioramaError=dErr,
                unlockedClean,applied=host.AppliedGraphicsPreset.ToString(),saved=host.Settings.Quality.ToString(),
                historyCount=UltraTransitionHost.History.Count,harborModels=host.World?.RenderableUltraHarborModels(),
                loading=host.ModalInputLocked,percent=host.LoadingPercent,stage=host.LoadingStage.ToString(),
                failure=host.GraphicsPresetFailure,
                api=SystemInfo.graphicsDeviceType.ToString(),width=Screen.width,height=Screen.height
            }));
            host.HarnessMode=true;
            Application.Quit(passed?0:1);
        }

        private IEnumerator RunFullLoadingAudit(GameHost host)
        {
            while(host.ModalInputLocked)yield return null;
            if(host.AppliedGraphicsPreset==GraphicsPreset.Ultra||host.Settings.Quality==GraphicsPreset.Ultra)
            {
                host.SelectGraphicsPreset(GraphicsPreset.High);
                if(host.GraphicsPreview)host.ConfirmGraphics();
                yield return null;
            }
            else
            {
                host.Settings.Quality=GraphicsPreset.High;
                host.ApplySettings(false);
            }
            UltraTransitionHost.History.Clear();
            host.Settings.HideTutorial=true;
            host.Ui.ClearNotifications();
            yield return null;

            yield return UltraGraphicsAuditShot(output,"menu-high-diorama");
            var highDiorama=host.World.InspectMenuDiorama();

            // UT-01: Cancel at the end of file verification, then confirm a fresh attempt.
            host.Ui.ShowSettingsTab(GameUi.GraphicsTab);
            yield return null;

            var holdApplying=new TaskCompletionSource<bool>();
            var holdReady=new TaskCompletionSource<bool>();
            var holdFiles=new TaskCompletionSource<bool>();
            GameHost.DiagnosticStageHold=(reason,stage,ct)=>stage==UltraLoadStage.Files?holdFiles.Task:Task.CompletedTask;

            yield return ChooseUltraDropdown(host);
            double fileDeadline=Time.realtimeSinceStartupAsDouble+LoadAuditSeconds;
            while(host.GraphicsLoading&&host.LoadingPercent<38&&Time.realtimeSinceStartupAsDouble<fileDeadline)yield return null;

            bool manualLockedWhileApplying=host.ModalInputLocked&&host.GraphicsCanCancel;
            int heldPercent=host.LoadingPercent;
            bool heldBelow100=host.LoadingStage==UltraLoadStage.Files&&heldPercent==38;
            bool backgroundCloseBlocked=true;
            host.Ui.Show("menu"); // Attempted background switch must be rejected.
            backgroundCloseBlocked&=host.Ui.Page=="graphicsChange";
            yield return new WaitForSecondsRealtime(.22f);
            heldBelow100&=host.LoadingPercent==heldPercent;
            yield return UltraGraphicsAuditShot(output,"modal-manual-loading");

            // Test Cancel during held loading -> cleanly rolls back and lets us retry cleanly.
            host.CancelGraphics(true);
            holdFiles.TrySetResult(true);
            double waitCancel=Time.realtimeSinceStartupAsDouble+LoadAuditSeconds;
            while(host.GraphicsLoading&&Time.realtimeSinceStartupAsDouble<waitCancel)yield return null;
            yield return null;
            bool manualCancelOk=!host.GraphicsLoading&&!host.ModalInputLocked&&
                host.AppliedGraphicsPreset==GraphicsPreset.High&&host.Ui.Page=="settings";

            // Now full manual switch with 100% frame hold check before 15s countdown.
            GameHost.DiagnosticStageHold=(reason,stage,ct)=>
            {
                if(stage==UltraLoadStage.Applying)return holdApplying.Task;
                if(stage==UltraLoadStage.Ready)return holdReady.Task;
                return Task.CompletedTask;
            };
            yield return ChooseUltraDropdown(host);
            yield return null;
            holdApplying.TrySetResult(true);
            double waitReady=Time.realtimeSinceStartupAsDouble+LoadAuditSeconds;
            while(host.GraphicsLoading&&host.LoadingPercent<99&&Time.realtimeSinceStartupAsDouble<waitReady)yield return null;
            yield return null;
            bool below100AtReadyHold=host.GraphicsLoading&&host.LoadingPercent==99&&!host.GraphicsPreview;
            holdReady.TrySetResult(true);

            int observed100FramePercent=-1;
            double waitPreview=Time.realtimeSinceStartupAsDouble+LoadAuditSeconds;
            while(host.GraphicsLoading&&Time.realtimeSinceStartupAsDouble<waitPreview)
            {
                if(host.LoadingPercent==100&&observed100FramePercent<0)
                {
                    observed100FramePercent=host.LoadingPercent;
                    yield return UltraGraphicsAuditShot(output,"modal-manual-100",immediate:true);
                }
                yield return null;
            }
            bool previewOpened=host.GraphicsPreview&&host.AppliedGraphicsPreset==GraphicsPreset.Ultra;
            yield return new WaitForSecondsRealtime(.22f);
            yield return UltraGraphicsAuditShot(output,"menu-ultra-diorama");
            var ultraDiorama=host.World.InspectMenuDiorama();
            bool diorama6Of6=ultraDiorama.Length==6&&ultraDiorama.All(d=>d.BoundVisualId==d.ExpectedVisualId&&d.Active&&d.Renderable);
            FindButtonByName(host,"display.keep")?.onClick.Invoke();
            yield return null;
            bool manualConfirmed=host.Settings.Quality==GraphicsPreset.Ultra&&!host.GraphicsPreview;

            GameHost.DiagnosticStageHold=null;

            // Test write-error rollback on preview switch Ultra -> High -> Keep.
            host.Ui.ShowSettingsTab(GameUi.GraphicsTab);
            yield return null;
            GameHost.DiagnosticWriteSettingsError=Reason.SaveWriteFailed;
            host.SelectGraphicsPreset(GraphicsPreset.High);
            yield return null;
            host.ConfirmGraphics();
            yield return null;
            bool writeErrorRolledBack=host.Settings.Quality==GraphicsPreset.Ultra&&
                host.AppliedGraphicsPreset==GraphicsPreset.Ultra&&
                host.GraphicsPresetFailure=="reason.SaveWriteFailed";
            GameHost.DiagnosticWriteSettingsError=null;
            host.Ui.ClearNotifications();

            // UT-04: Start New Contract through UI while Ultra active + StarterReservedIds expedition check.
            host.Ui.Show("new");
            yield return null;
            var seed=host.Ui.CurrentPanel?.GetComponentInChildren<TMP_InputField>();
            if(seed==null)throw new InvalidOperationException("Ultra loading audit did not open the contract seed field");
            seed.text="20261101";
            var startBtn=FindButtonByName(host,"new.start");
            startBtn?.onClick.Invoke();
            startBtn?.onClick.Invoke(); // Duplicate click must be ignored!
            double waitStart=Time.realtimeSinceStartupAsDouble+LoadAuditSeconds;
            while((host.IoBusy||host.ModalInputLocked)&&Time.realtimeSinceStartupAsDouble<waitStart)yield return null;
            yield return null;
            bool newContractOk=host.Simulation!=null&&host.Ui.Page==""&&host.World.VerifyUltraTargetReady(out _);
            if(!newContractOk)throw new InvalidOperationException("Ultra loading audit did not start a ready contract");
            host.SetSpeed(0);
            yield return UltraGraphicsAuditShot(output,"new-contract-first-frame");

            // Advance a paused contract past the expedition spawn at a reproducible absolute tick.
            while(host.Simulation.CurrentTick<70)host.Simulation.Step(true);
            host.RefreshState();
            host.World.Present(host.State,true);
            host.CameraController.Distance=28;
            host.CameraController.SnapTo(host.World.LocalPoint(new Vector3(host.State.ExpeditionProgress/1000f,2,63f)));
            yield return null;
            var expBindings=host.World.UltraBoundVisuals();
            bool expeditionVehiclesOk=expBindings.ContainsKey("vehicle.Truck.Body.Visible")&&
                expBindings.ContainsKey("vehicle.Machine.Body.Visible")&&
                host.World.VerifyUltraTargetReady(out _);
            yield return UltraGraphicsAuditShot(output,"expedition-vehicles-ultra");

            // UT-04: Keep distinguishable primary and backup saves, then load each through the UI.
            var backupHash=CanonicalStateWriter.Hex(host.Simulation.ComputeLogicalHash());
            host.Save("quick");
            while(host.IoBusy)yield return null;
            host.Simulation.Step(true);
            host.RefreshState();
            host.Save("quick");
            while(host.IoBusy)yield return null;
            var expectedHash=CanonicalStateWriter.Hex(host.Simulation.ComputeLogicalHash());
            host.Ui.Show("save");
            yield return null;
            FindButtonByName(host,"save.backup")?.onClick.Invoke();
            yield return WaitForControls(host,"backup slot");
            bool loadBackupOk=host.Simulation!=null&&backupHash!=expectedHash&&
                CanonicalStateWriter.Hex(host.Simulation.ComputeLogicalHash())==backupHash&&
                host.AppliedGraphicsPreset==GraphicsPreset.Ultra&&host.World.VerifyUltraTargetReady(out _);
            host.Ui.Show("save");
            yield return null;
            FindButtonByName(host,"save.load")?.onClick.Invoke();
            yield return WaitForControls(host,"primary slot");
            bool loadPrimaryOk=CanonicalStateWriter.Hex(host.Simulation.ComputeLogicalHash())==expectedHash&&
                host.AppliedGraphicsPreset==GraphicsPreset.Ultra&&host.World.VerifyUltraTargetReady(out _);

            // UT-02: Let the Ultra preview expire with a paused, loaded game.
            host.SelectGraphicsPreset(GraphicsPreset.High);
            host.ConfirmGraphics();
            yield return null;
            yield return ChooseUltraDropdown(host);
            double waitGamePreview=Time.realtimeSinceStartupAsDouble+LoadAuditSeconds;
            while(host.GraphicsLoading&&Time.realtimeSinceStartupAsDouble<waitGamePreview)yield return null;
            bool gamePreview=host.GraphicsPreview&&host.AppliedGraphicsPreset==GraphicsPreset.Ultra;
            if(!gamePreview)
                throw new InvalidOperationException($"Ultra loading audit did not reach gameplay preview, stage {host.LoadingStage}, percent {host.LoadingPercent}, failure '{host.GraphicsPresetFailure}'");
            double waitTimeout=Time.realtimeSinceStartupAsDouble+20;
            while(host.GraphicsPreview&&Time.realtimeSinceStartupAsDouble<waitTimeout)yield return null;
            bool gameTimeoutRolledBack=gamePreview&&!host.GraphicsPreview&&host.AppliedGraphicsPreset==GraphicsPreset.High&&
                host.GraphicsPresetFailure=="settings.graphicsTimeout"&&host.CurrentPackageConsumerCount==0&&
                CanonicalStateWriter.Hex(host.Simulation.ComputeLogicalHash())==expectedHash;
            yield return ChooseUltraDropdown(host);
            double waitGameRetry=Time.realtimeSinceStartupAsDouble+LoadAuditSeconds;
            while(host.GraphicsLoading&&Time.realtimeSinceStartupAsDouble<waitGameRetry)yield return null;
            host.ConfirmGraphics();
            bool gameRetryOk=host.Settings.Quality==GraphicsPreset.Ultra&&
                CanonicalStateWriter.Hex(host.Simulation.ComputeLogicalHash())==expectedHash;

            // UT-05 & UT-10: ReturnToMainMenu via Bootstrap x3 + Ultra -> High -> Ultra cycles x3!
            bool returnToMenuOk=true;
            bool continueOk=false;
            for(int cycle=0;cycle<3;cycle++)
            {
                yield return WaitForControls(host,"exit to menu");
                host.Ui.RequestExit(true);
                yield return null;
                var exit=FindButtonByName(host,cycle==0?"quit.save":"quit.discard");
                if(host.Ui.Page!="leave"||exit==null||!exit.interactable)
                    throw new InvalidOperationException($"Ultra loading audit did not open the exit choice in cycle {cycle}, page '{host.Ui.Page}'");
                exit.onClick.Invoke();

                bool sawTransition=false;
                bool sawBootstrapUnderModal=false;
                int prevPct=-1;
                bool monotonic=true;
                double waitMenu=Time.realtimeSinceStartupAsDouble+LoadAuditSeconds;
                while(Time.realtimeSinceStartupAsDouble<waitMenu)
                {
                    if(UltraTransitionHost.Active!=null)
                    {
                        sawTransition=true;
                        int p=UltraTransitionHost.Active.Percent;
                        if(p<prevPct)monotonic=false;
                        prevPct=p;
                    }
                    var current=ActiveHost();
                    if(current!=null&&current!=host)
                    {
                        if(current.ModalInputLocked&&current.Ui!=null&&current.Ui.Page=="menu")
                            sawBootstrapUnderModal=true;
                        if(!current.ModalInputLocked&&current.World!=null&&current.Ui!=null&&current.Ui.Page=="menu")
                        {
                            host=current;
                            break;
                        }
                    }
                    yield return null;
                }
                yield return null;
                if(host==null||host.Ui.Page!="menu"||host.Simulation!=null)
                    throw new InvalidOperationException($"Ultra loading audit did not reach main menu in cycle {cycle}, page '{host?.Ui?.Page}'");
                if(cycle==0)yield return UltraGraphicsAuditShot(output,"return-bootstrap-unlocked");
                bool cycleDiorama=host.World!=null&&host.World.MenuDioramaCount==6&&
                    host.World.UltraMenuDioramaCount==6&&host.World.VerifyUltraTargetReady(out _);
                returnToMenuOk&=sawTransition&&sawBootstrapUnderModal&&monotonic&&cycleDiorama&&!host.ModalInputLocked;

                // Toggle Ultra -> High -> Ultra on menu diorama cleanly.
                host.SelectGraphicsPreset(GraphicsPreset.High);
                host.ConfirmGraphics();
                yield return null;
                bool highRestored=host.AppliedGraphicsPreset==GraphicsPreset.High&&host.World.UltraMenuDioramaCount==0&&
                    host.CurrentPackageConsumerCount==0;
                returnToMenuOk&=highRestored;

                host.Ui.ShowSettingsTab(GameUi.GraphicsTab);
                yield return null;
                yield return ChooseUltraDropdown(host);
                yield return WaitForControls(host,"restore Ultra in main menu");
                var keep=FindButtonByName(host,"display.keep");
                if(keep==null||!keep.interactable)
                    throw new InvalidOperationException($"Ultra loading audit did not reach the menu preview in cycle {cycle}, page '{host.Ui.Page}'");
                keep.onClick.Invoke();
                yield return null;
                returnToMenuOk&=host.Settings.Quality==GraphicsPreset.Ultra&&host.World.UltraMenuDioramaCount==6;

                if(cycle<2)
                {
                    if(cycle==0)
                    {
                        host.Ui.Show("menu");
                        var waitContinue=Time.realtimeSinceStartupAsDouble+LoadAuditSeconds;
                        while(!host.CanContinue&&Time.realtimeSinceStartupAsDouble<waitContinue)yield return null;
                        yield return null;
                        FindButtonByName(host,"menu.continue")?.onClick.Invoke();
                    }
                    else
                    {
                        host.Ui.Show("new");
                        yield return null;
                        FindButtonByName(host,"new.start")?.onClick.Invoke();
                    }
                    double ws=Time.realtimeSinceStartupAsDouble+LoadAuditSeconds;
                    while((host.IoBusy||host.ModalInputLocked)&&Time.realtimeSinceStartupAsDouble<ws)yield return null;
                    yield return null;
                    if(cycle==0)
                        continueOk=host.Simulation!=null&&host.World.VerifyUltraTargetReady(out _)&&
                            CanonicalStateWriter.Hex(host.Simulation.ComputeLogicalHash())==expectedHash;
                }
            }

            // UT-07: Negative missing required key override in-place rollback check!
            host.SelectGraphicsPreset(GraphicsPreset.High);
            host.ConfirmGraphics();
            yield return null;
            GameHost.DiagnosticMissingKeyOverride=key=>key==WildlifeRig.Crow;
            host.Ui.ShowSettingsTab(GameUi.GraphicsTab);
            yield return null;
            yield return ChooseUltraDropdown(host);
            double waitFail=Time.realtimeSinceStartupAsDouble+LoadAuditSeconds;
            while(host.GraphicsLoading&&Time.realtimeSinceStartupAsDouble<waitFail)yield return null;
            yield return null;
            bool missingKeyRolledBack=host.Settings.Quality==GraphicsPreset.High&&
                host.AppliedGraphicsPreset==GraphicsPreset.High&&
                host.GraphicsPresetFailure=="settings.ultraCorrupt"&&
                host.CurrentPackageConsumerCount==0;
            GameHost.DiagnosticMissingKeyOverride=null;

            // UT-07: Unsupported API rollback + Retry recovery.
            GameHost.DiagnosticSupportsApi=false;
            yield return ChooseUltraDropdown(host);
            yield return null;
            bool apiRejected=host.GraphicsPresetFailure=="settings.ultraApiUnsupported"&&
                host.AppliedGraphicsPreset==GraphicsPreset.High;
            GameHost.DiagnosticSupportsApi=null;

            // Verify retry after fixing negative states succeeds!
            yield return ChooseUltraDropdown(host);
            double waitRetry=Time.realtimeSinceStartupAsDouble+LoadAuditSeconds;
            while(host.GraphicsLoading&&Time.realtimeSinceStartupAsDouble<waitRetry)yield return null;
            FindButtonByName(host,"display.keep")?.onClick.Invoke();
            yield return null;
            bool retrySucceeded=host.Settings.Quality==GraphicsPreset.Ultra&&host.World.UltraMenuDioramaCount==6;

            // Switch RU/EN cleanly under menu Ultra.
            host.SetLanguage("en");
            host.Ui.Show("menu");
            yield return UltraGraphicsAuditShot(output,"menu-ultra-en");
            host.SetLanguage("ru");
            yield return null;
            yield return UltraGraphicsAuditShot(output,"menu-ultra-ru");

            // Test same-pose High vs Ultra worker comparison on IndustryLoadScenario.
            var workerSim=IndustryLoadScenario.Create(PresetCatalog.Get(EventRules.LoadPreset));
            host.InstallSimulation(workerSim);
            host.SetSpeed(0);
            host.Ui.Close();
            yield return null;
            var workersBefore=host.World.InspectUltraPeople();
            var activeWorker=host.State.Workers.FirstOrDefault(w=>workersBefore.Any(info=>info.Id==w.Id&&info.OwnerActive&&info.Renderable));
            if(activeWorker!=null)
            {
                host.CameraController.Target=host.World.Position(activeWorker.Motion.Cell);
                host.CameraController.Distance=14;
                host.CameraController.Yaw=host.World.InitialYaw-30;
                host.CameraController.Snap();
            }
            yield return UltraGraphicsAuditShot(output,"workers-ultra-same-pose");
            host.SelectGraphicsPreset(GraphicsPreset.High);
            yield return UltraGraphicsAuditShot(output,"workers-high-same-pose");
            host.CancelGraphics(false);
            host.Ui.Close();
            yield return null;
            bool workersOk=activeWorker!=null&&workersBefore.All(p=>!p.OwnerActive||
                (p.InstanceActive&&p.Renderable&&p.ExpectedVisualId==p.ActualVisualId&&p.NullBones==0&&p.LodCount>=3));

            // Use one presentation snapshot and camera for the passenger comparison.
            var passengerState=workerSim.Capture().State;
            var camp=passengerState.Buildings.First(b=>b.Kind==BuildingKind.Camp);
            var house=passengerState.Buildings.First(b=>b.Kind==BuildingKind.Residence&&b.Stage==Stage.Ready);
            passengerState.Town.Passengers.Add(new PassengerGroup
            {
                Id=passengerState.NextId++,
                HouseId=house.Id,
                Stage=PassengerStage.Walking,
                Slots=new List<int>{0,1,2},
                Motion=new VectorLogistics.Core.Motion{Cell=camp.Access}
            });
            host.World.ManualPresentation=true;
            host.World.Present(passengerState,true);
            host.CameraController.Target=host.World.Position(camp.Access);
            host.CameraController.Distance=26;
            host.CameraController.Snap();
            yield return UltraGraphicsAuditShot(output,"passengers-ultra-same-pose");
            var ultraPassengers=host.World.InspectUltraPeople().Where(p=>p.Source=="townProxyIds").OrderBy(p=>p.Id).ToArray();
            host.SelectGraphicsPreset(GraphicsPreset.High);
            yield return UltraGraphicsAuditShot(output,"passengers-high-same-pose");
            var highPassengers=host.World.InspectUltraPeople().Where(p=>p.Source=="townProxyIds").OrderBy(p=>p.Id).ToArray();
            bool passengersOk=host.AppliedGraphicsPreset==GraphicsPreset.High&&ultraPassengers.Length==3&&highPassengers.All(p=>p.OwnerActive)&&
                highPassengers.Select(p=>p.Id).SequenceEqual(ultraPassengers.Select(p=>p.Id))&&
                ultraPassengers.All(p=>p.OwnerActive&&p.InstanceActive&&p.Renderable&&p.LodCount>=3&&
                    p.NullBones==0&&p.ExpectedVisualId==p.ActualVisualId);
            host.CancelGraphics(false);

            // Exercise an apply failure on a world transition after successful catalog validation.
            string ultraCatalogVersion=host.CurrentCatalogVersion;
            WorldView.DiagnosticFailBinding=key=>key=="vehicle.Truck.Body.Visible";
            int beforeFailedLoad=UltraTransitionHost.History.Count;
            host.Load("quick");
            while(host.IoBusy||host.ModalInputLocked)yield return null;
            WorldView.DiagnosticFailBinding=null;
            var failedLoad=UltraTransitionHost.History.Skip(beforeFailedLoad).ToArray();
            bool worldApplyRolledBack=failedLoad.Any(e=>e.Outcome=="RecoveredFallback")&&
                failedLoad.All(e=>e.Percent<100)&&host.AppliedGraphicsPreset==GraphicsPreset.High&&
                host.CurrentPackageConsumerCount==0&&host.GraphicsPresetFailure=="settings.ultraCorrupt"&&
                CanonicalStateWriter.Hex(host.Simulation.ComputeLogicalHash())==expectedHash;

            bool historyMonotonic=VerifyTransitionHistoryMonotonic();
            bool passed=manualLockedWhileApplying&&heldBelow100&&backgroundCloseBlocked&&manualCancelOk&&
                below100AtReadyHold&&observed100FramePercent==100&&previewOpened&&diorama6Of6&&manualConfirmed&&
                writeErrorRolledBack&&newContractOk&&expeditionVehiclesOk&&loadBackupOk&&loadPrimaryOk&&continueOk&&
                gameTimeoutRolledBack&&gameRetryOk&&returnToMenuOk&&worldApplyRolledBack&&
                missingKeyRolledBack&&apiRejected&&retrySucceeded&&workersOk&&passengersOk&&historyMonotonic;

            File.WriteAllText(Path.Combine(output,"ultra-loading-audit.json"),SystemJson.Write(new
            {
                passed,build=host.Content.BuildId,catalogVersion=ultraCatalogVersion,
                manualLockedWhileApplying,heldPercent,heldBelow100,backgroundCloseBlocked,manualCancelOk,
                below100AtReadyHold,observed100FramePercent,previewOpened,diorama6Of6,manualConfirmed,
                writeErrorRolledBack,newContractOk,expeditionVehiclesOk,workersOk,loadBackupOk,loadPrimaryOk,continueOk,
                gameTimeoutRolledBack,gameRetryOk,returnToMenuOk,worldApplyRolledBack,
                missingKeyRolledBack,apiRejected,retrySucceeded,passengersOk,historyMonotonic,
                consumerCount=host.CurrentPackageConsumerCount,
                highDiorama=highDiorama.Select(d=>new{d.Index,d.Kind,plot=$"{d.Plot.X},{d.Plot.Y}",d.ExpectedVisualId,d.BoundVisualId}).ToArray(),
                ultraDiorama=ultraDiorama.Select(d=>new{d.Index,d.Kind,plot=$"{d.Plot.X},{d.Plot.Y}",d.ExpectedVisualId,d.BoundVisualId,d.Active,d.Renderable}).ToArray(),
                workersM0=workersBefore.Select(w=>new{w.Id,w.Source,w.Presence,w.Task,w.ExpectedVisualId,w.ActualVisualId,w.OwnerActive,w.InstanceActive,w.Renderable,w.LodCount,w.NullBones,w.RendererCount,bounds=new{w.BoundsSize.x,w.BoundsSize.y,w.BoundsSize.z},w.RootBone}).ToArray(),
                passengers=ultraPassengers.Select(p=>new{p.Id,p.ExpectedVisualId,p.ActualVisualId,p.OwnerActive,p.Renderable,p.LodCount,p.NullBones}).ToArray(),
                history=UltraTransitionHost.History.Select(h=>new{h.OperationId,h.Reason,h.Stage,h.Percent,h.ModalLocked,h.Scene,h.RequestedPreset,h.AppliedPreset,h.Outcome,h.CatalogVersion,h.ElapsedMs,h.Detail}).ToArray(),
                api=SystemInfo.graphicsDeviceType.ToString(),width=Screen.width,height=Screen.height
            }));
            host.HarnessMode=true;
            Application.Quit(passed?0:1);
        }

        private static bool VerifyTransitionHistoryMonotonic()
        {
            var lastByOp=new Dictionary<long,int>();
            foreach(var item in UltraTransitionHost.History)
            {
                if(item.Percent<0||item.Percent>100)return false;
                if(lastByOp.TryGetValue(item.OperationId,out int prev)&&item.Percent<prev)return false;
                lastByOp[item.OperationId]=item.Percent;
            }
            return lastByOp.Count>0;
        }

        private static IEnumerator ChooseUltraDropdown(GameHost host)
        {
            yield return WaitForControls(host,"open quality settings");
            host.Ui.ShowSettingsTab(GameUi.GraphicsTab);
            yield return null;
            var panel=host.Ui.CurrentPanel;
            var dropdown=panel!=null?panel.GetComponentsInChildren<TMP_Dropdown>(true)
                .SingleOrDefault(item=>item.options.Any(option=>option.text==host.L.Text("settings.ultra"))):null;
            if(dropdown==null||!dropdown.interactable)
                throw new InvalidOperationException($"Ultra loading audit expected an enabled quality selection, page '{host.Ui.Page}', loading {host.ModalInputLocked}");
            dropdown.value=(int)GraphicsPreset.Ultra;
        }

        private static IEnumerator WaitForControls(GameHost host,string step)
        {
            double deadline=Time.realtimeSinceStartupAsDouble+LoadAuditSeconds;
            while(host.IoBusy||host.ModalInputLocked||host.Ui.UnlockGuardActive)
            {
                if(Time.realtimeSinceStartupAsDouble>=deadline)
                    throw new InvalidOperationException($"Ultra loading audit timed out at {step}, page '{host.Ui.Page}'");
                yield return null;
            }
        }

        private static IEnumerator UltraGraphicsAuditShot(string outputDir,string file,bool immediate=false)
        {
            if(!immediate)yield return null;
            var camera=Camera.main;
            if(camera==null)yield break;
            int width=Mathf.Max(1280,Screen.width),height=Mathf.Max(720,Screen.height);
            var canvasStates=new List<(Canvas Canvas,RenderMode Mode,Camera WorldCam,float Plane,CanvasScaler Scaler,CanvasScaler.ScaleMode ScaleMode,float ScaleFactor)>();
            foreach(var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                var scaler=canvas.GetComponent<CanvasScaler>();
                canvasStates.Add((canvas,canvas.renderMode,canvas.worldCamera,canvas.planeDistance,scaler,
                    scaler!=null?scaler.uiScaleMode:CanvasScaler.ScaleMode.ScaleWithScreenSize,scaler!=null?scaler.scaleFactor:1));
                canvas.renderMode=RenderMode.ScreenSpaceCamera;
                canvas.worldCamera=camera;
                canvas.planeDistance=.5f;
                if(scaler!=null){scaler.uiScaleMode=CanvasScaler.ScaleMode.ConstantPixelSize;scaler.scaleFactor=height/720f;}
            }
            Canvas.ForceUpdateCanvases();
            var rt=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32);
            rt.Create();
            var prevTarget=camera.targetTexture;
            float prevAspect=camera.aspect;
            var prevActive=RenderTexture.active;
            Texture2D pixels=null;
            try
            {
                camera.targetTexture=rt;
                camera.aspect=(float)width/height;
                camera.Render();
                RenderTexture.active=rt;
                pixels=new Texture2D(width,height,TextureFormat.RGBA32,false);
                pixels.ReadPixels(new Rect(0,0,width,height),0,0);
                pixels.Apply();
                Directory.CreateDirectory(outputDir);
                File.WriteAllBytes(Path.Combine(outputDir,file+".png"),pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=prevActive;
                camera.targetTexture=prevTarget;
                camera.aspect=prevAspect;
                foreach(var s in canvasStates)
                {
                    if(s.Canvas==null)continue;
                    s.Canvas.renderMode=s.Mode;
                    s.Canvas.worldCamera=s.WorldCam;
                    s.Canvas.planeDistance=s.Plane;
                    if(s.Scaler!=null){s.Scaler.uiScaleMode=s.ScaleMode;s.Scaler.scaleFactor=s.ScaleFactor;}
                }
                if(pixels!=null)Destroy(pixels);
                rt.Release();
                Destroy(rt);
            }
            yield return null;
        }
    }
}
#endif
