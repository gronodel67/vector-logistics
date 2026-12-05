using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using VectorLogistics.Core;

namespace VectorLogistics.Runtime
{
    internal enum GraphicsOperationReason
    {
        None=0,
        ManualSelect=1,
        StartupRestore=2,
        WorldTransition=3,
        ReturnToMainMenu=4
    }

    internal sealed class GraphicsOperation
    {
        internal readonly long OperationId;
        internal readonly GraphicsOperationReason Reason;
        internal readonly GraphicsPreset TargetPreset;
        internal readonly bool Cancellable;
        internal readonly string TargetDescription;
        internal readonly CancellationTokenSource Cancellation;
        internal readonly double StartedRealtime;

        internal UltraLoadStage Stage;
        internal int Percent;
        internal bool Cancelling;
        internal bool CancelReturnToSettings=true;
        internal string CancelReason="settings.graphicsCancelled";

        internal GraphicsOperation(long operationId,GraphicsOperationReason reason,GraphicsPreset targetPreset,
            bool cancellable,string targetDescription,CancellationTokenSource cancellation=null)
        {
            OperationId=operationId;
            Reason=reason;
            TargetPreset=targetPreset;
            Cancellable=cancellable;
            TargetDescription=targetDescription;
            Cancellation=cancellation;
            StartedRealtime=Time.realtimeSinceStartupAsDouble;
        }
    }

    public sealed partial class GameHost
    {
        private const double GraphicsPreviewSeconds=15;
        private UltraPackage ultraPackage;
        private GraphicsOperation graphicsOp;
        private GraphicsPreset? previewQuality;
        private bool applyingUltraTarget;
        private double graphicsDeadline;
        private bool graphicsShuttingDown;
        private Volume ultraVolume;

#if UNITY_EDITOR || VL_INTERNAL_BUILD
        internal static Func<GraphicsOperationReason,UltraLoadStage,CancellationToken,Task> DiagnosticStageHold;
        internal static bool? DiagnosticSupportsApi;
        internal static Reason? DiagnosticWriteSettingsError;
        internal static Func<string,bool> DiagnosticMissingKeyOverride;
        internal static string DiagnosticUltraDirectory;
#endif

        private static string ResolveUltraDirectory()
        {
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            if(!string.IsNullOrEmpty(DiagnosticUltraDirectory))return DiagnosticUltraDirectory;
#endif
            return UltraPackage.DirectoryFor(Application.streamingAssetsPath);
        }

        internal GraphicsPreset RequestedGraphicsPreset { get; private set; }
        internal string GraphicsPresetFailure { get; private set; }
        internal GraphicsOperation ActiveGraphicsOperation=>graphicsOp;
        internal GraphicsPreset AppliedGraphicsPreset
        {
            get
            {
                if(previewQuality.HasValue)return previewQuality.Value;
                if(applyingUltraTarget&&ultraPackage!=null)return GraphicsPreset.Ultra;
                if(Settings.Quality==GraphicsPreset.Ultra&&ultraPackage!=null)return GraphicsPreset.Ultra;
                if(Settings.Quality==GraphicsPreset.Ultra)return ValidFallbackPreset();
                return Settings.Quality;
            }
        }
        internal bool GraphicsLoading=>graphicsOp!=null;
        internal bool GraphicsCanCancel=>graphicsOp!=null&&graphicsOp.Cancellable&&!graphicsOp.Cancelling;
        internal bool GraphicsCancelling=>graphicsOp!=null&&graphicsOp.Cancelling;
        internal bool GraphicsChanging=>(graphicsOp!=null&&graphicsOp.Reason==GraphicsOperationReason.ManualSelect)||previewQuality.HasValue;
        internal bool GraphicsPreview=>previewQuality.HasValue;
        internal bool ModalOverlayLoading=>(graphicsOp!=null&&graphicsOp.Reason!=GraphicsOperationReason.ManualSelect)||worldLoadPending;
        internal bool ModalInputLocked=>graphicsOp!=null||worldLoadPending||returningToMenu;
        internal UltraLoadStage LoadingStage=>graphicsOp?.Stage??UltraLoadStage.Scene;
        internal int LoadingPercent=>graphicsOp?.Percent??0;
        internal int CurrentPackageConsumerCount=>ultraPackage?.ConsumerCount??0;
        internal string CurrentCatalogVersion=>ultraPackage?.Catalog?.Version;
        internal bool ActiveUltraPilot=>AppliedGraphicsPreset==GraphicsPreset.Ultra&&ultraPackage?.Catalog.Pilot==true;
        internal double GraphicsRemaining=>Math.Max(0,graphicsDeadline-Time.realtimeSinceStartupAsDouble);
        private bool DetailedGraphics=>AppliedGraphicsPreset!=GraphicsPreset.Low;
#if UNITY_EDITOR || VL_INTERNAL_BUILD
        internal bool GraphicsUltraOffered=>true;
#else
        internal bool GraphicsUltraOffered=>Content.ShipUltra;
#endif

        private GraphicsPreset ValidFallbackPreset()
        {
            if(Settings.PreviousQuality<GraphicsPreset.Ultra)return Settings.PreviousQuality;
            return GraphicsPreset.Medium;
        }

        private static bool CheckSupportsApi()
        {
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            if(DiagnosticSupportsApi.HasValue)return DiagnosticSupportsApi.Value;
#endif
            return UltraPackage.SupportsApi;
        }

        private void RecordOperationEvent(GraphicsOperation op,string outcome,string detail=null)
        {
            if(op==null)return;
            double elapsedMs=(Time.realtimeSinceStartupAsDouble-op.StartedRealtime)*1000.0;
            var record=new UltraTransitionRecord(
                op.OperationId,op.Reason.ToString(),op.Stage.ToString(),op.Percent,ModalInputLocked,
                SceneManager.GetActiveScene().name,RequestedGraphicsPreset.ToString(),AppliedGraphicsPreset.ToString(),
                outcome,Content?.BuildId,ultraPackage?.Catalog?.Version,elapsedMs,detail);
            UltraTransitionHost.RecordHistory(record);
            if(!BenchmarkMode&&detail!=null)
                journal?.Record(outcome,Simulation?.CurrentTick??0,op.OperationId,Reason.None,detail,op.Percent);
        }

        private void SetOperationProgress(GraphicsOperation op,UltraLoadStage stage,float normalized)
        {
            if(op==null||graphicsOp!=op)return;
            if((int)stage>(int)op.Stage)op.Stage=stage;
            int next=stage==UltraLoadStage.Ready?100:Mathf.Clamp(Mathf.FloorToInt(normalized*100f),0,99);
            if(next>op.Percent)op.Percent=next;
            if(UltraTransitionHost.Active!=null)UltraTransitionHost.Active.UpdateProgress(op.Stage,op.Percent/100f);
            Ui?.SyncLoadingUi();
            Ui?.RefreshGraphicsDialogNow();
        }

        internal void SelectGraphicsPreset(GraphicsPreset requested)
        {
            if(ModalInputLocked||previewQuality.HasValue||ActiveBenchmark!=null||requested==AppliedGraphicsPreset)return;
            if(requested==GraphicsPreset.Ultra)
            {
                _=LoadUltraManualAsync();
                return;
            }
            if(AppliedGraphicsPreset==GraphicsPreset.Ultra)
            {
                BeginGraphicsPreview(requested);
                return;
            }
            Settings.Quality=requested;
            GraphicsPresetFailure=null;
            ApplySettings();
        }

#if UNITY_EDITOR || VL_INTERNAL_BUILD
        internal Task LoadDiagnosticUltra()=>LoadUltraStartupAsync(false);
#endif

        private async Task LoadUltraManualAsync()
        {
            RequestedGraphicsPreset=GraphicsPreset.Ultra;
            string directory=ResolveUltraDirectory();
            if(!CheckSupportsApi()||!GraphicsUltraOffered||!UltraPackage.ManifestAvailable(directory))
            {
                string reason=!CheckSupportsApi()?"settings.ultraApiUnsupported":"settings.ultraContentUnavailable";
                RecordOperationEvent(new GraphicsOperation(UltraTransitionHost.NextOperationId(),
                    GraphicsOperationReason.ManualSelect,GraphicsPreset.Ultra,true,"current"),"Rejected",reason);
                FailGraphics(reason,Ui.Page=="graphicsChange");
                return;
            }

            var cancellation=new CancellationTokenSource();
            var op=new GraphicsOperation(UltraTransitionHost.NextOperationId(),
                GraphicsOperationReason.ManualSelect,GraphicsPreset.Ultra,true,
                Simulation==null?"menu":"game",cancellation);
            graphicsOp=op;
            GraphicsPresetFailure=null;
            SetOperationProgress(op,UltraLoadStage.Scene,0);
            Ui.Show("graphicsChange");
            SetOperationProgress(op,UltraLoadStage.Scene,.10f);
            RecordOperationEvent(op,"Started");

            UltraPackage staged=null;
            UltraPackage previousPackage=ultraPackage;
            bool attachedToHost=false;
            try
            {
                await WaitRenderedFrame();
                op.Cancellation.Token.ThrowIfCancellationRequested();
                if(this==null||graphicsOp!=op||returningToMenu)return;

                staged=await OpenUltraWithProgressAsync(directory,op);
                op.Cancellation.Token.ThrowIfCancellationRequested();
                if(this==null||graphicsOp!=op||returningToMenu)return;

                SetOperationProgress(op,UltraLoadStage.Applying,.83f);
                await WaitRenderedFrame();
                op.Cancellation.Token.ThrowIfCancellationRequested();
                if(this==null||graphicsOp!=op||returningToMenu)return;

#if UNITY_EDITOR || VL_INTERNAL_BUILD
                if(DiagnosticStageHold!=null)await DiagnosticStageHold(op.Reason,UltraLoadStage.Applying,op.Cancellation.Token);
#endif
                op.Cancellation.Token.ThrowIfCancellationRequested();

                applyingUltraTarget=true;
                ultraPackage=staged;
                staged=null;
                attachedToHost=true;

                SetOperationProgress(op,UltraLoadStage.Applying,.90f);
                ApplyGraphics();
                SetOperationProgress(op,UltraLoadStage.Applying,.96f);
                VerifyTargetUltraOrThrow(op);

                SetOperationProgress(op,UltraLoadStage.Applying,.99f);
                await WaitRenderedFrame();
                op.Cancellation.Token.ThrowIfCancellationRequested();

#if UNITY_EDITOR || VL_INTERNAL_BUILD
                if(DiagnosticStageHold!=null)await DiagnosticStageHold(op.Reason,UltraLoadStage.Ready,op.Cancellation.Token);
#endif
                op.Cancellation.Token.ThrowIfCancellationRequested();

                SetOperationProgress(op,UltraLoadStage.Ready,1.0f);
                RecordOperationEvent(op,"Ready100");
                await WaitRenderedFrame();
                op.Cancellation.Token.ThrowIfCancellationRequested();
                if(this==null||graphicsOp!=op||returningToMenu)return;

                if(previousPackage!=null&&previousPackage!=ultraPackage)previousPackage.Release();
                applyingUltraTarget=false;
                graphicsOp=null;
                Ui.BeginUnlockInputGuard();
                BeginGraphicsPreview(GraphicsPreset.Ultra);
            }
            catch(OperationCanceledException)
            {
                if(this!=null&&!returningToMenu&&graphicsOp==op)
                {
                    RollbackManualAttempt(ref attachedToHost,previousPackage,ref staged);
                    string reason=op.CancelReason;
                    bool returnToSettings=op.CancelReturnToSettings;
                    graphicsOp=null;
                    RecordOperationEvent(op,"Cancelled",reason);
                    if(returnToSettings)FailGraphics(reason,true);
                    else Ui.SyncLoadingUi();
                    Ui.BeginUnlockInputGuard();
                    if(returnToSettings)Ui.RestoreValidFocus();
                }
            }
            catch(Exception error)
            {
                if(this!=null&&!returningToMenu&&graphicsOp==op)
                {
                    RollbackManualAttempt(ref attachedToHost,previousPackage,ref staged);
                    graphicsOp=null;
                    Debug.LogWarning("Ultra: "+error.Message);
                    Report("ultra_failed",hash:error.Message);
                    RecordOperationEvent(op,"Failed",error.Message);
                    FailGraphics("settings.ultraCorrupt",true);
                    Ui.BeginUnlockInputGuard();
                    Ui.RestoreValidFocus();
                }
            }
            finally
            {
                staged?.Release();
                cancellation.Dispose();
                if(this!=null&&!returningToMenu)
                {
                    if(graphicsOp==op)graphicsOp=null;
                    Ui?.SyncLoadingUi();
                }
            }
        }

        private async Task LoadUltraStartupAsync(bool lockModal,UltraTransitionHost transitionHost=null)
        {
            RequestedGraphicsPreset=GraphicsPreset.Ultra;
            string directory=ResolveUltraDirectory();
            var reason=transitionHost!=null?GraphicsOperationReason.ReturnToMainMenu:GraphicsOperationReason.StartupRestore;
            var cancellation=new CancellationTokenSource();
            var op=new GraphicsOperation(
                transitionHost!=null?transitionHost.OperationId:UltraTransitionHost.NextOperationId(),
                reason,GraphicsPreset.Ultra,false,"menu",cancellation);
            if(transitionHost!=null)op.Percent=transitionHost.Percent;

            if(lockModal)
            {
                graphicsOp=op;
                GraphicsPresetFailure=null;
                SetOperationProgress(op,UltraLoadStage.Scene,Mathf.Max(.10f,op.Percent/100f));
                Ui?.SyncLoadingUi();
                RecordOperationEvent(op,"Started");
                await WaitRenderedFrame();
            }

            if(this==null||returningToMenu||(lockModal&&graphicsOp!=op))
            {
                if(transitionHost!=null)transitionHost.ReleaseOverlay();
                cancellation.Dispose();
                return;
            }

            UltraPackage staged=transitionHost?.TakePackage();
            try
            {
                if(!CheckSupportsApi()||!GraphicsUltraOffered||
                    (staged==null&&!UltraPackage.ManifestAvailable(directory)))
                    throw new InvalidDataException(!CheckSupportsApi()
                        ?"Ultra API unsupported"
                        :"Ultra assets unavailable");

                if(staged!=null)
                {
                    if(!UltraPackage.ManifestAvailable(directory))
                        throw new InvalidDataException("Ultra manifest missing");
                    SetOperationProgress(op,UltraLoadStage.Files,.38f);
#if UNITY_EDITOR || VL_INTERNAL_BUILD
                    if(DiagnosticStageHold!=null)await DiagnosticStageHold(op.Reason,UltraLoadStage.Files,cancellation.Token);
#endif
                    SetOperationProgress(op,UltraLoadStage.Models,.65f);
#if UNITY_EDITOR || VL_INTERNAL_BUILD
                    if(DiagnosticStageHold!=null)await DiagnosticStageHold(op.Reason,UltraLoadStage.Models,cancellation.Token);
#endif
                    staged.Catalog.Validate(staged.Catalog.Version,allowPilot:AllowPilot);
                    SetOperationProgress(op,UltraLoadStage.Catalog,.74f);
                    SetOperationProgress(op,UltraLoadStage.Shaders,.82f);
                }
                else
                {
                    staged=await OpenUltraWithProgressAsync(directory,op);
                }

                if(this==null||returningToMenu||(lockModal&&graphicsOp!=op))return;

                SetOperationProgress(op,UltraLoadStage.Applying,.83f);
                await WaitRenderedFrame();
#if UNITY_EDITOR || VL_INTERNAL_BUILD
                if(DiagnosticStageHold!=null)await DiagnosticStageHold(op.Reason,UltraLoadStage.Applying,cancellation.Token);
#endif
                if(this==null||returningToMenu||(lockModal&&graphicsOp!=op))return;

                ultraPackage=staged;
                staged=null;
                Settings.Quality=GraphicsPreset.Ultra;
                SetOperationProgress(op,UltraLoadStage.Applying,.90f);
                ApplySettings(false);
                SetOperationProgress(op,UltraLoadStage.Applying,.96f);
                VerifyTargetUltraOrThrow(op);
                SetOperationProgress(op,UltraLoadStage.Applying,.99f);
                await WaitRenderedFrame();

#if UNITY_EDITOR || VL_INTERNAL_BUILD
                if(DiagnosticStageHold!=null)await DiagnosticStageHold(op.Reason,UltraLoadStage.Ready,cancellation.Token);
#endif
                if(this==null||returningToMenu||(lockModal&&graphicsOp!=op))return;

                SetOperationProgress(op,UltraLoadStage.Ready,1.0f);
                if(transitionHost!=null)transitionHost.Complete();
                RecordOperationEvent(op,"Ready100");
                await WaitRenderedFrame();
                if(this==null||returningToMenu||(lockModal&&graphicsOp!=op))return;

                graphicsOp=null;
                if(transitionHost!=null)transitionHost.ReleaseOverlay();
                Ui?.BeginUnlockInputGuard();
                Ui?.SyncLoadingUi();
                if(!Ui.UnlockGuardActive)Ui?.RestoreValidFocus();
            }
            catch(Exception error)
            {
                if(this!=null&&!returningToMenu&&(!lockModal||graphicsOp==op))
                {
                    staged?.Release();
                    staged=null;
                    RecoverFallbackAfterAutoFailure(error);
                    string code=!CheckSupportsApi()
                        ?"settings.ultraApiUnsupported"
                        :(!UltraPackage.ManifestAvailable(directory)||!GraphicsUltraOffered)
                            ?"settings.ultraContentUnavailable"
                            :"settings.ultraCorrupt";
                    RecordOperationEvent(op,"Failed",error.Message);
                    graphicsOp=null;
                    if(transitionHost!=null)transitionHost.ReleaseOverlay();
                    FailGraphics(code,false);
                    Ui?.BeginUnlockInputGuard();
                    Ui?.SyncLoadingUi();
                    if(!Ui.UnlockGuardActive)Ui?.RestoreValidFocus();
                }
            }
            finally
            {
                staged?.Release();
                if(transitionHost!=null)transitionHost.ReleaseOverlay();
                cancellation.Dispose();
                if(this!=null&&!returningToMenu)
                {
                    if(graphicsOp==op)graphicsOp=null;
                    Ui?.SyncLoadingUi();
                }
            }
        }

        private async Task FinishUltraWorldApply(GraphicsOperation op)
        {
            if(AppliedGraphicsPreset!=GraphicsPreset.Ultra)return;
            SetOperationProgress(op,UltraLoadStage.Applying,.92f);
            try
            {
                VerifyTargetUltraOrThrow(op);
            }
            catch(Exception error)
            {
                RecoverUltraWorldApply(op,error);
                return;
            }

            SetOperationProgress(op,UltraLoadStage.Applying,.99f);
            await WaitRenderedFrame();
            if(this==null||returningToMenu||graphicsOp!=op)return;
            SetOperationProgress(op,UltraLoadStage.Ready,1.0f);
            RecordOperationEvent(op,"Ready100");
            await WaitRenderedFrame();
        }

        private void RecoverUltraWorldApply(GraphicsOperation op,Exception error)
        {
            RecoverFallbackAfterAutoFailure(error);
            RecordOperationEvent(op,"RecoveredFallback",error.Message);
            FailGraphics("settings.ultraCorrupt",false);
        }

        private void RecoverFallbackAfterAutoFailure(Exception error)
        {
            if(World!=null)World.SetUltraCatalog(null);
            if(Camera.main!=null)ConfigureUltraCamera(Camera.main,false);
            previewQuality=null;
            Settings.Quality=ValidFallbackPreset();
            if(ultraPackage!=null)
            {
                ultraPackage.Release();
                ultraPackage=null;
            }
            ApplySettings(false);
            Debug.LogWarning("Ultra: "+error.Message);
            Report("ultra_failed",hash:error.Message);
        }

        private void RollbackManualAttempt(ref bool attachedToHost,UltraPackage previousPackage,ref UltraPackage staged)
        {
            applyingUltraTarget=false;
            if(attachedToHost)
            {
                var failedPackage=ultraPackage;
                if(World!=null)World.SetUltraCatalog(null);
                ultraPackage=previousPackage;
                previewQuality=null;
                ApplyGraphics();
                if(failedPackage!=null&&failedPackage!=previousPackage)failedPackage.Release();
                attachedToHost=false;
            }
            else
            {
                previewQuality=null;
                ApplyGraphics();
            }
            staged?.Release();
            staged=null;
            CollectUltra();
        }

#if UNITY_EDITOR || VL_INTERNAL_BUILD
        private const bool AllowPilot=true;
#else
        private const bool AllowPilot=false;
#endif

        private async Task<UltraPackage> OpenUltraWithProgressAsync(string directory,GraphicsOperation op)
        {
            return await UltraPackage.Open(
                directory,
                AllowPilot,
                op.Cancellation.Token,
                WaitRenderedFrame,
                (stage,progress)=>SetOperationProgress(op,stage,progress),
#if UNITY_EDITOR || VL_INTERNAL_BUILD
                DiagnosticStageHold!=null?(stage,ct)=>DiagnosticStageHold(op.Reason,stage,ct):null
#else
                null
#endif
            );
        }

        private void VerifyTargetUltraOrThrow(GraphicsOperation op)
        {
            if(ultraPackage==null||ultraPackage.IsDisposed||ultraPackage.Catalog==null)
                throw new InvalidOperationException("Ultra package missing during target apply");
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            if(DiagnosticMissingKeyOverride!=null)
            {
                foreach(string key in UltraCatalog.RequiredVisualIds)
                    if(DiagnosticMissingKeyOverride(key))
                        throw new InvalidOperationException("Missing required Ultra visual: "+key);
            }
#endif
            if(QualitySettings.renderPipeline!=ultraPackage.Catalog.Pipeline)
                throw new InvalidOperationException("Ultra URP pipeline failed to bind");
            if(World!=null&&!World.VerifyUltraTargetReady(out string failure))
                throw new InvalidOperationException("Ultra target verification failed: "+failure);
        }

        private void FailGraphics(string reason,bool returnToSettings)
        {
            GraphicsPresetFailure=reason;
            if(returnToSettings&&(Ui.Page=="graphicsChange"||Ui.Page=="settings"))Ui.ReturnFromGraphics();
            Ui?.SyncLoadingUi();
            Ui?.Toast(L.Text(reason));
        }

        private void BeginGraphicsPreview(GraphicsPreset requested)
        {
            RequestedGraphicsPreset=requested;
            GraphicsPresetFailure=null;
            previewQuality=requested;
            ApplyGraphics();
            graphicsDeadline=Time.realtimeSinceStartupAsDouble+GraphicsPreviewSeconds;
            Ui.ReloadGraphicsDialog();
            Ui.SyncLoadingUi();
        }

        internal void ConfirmGraphics()
        {
            if(!previewQuality.HasValue)return;
            if(GraphicsRemaining==0)
            {
                CancelGraphics(true,"settings.graphicsTimeout");
                return;
            }
            var updated=Settings.Copy();
            updated.Quality=previewQuality.Value;
            if(updated.Quality!=GraphicsPreset.Ultra)updated.PreviousQuality=updated.Quality;
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            Reason error=DiagnosticWriteSettingsError??WriteSettings(updated);
#else
            Reason error=WriteSettings(updated);
#endif
            if(error!=Reason.None)
            {
                CancelGraphics(true,"reason."+error);
                return;
            }
            Settings=updated;
            previewQuality=null;
            graphicsDeadline=0;
            ApplyGraphics();
            CollectUltra();
            Ui.ReturnFromGraphics();
            Ui.SyncLoadingUi();
            Ui.BeginUnlockInputGuard();
            Ui.RestoreValidFocus();
        }

        internal void CancelGraphics(bool returnToSettings,string reason="settings.graphicsCancelled")
        {
            if(graphicsOp!=null)
            {
                if(!graphicsOp.Cancellable||graphicsOp.Cancelling)return;
                graphicsOp.CancelReturnToSettings=returnToSettings;
                graphicsOp.CancelReason=reason;
                graphicsOp.Cancelling=true;
                graphicsOp.Cancellation?.Cancel();
                Ui?.Tick();
                Ui?.SyncLoadingUi();
                return;
            }
            if(!previewQuality.HasValue)return;
            previewQuality=null;
            graphicsDeadline=0;
            ApplyGraphics();
            CollectUltra();
            if(returnToSettings)FailGraphics(reason,true);
            else Ui?.SyncLoadingUi();
            Ui?.BeginUnlockInputGuard();
            if(returnToSettings)Ui?.RestoreValidFocus();
        }

        private void TickGraphics()
        {
            if(previewQuality.HasValue&&Time.realtimeSinceStartupAsDouble>=graphicsDeadline)
                CancelGraphics(true,"settings.graphicsTimeout");
            if(AppliedGraphicsPreset==GraphicsPreset.Ultra&&graphicsOp==null&&World!=null)
            {
                string bindingError=World.TakeUltraBindingError();
                if(!string.IsNullOrEmpty(bindingError))
                {
                    RecoverFallbackAfterAutoFailure(new InvalidOperationException(bindingError));
                    FailGraphics("settings.ultraCorrupt",false);
                }
            }
        }

        private void ApplyWorldGraphics(WorldView world)
        {
            var quality=AppliedGraphicsPreset;
            world.SetQuality(quality==GraphicsPreset.Low,quality==GraphicsPreset.High);
            world.SetUltraCatalog(quality==GraphicsPreset.Ultra?ultraPackage?.Catalog:null);
            world.ApplyWildlifeQuality(quality);
            world.ReducedMotion=Settings.ReducedMotion||Settings.Animations>0||UiTheme.SystemReduced;
        }

        private void ApplyGraphics()
        {
            bool detailed=DetailedGraphics;
            bool ultra=AppliedGraphicsPreset==GraphicsPreset.Ultra&&ultraPackage!=null;
            int level=detailed?1:0;
            if(QualitySettings.GetQualityLevel()!=level)QualitySettings.SetQualityLevel(level,true);
            QualitySettings.shadows=ultra?ShadowQuality.All:detailed?ShadowQuality.HardOnly:ShadowQuality.Disable;
            QualitySettings.shadowDistance=ultra?190:detailed?40:0;
            QualitySettings.shadowResolution=ultra?ShadowResolution.High:ShadowResolution.Low;
            QualitySettings.vSyncCount=Settings.VSync?1:0;
            Application.targetFrameRate=Settings.VSync||Settings.FrameLimit==0?-1:Settings.FrameLimit;
            if(Content.LowPipeline!=null||ultra)
                QualitySettings.renderPipeline=ultra?ultraPackage.Catalog.Pipeline:detailed?Content.MediumPipeline:Content.LowPipeline;
            if(World!=null)ApplyWorldGraphics(World);
            var camera=Camera.main;
            if(camera==null)return;
            camera.farClipPlane=detailed?1000:600;
            ConfigureUltraCamera(camera,ultra);
        }

        private void ConfigureUltraCamera(Camera camera,bool ultra)
        {
            if(!ultra&&ultraVolume==null)return;
            var data=UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(camera);
            if(ultra&&ultraVolume==null)
            {
                ultraVolume=gameObject.AddComponent<Volume>();
                ultraVolume.isGlobal=true;
                ultraVolume.priority=10;
            }
            ultraVolume.sharedProfile=ultra?ultraPackage.Catalog.PostProcessing:null;
            ultraVolume.enabled=ultra;
            data.renderPostProcessing=ultra;
        }

        private void CollectUltra()
        {
            if(ultraPackage==null||AppliedGraphicsPreset==GraphicsPreset.Ultra||Settings.Quality==GraphicsPreset.Ultra)return;
            ultraPackage.Release();
            ultraPackage=null;
        }

        private void DisposeGraphics()
        {
            graphicsOp?.Cancellation?.Cancel();
            graphicsOp=null;
            if(graphicsShuttingDown)return; // Unity owns bundle teardown during process shutdown.
            if(ultraPackage==null)return;
            if(World!=null)World.SetUltraCatalog(null);
            if(Camera.main!=null)ConfigureUltraCamera(Camera.main,false);
            QualitySettings.renderPipeline=Content?.LowPipeline;
            ultraPackage.Release();
            ultraPackage=null;
        }
    }
}
