using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
namespace VectorLogistics.Runtime
{
    public sealed partial class GameHost : MonoBehaviour
    {
        internal const string BootstrapScene="Assets/VectorLogistics/Scenes/Bootstrap.unity";
        public M0Content Content {get;private set;}
        public LocalizationCatalog L {get;private set;}
        public HostSettings Settings {get;private set;}
        public Simulation Simulation {get;private set;}
        public RivalSession Rival { get; private set; }
        private const int RivalTicksPerFrame = 4;
        private const double RivalMillisecondsPerFrame = 2;
        public GameState State {get;private set;}
        public GameConfig Config {get;private set;}
        public readonly SimulationClock Clock=new SimulationClock();
        public SessionCalendar Calendar {get;private set;}
        public DayNightController DayNight {get;private set;}
        public WorldWeather Weather {get;private set;}
        public Func<DateTimeOffset> SystemTimeSource=()=>DateTimeOffset.Now;
        private bool applicationSuspended;
        private bool audioFocusLost;
        private GameplayAudio sfx;
        private HostSuspension suspension;
        private DesktopWindowState desktopWindow;
        private bool windowMinimized;
        private double nextWindowSample;
        private float volumeSaveAt;
        private bool SystemSuspended=>applicationSuspended||(suspension?.IsSuspended??false);
        private bool SimulationHeld=>SystemSuspended||windowMinimized&&Settings.PauseWhenMinimized||
            (Ui?.HoldsGameForMenu??false)||quitting||ModalOverlayLoading||worldLoadPending||returningToMenu;
        private bool worldLoadPending;
        private const double MenuLightPhase=17.7/24;
        private readonly List<(int TargetFrame,TaskCompletionSource<bool> Source)> frameWaiters=
            new List<(int,TaskCompletionSource<bool>)>();

        internal Task WaitRenderedFrame()
        {
            if(this==null)return Task.CompletedTask;
            var source=new TaskCompletionSource<bool>();
            frameWaiters.Add((Time.frameCount+1,source));
            return source.Task;
        }

        private void FlushFrameWaiters()
        {
            if(frameWaiters.Count==0)return;
            int current=Time.frameCount;
            for(int i=frameWaiters.Count-1;i>=0;i--)
            {
                if(current<frameWaiters[i].TargetFrame)continue;
                var waiter=frameWaiters[i].Source;
                frameWaiters.RemoveAt(i);
                waiter.TrySetResult(true);
            }
        }
        private void OnApplicationPause(bool paused){applicationSuspended=paused;clockTime=HostSuspension.NowSeconds;if(paused){sfx?.Suspend();CancelInputGesture();}}
        private void OnApplicationFocus(bool focused)
        {
            audioFocusLost=!focused;
            if(!focused){sfx?.Suspend();CancelInputGesture();}
        }
        private void CancelInputGesture()
        {
            CameraController?.AbortDrag();
            Ui?.CancelBindingCapture();
            if(World!=null)ClearPlacement();
        }
        #if UNITY_EDITOR || VL_INTERNAL_BUILD
        public void SetCalendarForDiagnostics(CalendarMetadata metadata){metadata.Validate(Config.DeadlineTicks,Simulation.CurrentTick);Calendar=new SessionCalendar(metadata,Simulation.CurrentTick);DayNight.Apply(Calendar.PhaseAt(Calendar.RenderTick));Ui.Refresh();}
        #endif
        private void LateUpdate()
        {
            if(DayNight==null)return;
            if(ActiveBenchmark!=null)
            {
                ActiveBenchmark.Present(SystemSuspended||audioFocusLost);
                return;
            }
            if(Calendar==null||Simulation==null||State==null)
            {
                Weather.ResetWeather();
                DayNight.Apply(MenuLightPhase);
                sfx?.Frame(null,default,true,true,applicationSuspended||audioFocusLost);
                return;
            }
            Calendar.Advance(Simulation.CurrentTick,Clock.BacklogSeconds,Clock.Speed>0&&Simulation.Result==Outcome.Running&&!SimulationHeld);
            int motion=Settings.Animations;
            if(motion==0&&(Settings.ReducedMotion||UiTheme.SystemReduced))motion=1;
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            motion=Weather.DiagnosticMotion??motion;
#endif
            var weather=Weather.Present(State.Seed,Calendar.RenderTick,World,CameraController,Settings.Weather,DetailedGraphics,motion);
            DayNight.Apply(Calendar.PhaseAt(Calendar.RenderTick),weather,DetailedGraphics,motion==0);
            sfx?.Frame(State,weather,Ui.HoldsGameForMenu,World.Paused||Clock.Speed==0,
                applicationSuspended||audioFocusLost||(suspension?.IsSuspended??false));
        }
        public CameraController CameraController {get;private set;}
        public AudioPresenter Audio {get;private set;}
        public GameUi Ui {get;private set;}
        public WorldView World {get;private set;}
        public bool CanContinue {get;private set;}
        public bool IoBusy {get;private set;}
        public long Selection;
        public BuildingKind? BuildTool;
        public int Rotation;
        private bool refreshQuote;
        private CellPos? roadStart;private bool previewHintCurrent;private BuildingKind hintKind;private Reason hintReason;private int hintUnits,hintWorkers;
        private SettingsStore settingsStore;
        private SaveStore saves;
        private string dataRoot;
        private ulong sequence;private double clockTime;
        private bool outcomeShown;
        private LocalTrace trace;
        private PlayerJournal journal;
        [System.Diagnostics.Conditional("UNITY_EDITOR"),System.Diagnostics.Conditional("VL_INTERNAL_BUILD")]
        private void Trace(object record){if(!Settings.DiagnosticTrace)return;try{if(trace==null)trace=new LocalTrace(Path.Combine(dataRoot,"Logs"));if(!trace.Write(record)){Settings.DiagnosticTrace=false;Ui.Toast(L.Text("trace.limit"));}}catch(IOException){Settings.DiagnosticTrace=false;Ui.Toast(L.Text("trace.failed"));}catch(UnauthorizedAccessException){Settings.DiagnosticTrace=false;Ui.Toast(L.Text("trace.failed"));}}
        private readonly Dictionary<long,Reason> blockers=new Dictionary<long,Reason>();private long lastBlockerTick=-1;
        private void Report(string code,long entity=0,Reason reason=Reason.None,string hash=null,long quantity=0)
        {if(!BenchmarkMode)journal?.Record(code,Simulation?.CurrentTick??0,entity,reason,hash,quantity);}
        public string ErrorReport()=>journal.Preview(Content.BuildId,State,Config,Settings);
        public MemoryMonitor Memory {get;private set;}
        private InputActionAsset controls;
        private FramePacingOverlay frameOverlay;
        public InputBindings Bindings {get;private set;}
        public string BindingLabel(string action)=>Bindings?.Display(action,L)??L.Text("binding.none");
        internal bool SaveBinding(InputBindings.Slot slot=null,string path=null)
        {
            var next=slot==null?Array.Empty<ControlOverride>():Bindings.With(slot,path);
            var updated=Settings.Copy();
            updated.ControlOverrides=next;
            if(WriteSettings(updated)!=Reason.None)return false;
            Settings.ControlOverrides=next;
            Bindings.Load(next);
            previewHintCurrent=false;
            return true;
        }
        private void OnDestroy()
        {
            Ui?.DisposeMenuRequests();
            for(int i=frameWaiters.Count-1;i>=0;i--)frameWaiters[i].Source.TrySetResult(false);
            frameWaiters.Clear();
            DisposeGraphics();
            Application.wantsToQuit-=CanQuit;
            trace?.Dispose();
            journal?.Dispose();
            Memory?.Dispose();
            suspension?.Dispose();
            desktopWindow?.Dispose();
            if(controls!=null){controls.Disable();Destroy(controls);}
        }
        public bool HarnessMode,BenchmarkMode;
        public readonly List<double> LogicCpuMilliseconds=new List<double>();
        public void Initialize(M0Content content)
        {
            Content=content;L=new LocalizationCatalog(content.Russian.text);Config=StrictJson.Decode<GameConfig>(System.Text.Encoding.UTF8.GetBytes(content.TestConfig.text));Config.Validate();
            Memory=new MemoryMonitor();suspension=new HostSuspension();desktopWindow=new DesktopWindowState();
            dataRoot=Path.Combine(Application.persistentDataPath,"VectorLogistics");
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            if(Environment.GetCommandLineArgs().Any(x=>x.StartsWith("--m1-",StringComparison.Ordinal)))dataRoot=Path.Combine(dataRoot,"Diagnostics","M1");
            else if(Environment.GetCommandLineArgs().Any(x=>x.StartsWith("--m2-",StringComparison.Ordinal)))dataRoot=Path.Combine(dataRoot,"Diagnostics","M2");
            else if(Environment.GetCommandLineArgs().Any(x=>x.StartsWith("--m5-",StringComparison.Ordinal)))
            {
                const string output="--m5-output=";
                string destination=Environment.GetCommandLineArgs().FirstOrDefault(x=>x.StartsWith(output,StringComparison.Ordinal));
                dataRoot=destination==null?Path.Combine(dataRoot,"Diagnostics","M5"):
                    Path.Combine(Path.GetFullPath(destination.Substring(output.Length)),"runtime-state");
            }
            else if(Environment.GetCommandLineArgs().Any(x=>x.StartsWith("--m3-",StringComparison.Ordinal)))
            {
                const string output="--m3-output=";
                string destination=Environment.GetCommandLineArgs().FirstOrDefault(x=>x.StartsWith(output,StringComparison.Ordinal));
                dataRoot=destination==null?Path.Combine(dataRoot,"Diagnostics","M3"):
                    Path.Combine(Path.GetFullPath(destination.Substring(output.Length)),"runtime-state");
            }
#endif
            journal=new PlayerJournal(Path.Combine(dataRoot,"Logs"));
            settingsStore=SettingsStore.OpenForGame(dataRoot);Settings=settingsStore.Load();L=CreateCatalog(Settings.Language);UiTheme.MotionMode=Settings.Animations;
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            var audioArgs=Environment.GetCommandLineArgs();
            if(audioArgs.Contains("--m6-sfx-max"))Settings.Music=Settings.Sfx=100;
            bool compareWithoutAudio=audioArgs.Contains("--m3-benchmark")&&audioArgs.Contains("--m6-sfx-off");
            if(compareWithoutAudio)Settings.Music=Settings.Sfx=0;
#endif
            saves=new SaveStore(Path.Combine(dataRoot,"Saves"),Config);
            if(EventSystem.current==null){var system=new GameObject("Input",typeof(EventSystem),typeof(InputSystemUIInputModule));system.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();}
            ConfigureUiNavigation();
            var cameraObject=new GameObject("Director Camera",typeof(Camera),typeof(CameraController));var camera=cameraObject.GetComponent<Camera>();camera.tag="MainCamera";camera.fieldOfView=46;camera.nearClipPlane=0.1f;camera.farClipPlane=1100;camera.backgroundColor=new Color32(155,181,188,255);camera.clearFlags=CameraClearFlags.SolidColor;
            CameraController=cameraObject.GetComponent<CameraController>();CameraController.Snap();
            if(content.Controls!=null)
            {
                controls=Instantiate(content.Controls);
                Bindings=new InputBindings(controls);
                Bindings.Load(Settings.ControlOverrides);
                controls.Enable();
                CameraController.Controls=controls;
            }
            var light=new GameObject("Afternoon sun",typeof(Light)).GetComponent<Light>();light.type=LightType.Directional;light.shadows=LightShadows.Hard;light.intensity=1.1f;light.shadowStrength=.65f;light.color=new Color(1,.98f,.95f);light.transform.rotation=Quaternion.Euler(52,-32,0);
            RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;RenderSettings.ambientLight=new Color(.55f,.62f,.64f);RenderSettings.fog=true;RenderSettings.fogMode=FogMode.Linear;RenderSettings.fogColor=camera.backgroundColor;RenderSettings.fogStartDistance=240;RenderSettings.fogEndDistance=680;
            DayNight=gameObject.AddComponent<DayNightController>();DayNight.Initialize(content.DayNight,light,camera);
            Weather=gameObject.AddComponent<WorldWeather>();Weather.Initialize(content.WeatherMaterial);
            Audio=gameObject.AddComponent<AudioPresenter>();Audio.Initialize(content,Settings);Audio.BindListener(camera);
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            if(!compareWithoutAudio)
#endif
                sfx=new GameplayAudio(this);
            var claimedTransition=UltraTransitionHost.ClaimActive();
            bool restoreUltra=claimedTransition!=null||Settings.Quality==GraphicsPreset.Ultra;
            Ui=new GameUi(this);
            if(restoreUltra)
            {
                RequestedGraphicsPreset=GraphicsPreset.Ultra;
                UiTheme.MotionMode=Settings.Animations==0&&Settings.ReducedMotion?1:Settings.Animations;
                ApplyGraphics();
                CameraController.ReducedMotion=Settings.ReducedMotion||Settings.Animations>0||UiTheme.SystemReduced;
                Audio.Apply(Settings);
                Ui.ApplyScale(Settings.UiScale);
            }
            else
            {
                ApplySettings(false);
            }
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            frameOverlay=gameObject.AddComponent<FramePacingOverlay>();frameOverlay.Initialize(this);
#endif
            ShowMenuWorld();
            Ui.Show("menu");
            if(restoreUltra)_=LoadUltraStartupAsync(true,claimedTransition);
            Ui.SyncLoadingUi();
            CheckContinue();
            if(!Application.isEditor)Application.wantsToQuit+=CanQuit;
            if(settingsStore.Recovered)Ui.Toast(L.Text("settings.recovered"));
            #if UNITY_EDITOR || VL_INTERNAL_BUILD
            FreightAuditRunner.Attach(this);TownAuditRunner.Attach(this);IndustryAuditRunner.Attach(this);RivalAuditRunner.Attach(this);
            var arguments=Environment.GetCommandLineArgs();var calendarArg=arguments.FirstOrDefault(x=>x.StartsWith("--m0-calendar=",StringComparison.Ordinal));if(calendarArg!=null){var fixedTime=DateTimeOffset.Parse(calendarArg.Substring(14),System.Globalization.CultureInfo.InvariantCulture);SystemTimeSource=()=>fixedTime;}if(!arguments.Contains("--m0-startup-audit")&&arguments.Any(x=>x.StartsWith("--m0-",StringComparison.Ordinal)))gameObject.AddComponent<ReplayRunner>().Initialize(this,arguments);
            #endif
        }
        private void ShowMenuWorld()
        {
            var preview=new Simulation(Config,20261101);CreateWorld(preview.Capture().State);
            World.AddMenuDiorama();
            World.AddMenuHarbor(out var focus,out float yaw);
            CameraController.Target=focus;
            CameraController.Yaw=yaw;CameraController.Distance=108;
            CameraController.Pitch=24;CameraController.Snap();
        }
        internal bool CheckingQuickSave {get;private set;}=true;
        private async void CheckContinue()
        {
            var result=await saves.ValidateLoadAsync("quick",null);
            if(this==null||Simulation!=null)return;
            CheckingQuickSave=false;
            CanContinue=result.Success;
            Ui.RefreshQuickAction();
        }
        private void CreateWorld(GameState state)
        {
            ResetFreightTool();
            Weather.ResetWeather();
            if(World!=null)
            {
                World.gameObject.SetActive(false);
                Destroy(World.gameObject);
            }
            World=new GameObject("M0 world").AddComponent<WorldView>();
            World.Initialize(Content,state,Config);
            if(Simulation!=null)World.EnableWildlife();
            World.ReducedMotion=Settings.ReducedMotion;
            CameraController.GroundSampler=World.GroundHeight;
            CameraController.Pitch=45;
            CameraController.MapLimit=(state.WorldSize-1)*4;
            try
            {
                ApplyWorldGraphics(World);
            }
            catch(Exception error) when(graphicsOp?.Reason==GraphicsOperationReason.WorldTransition&&AppliedGraphicsPreset==GraphicsPreset.Ultra)
            {
                RecoverUltraWorldApply(graphicsOp,error);
            }
            if(DayNight!=null)DayNight.Apply(Calendar==null?MenuLightPhase:Calendar.PhaseAt(Calendar.RenderTick));
        }
        private void EnsureSimulationScene()
        {
            string name=BenchmarkMode?"M0Benchmark":"M0Game";var scene=UnityEngine.SceneManagement.SceneManager.GetSceneByName(name);
            if(!scene.isLoaded)scene=UnityEngine.SceneManagement.SceneManager.CreateScene(name);
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(scene);RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;RenderSettings.ambientLight=new Color(.55f,.62f,.64f);RenderSettings.fog=true;RenderSettings.fogMode=FogMode.Linear;RenderSettings.fogColor=Camera.main.backgroundColor;RenderSettings.fogStartDistance=240;RenderSettings.fogEndDistance=680;
        }
        public void NewGame(uint seed,IndustryDifficulty difficulty=IndustryDifficulty.Normal)
        {
            if(StartNewGame(seed,EventRules.NewGame(difficulty,seed).Config,true))
                Audio.Feedback(SfxId.session_start,5);
        }

        internal async void StartNewContractFromUi(uint seed,IndustryDifficulty difficulty,Action afterStart=null)
        {
            if(IoBusy||ModalInputLocked||returningToMenu||quitting)return;
            Audio.ClaimGesture();
            IoBusy=true;
            if(AppliedGraphicsPreset==GraphicsPreset.Ultra&&!HarnessMode)
            {
                var cancellation=new CancellationTokenSource();
                var op=new GraphicsOperation(UltraTransitionHost.NextOperationId(),
                    GraphicsOperationReason.WorldTransition,GraphicsPreset.Ultra,false,"game",cancellation);
                worldLoadPending=true;
                graphicsOp=op;
                SetOperationProgress(op,UltraLoadStage.Applying,.82f);
                Ui.SyncLoadingUi();
                RecordOperationEvent(op,"Started");
                try
                {
                    await WaitRenderedFrame();
                    if(this==null||returningToMenu)return;
#if UNITY_EDITOR || VL_INTERNAL_BUILD
                    if(DiagnosticStageHold!=null)await DiagnosticStageHold(op.Reason,UltraLoadStage.Applying,cancellation.Token);
#endif
                    if(!StartNewGame(seed,EventRules.NewGame(difficulty,seed).Config,true))return;
                    await FinishUltraWorldApply(op);
                    if(this==null||returningToMenu)return;
                    graphicsOp=null;
                    worldLoadPending=false;
                    clockTime=HostSuspension.NowSeconds;
                    Ui.SyncLoadingUi();
                    Ui.BeginUnlockInputGuard();
                    if(!Ui.UnlockGuardActive)Ui.RestoreValidFocus();
                    Audio.Feedback(SfxId.session_start,5);
                    afterStart?.Invoke();
                }
                finally
                {
                    cancellation.Dispose();
                    if(this!=null)
                    {
                        if(graphicsOp==op)graphicsOp=null;
                        worldLoadPending=false;
                        IoBusy=false;
                        Ui?.SyncLoadingUi();
                    }
                }
                return;
            }

            try
            {
                if(!StartNewGame(seed,EventRules.NewGame(difficulty,seed).Config,true))return;
                Audio.Feedback(SfxId.session_start,5);
                afterStart?.Invoke();
            }
            finally
            {
                IoBusy=false;
            }
        }
        public void NewM0DiagnosticGame(uint seed)=>StartNewGame(seed,
            StrictJson.Decode<GameConfig>(System.Text.Encoding.UTF8.GetBytes(Content.TestConfig.text)));
        private bool StartNewGame(uint seed,GameConfig config,bool withRival=false)
        {
            CalendarMetadata epoch;try{epoch=CalendarMetadata.FromStart(SystemTimeSource());epoch.Validate(config.DeadlineTicks,0);}catch(Exception e) when(e is ArgumentException||e is InvalidDataException||e is OverflowException){Ui.Toast(L.Text("calendar.invalidStart"));return false;}
            ClearRankedContract();
            Config=config;ResetFreightTool();savedHash=null;
            EnsureSimulationScene();Calendar=new SessionCalendar(epoch);Simulation=new Simulation(Config,seed);
            Rival=withRival?RivalSession.Start(Config,seed):null;
            if(Rival!=null && Rival.Summary.Failure!=RivalFailure.None)Report("rival_error",quantity:(int)Rival.Summary.Failure);
            BeginOnlineRun();State=Simulation.Capture().State;sequence=0;outcomeShown=false;Selection=0;BuildTool=null;roadStart=null;previewHintCurrent=false;Clock.ResetSession();Clock.SetSpeed(1);blockers.Clear();lastBlockerTick=-1;Report("session_start",hash:State.ConfigHash,quantity:seed);CreateWorld(State);clockTime=HostSuspension.NowSeconds;CameraController.Center(World.InitialFocus);CameraController.Distance=105;CameraController.Yaw=World.InitialYaw;CameraController.Snap();Audio.SetListener(World,CameraController);sfx?.Reset(State);Ui.EnterGameplaySession();clockTime=HostSuspension.NowSeconds;
            return true;
        }
        public void EnterBenchmarkScene(){BenchmarkMode=true;EnsureSimulationScene();}
        public void InstallHarnessReference(Simulation simulation){Simulation=simulation;Rival=null;}
        public void InstallSimulation(Simulation simulation,CalendarMetadata calendar=null,RivalSession rival=null)
        {
            ClearRankedContract();
            Rival=rival;savedHash=null;
            EnsureSimulationScene();Calendar=new SessionCalendar(calendar?.WithCurrentPace(simulation.CurrentTick)??CalendarMetadata.FromStart(new DateTimeOffset(2026,11,3,14,52,0,TimeSpan.FromHours(7)),CalendarOrigin.TestClock),simulation.CurrentTick);Simulation=simulation;Config=simulation.Config;State=simulation.Capture().State;sequence=State.Receipts.Count==0?0:State.Receipts.Max(x=>x.Sequence);outcomeShown=false;Selection=0;BuildTool=null;roadStart=null;previewHintCurrent=false;Clock.ResetSession();CreateWorld(State);CameraController.Target=World.InitialFocus;CameraController.Distance=105;CameraController.Yaw=World.InitialYaw;CameraController.Snap();
            Audio.SetListener(World,CameraController);
            sfx?.Reset(State);
            clockTime=HostSuspension.NowSeconds;Ui.EnterGameplaySession();clockTime=HostSuspension.NowSeconds;
        }
        public void SetBuildTool(BuildingKind kind){ResetFreightTool();BuildTool=kind;Rotation=0;roadStart=null;previewHintCurrent=false;Ui.Toast(Application.isMobilePlatform?L.Text("build.touchHint"):L.Text("build.hint",BindingLabel("RotateBuilding"),BindingLabel("Drag")));}
        public void SetSpeed(int speed)
        {
            int previous=Clock.Speed;
            if(Calendar!=null&&Simulation!=null)Calendar.Advance(Simulation.CurrentTick,Clock.BacklogSeconds,Clock.Speed>0&&Simulation.Result==Outcome.Running);
            Clock.SetSpeed(speed);Ui.Refresh();
            if(previous!=Clock.Speed)Audio.Feedback(SfxId.ui_speed,4,Clock.Speed==0?.8909f:1);
            else Audio.ClaimGesture();
        }
        public void Submit(GameCommand command)
        {
            if(Simulation==null)return;
            if(command.Kind==CommandKind.PlaceBuilding&&!World.VacantPlot(command.Building,command.Origin,command.Rotation)){Ui.Toast(L.Text("reason.InvalidPlacement"));Audio.Feedback(SfxId.ui_denied,5);return;}
            command.Sequence=++sequence;command.TargetTick=Simulation.CurrentTick+1;
            var receipt=Simulation.Enqueue(command);
            if (Simulation.Result == Outcome.Running) rankedJournal?.Submit(Simulation.CurrentTick, command, receipt);
            Trace(new{kind="command",command,receipt});Report(receipt.Status==ReceiptStatus.Rejected?"command_rejected":command.Kind==CommandKind.Recruit?"recruitment_ordered":command.Kind==CommandKind.AssignTruck?"route_assigned":command.Kind==CommandKind.PlaceBuilding||command.Kind==CommandKind.PlaceRoadPolyline?"construction_queued":"command_queued",command.EntityId,receipt.Reason);Ui.Toast(L.Text(receipt.Status==ReceiptStatus.Queued?"command.queued":"reason."+receipt.Reason));
            sfx?.Submitted(command,receipt);RefreshState();
        }
        public void RefreshState(PresentationSnapshot snapshot=null)
        {
            if(Simulation==null)return;State=(snapshot??Simulation.GetSnapshot()).State;
            var profile=Simulation.Profile;long stamp=profile==null?0:TownCpuProfile.Stamp();World.Present(State);
            sfx?.Capture(State);
            if(profile!=null){profile.Presentation+=TownCpuProfile.Stamp()-stamp;stamp=TownCpuProfile.Stamp();}Ui.Refresh();
            if(refreshQuote){refreshQuote=false;Ui.RefreshIndustryQuote();}
            if(profile!=null)profile.Ui+=TownCpuProfile.Stamp()-stamp;
            if(State.Tick%10==0 && State.Tick!=lastBlockerTick)
            {
                lastBlockerTick=State.Tick;
                foreach(var b in State.Buildings.Where(x=>x.Stage<Stage.Ready || IndustryRules.IsProduction(x.Kind)))
                    ReportBlocker(b.Stage<Stage.Ready?"construction_blocked":"production_blocked",b.Id,Simulation.Blocker(State,b,Config));
                if(State.Freight!=null)
                    foreach(var carrier in State.Freight.Carriers)ReportBlocker("route_blocked",carrier.Id,carrier.Reason);
            }
        }
        private void ReportBlocker(string code,long id,Reason reason)
        {
            if(blockers.TryGetValue(id,out var prior)&&prior==reason)return;
            blockers[id]=reason;
            if(reason!=Reason.None)Report(code,id,reason);
        }
        public void CenterEventZone(CellPos position)=>CameraController.Center(World.Position(position));
        public void Observe(TickResult result)
        {
            rankedJournal?.Observe(result);
            if(result.Commands.Count>0 || result.DailyHash!=null)Trace(new{kind="tick",tick=result.Tick,receipts=result.Commands,hash=result.DailyHash==null?"":CanonicalStateWriter.Hex(result.DailyHash)});
            if(result.DailyHash!=null)Report("daily_hash",hash:CanonicalStateWriter.Hex(result.DailyHash));
            foreach(var e in result.Events){string code=e.Code=="BuildComplete"?"construction_completed":e.Code=="BuildStart"?"construction_started":e.Code=="ProductionStart"?"production_started":e.Code=="WorkersArrived"?"recruitment_arrived":e.Code=="WorkerLeft"?"worker_left":e.Code=="TradeComplete"?"cargo_delivered":e.Code=="ContractWon"?"contract_won":e.Code=="ContractLost"?"contract_lost":e.Code;Report(code,e.EntityId,quantity:e.Transfer?.Quantity??0);}
            foreach(var item in result.Events)
                if(item.Code=="RegionalWarning"||item.Code=="RegionalStarted"||item.Code=="RegionalRecovered"||item.Code=="StrikeRisk")
                    Ui.Toast(L.Text("event.notice."+item.Code));
            if(result.Events.Any(e=>e.Code=="RegionalStarted"||e.Code=="RegionalRecovered"))refreshQuote=true;
            foreach(var discovery in result.Events.Where(e=>e.Code=="SurveyComplete"))Ui.NotifySurvey(discovery.EntityId);
            sfx?.Observe(result);foreach(var receipt in result.Commands)if(receipt.Status==ReceiptStatus.Rejected)Ui.Toast(L.Text("reason."+receipt.Reason)+(receipt.Reason==Reason.InsufficientCash?"\n"+L.Text("command.deficit",L.Money(receipt.RequiredCash),L.Money(receipt.AvailableCash),L.Money(receipt.RequiredCash-receipt.AvailableCash)):receipt.Reason==Reason.QuoteChanged?"\n"+L.Text("industry.updatedQuote",L.Wage(receipt.RequiredCash)):""));
            if(result.Commands.Any(r=>r.Reason==Reason.QuoteChanged))refreshQuote=true;
            if(result.Outcome!=Outcome.Running && !outcomeShown)
            {
                outcomeShown=true;Calendar?.Advance(result.Tick,.1,true);
                ResetFreightTool();BuildTool=null;roadStart=null;
                RefreshState();ArchiveOutcome();FinalizeRankedJournal();Ui.Show("outcome");WriteResult();
            }
        }
        private void Update()
        {
            if(returningToMenu)return;
            FlushFrameWaiters();
            if(suspension!=null&&suspension.ConsumeResume())
            {
                clockTime=HostSuspension.NowSeconds;
                ActiveBenchmark?.RebaseClock();
            }
            if(Ui==null)return;
            TickGraphics();
            UpdateWindowState();
            if(volumeSaveAt>0&&Time.unscaledTime>=volumeSaveAt)PersistSettings();
            if(quitRequestedDuringIo&&!IoBusy&&!ModalInputLocked){quitRequestedDuringIo=false;QuitWithFeedback();}
            if(ActiveBenchmark!=null){UpdatePlayerBenchmark();return;}
            Ui.Tick();
            bool held=SimulationHeld;
            if(World!=null){World.Paused=Simulation==null||Clock.Speed==0||Simulation.Result!=Outcome.Running&&!World.HasPendingTownPresentation||held;World.SimulationSpeed=Clock.Speed;}
            Audio.SetContext(Simulation==null,Simulation?.Result??Outcome.Running,State?.Events);
            Ui.ReadBindingInput();
            if(Simulation!=null && Simulation.Result==Outcome.Running && !HarnessMode)
            {
                double now=HostSuspension.NowSeconds;double elapsed=Math.Max(0,now-clockTime);clockTime=now;
                if(!held)
                {
                    var watch=Stopwatch.StartNew();int ticks=Clock.Advance(elapsed,()=>Observe(Simulation.Step(true)));watch.Stop();
                    if(ticks>0){LogicCpuMilliseconds.Add(watch.Elapsed.TotalMilliseconds);RefreshState();}
                }
            }
            AdvanceRival();
            bool inputAllowed=!HarnessMode&&!applicationSuspended&&!Ui.BindingInputBlocked&&!Ui.UnlockGuardActive;
            if(inputAllowed)
            {
                if(ModalInputLocked)ModalKeyboardInput();
                else KeyboardInput();
            }
            CameraController.InputBlocked=!inputAllowed||!CameraInputAvailable;
            bool keyboardActive=Application.isFocused||InputSystem.settings.backgroundBehavior==InputSettings.BackgroundBehavior.IgnoreFocus;
            bool focusedEntrance=!CameraController.InputBlocked&&keyboardActive&&Pressed("FocusEntrance")&&
                TryFocusEntrance(out _);
            SetUiArrows(!ModalInputLocked&&!Ui.UnlockGuardActive&&(CameraController.InputBlocked||EditingText));
            if(inputAllowed&&!ModalInputLocked&&!focusedEntrance)PointerInput();
            else CameraController.AbortDrag();
        }
        private bool CameraInputAvailable=>!ModalInputLocked&&!SystemSuspended&&!worldLoadPending&&!returningToMenu&&
            !quitting&&!EditingText&&Simulation?.Result==Outcome.Running&&World!=null&&
            (Ui.Page==""||Ui.Page=="inspector"||Ui.Page=="build"||Ui.Page=="route-map"||Ui.Page=="survey");

        internal bool TryFocusEntrance(out string failure)
        {
            Building gate=null;
            foreach(var building in State.Buildings)
            {
                if(building.Kind!=BuildingKind.Gate)continue;
                if(gate!=null){failure="multiple gates";return false;}
                gate=building;
            }
            if(gate==null){failure="gate missing";return false;}
            if(!State.InBounds(gate.Access)){failure="gate access out of bounds";return false;}
            CameraController.SnapTo(World.Position(gate.Access));
            failure=null;
            return true;
        }
        private void UpdateWindowState()
        {
            bool enabled=Settings.PauseWhenMinimized||Settings.QuietMusicWhenMinimized;
            double now=HostSuspension.NowSeconds;
            if(!enabled)windowMinimized=false;
            else if(now>=nextWindowSample)
            {
                nextWindowSample=now+.1;
                bool minimized=desktopWindow.IsMinimized();
                if(windowMinimized!=minimized&&Settings.PauseWhenMinimized)clockTime=now;
                windowMinimized=minimized;
            }
            Audio.SetBackgroundMusic(windowMinimized&&Settings.QuietMusicWhenMinimized,SystemSuspended);
        }

        private void AdvanceRival()
        {
            if(Rival==null || Rival.Summary.Finished || HarnessMode || SimulationHeld)return;
            bool playerFinished=Simulation.Result!=Outcome.Running;
            if(playerFinished ? Ui.Page!="outcome" && Ui.Page!="contract" : Clock.Speed==0)return;
            long target=playerFinished ? Config.DeadlineTicks : Simulation.CurrentTick;
            Rival.Advance(target,RivalTicksPerFrame,RivalMillisecondsPerFrame,
                rankedJournal == null ? null : rankedJournal.ObserveRival);
            var summary=Rival.Summary;
            Ui.RefreshRivalCard();
            if(!summary.Finished)return;
            Report(summary.Failure==RivalFailure.None?"rival_finished":"rival_error",quantity:summary.Tick);
            if(playerFinished)WriteResult();
        }
        private InputAction uiMove;
        private readonly List<int> uiArrowBindings=new List<int>();
        private bool uiArrowsEnabled=true;

        private void ConfigureUiNavigation()
        {
            uiMove=EventSystem.current?.GetComponent<InputSystemUIInputModule>()?.move?.action;
            if(uiMove==null)return;
            for(int index=0;index<uiMove.bindings.Count;index++)
            {
                switch(uiMove.bindings[index].path)
                {
                    case "<Keyboard>/w": case "<Keyboard>/a": case "<Keyboard>/s": case "<Keyboard>/d":
                        uiMove.ApplyBindingOverride(index,"");
                        break;
                    case "<Keyboard>/upArrow": case "<Keyboard>/leftArrow": case "<Keyboard>/downArrow": case "<Keyboard>/rightArrow":
                        uiArrowBindings.Add(index);
                        if(uiMove.bindings[index].overridePath=="")uiMove.RemoveBindingOverride(index);
                        break;
                }
            }
        }

        private void SetUiArrows(bool enabled)
        {
            if(uiMove==null||uiArrowsEnabled==enabled)return;
            uiArrowsEnabled=enabled;
            foreach(int index in uiArrowBindings)
            {
                if(enabled)uiMove.RemoveBindingOverride(index);
                else uiMove.ApplyBindingOverride(index,"");
            }
        }

        private bool Pressed(string action)=>controls?.FindAction(action)?.WasPressedThisFrame()==true;
        private static bool EditingText=>EventSystem.current!=null&&
            EventSystem.current.currentSelectedGameObject!=null&&
            EventSystem.current.currentSelectedGameObject.GetComponent<TMP_InputField>()!=null;
        private void CycleUiFocus(bool backwards)
        {
            if(EventSystem.current==null)return;
            var scope=Ui.CurrentPanel??(RectTransform)Ui.Canvas.transform;
            var active=Ui.MenuFocusOrder()??scope.GetComponentsInChildren<Selectable>().Where(x=>x.IsActive()&&x.IsInteractable()).ToArray();
            if(active.Length==0)return;
            int current=Array.FindIndex(active,x=>EventSystem.current.currentSelectedGameObject==x.gameObject);
            int next=current<0?(backwards?active.Length-1:0):(current+(backwards?-1:1)+active.Length)%active.Length;
            active[next].Select();
        }

        private void ModalKeyboardInput()
        {
            if(!GraphicsCanCancel)return;
            var k=Keyboard.current;
            var cancel=controls?.FindAction("Cancel");
            if(k?.escapeKey.wasPressedThisFrame==true||cancel?.WasPressedThisFrame()==true)
                Audio.Gesture(()=>CancelGraphics(true));
        }

        private void KeyboardInput()
        {
            var k=Keyboard.current;
            if(Ui.MenuOwnsInput&&k?.escapeKey.wasPressedThisFrame==true)
            {Audio.Gesture(Ui.CloseMenuFromKeyboard);return;}
            if(k?.tabKey.wasPressedThisFrame==true&&EventSystem.current!=null)
            {CycleUiFocus(k.shiftKey.isPressed);return;}
            var cancel=controls?.FindAction("Cancel");
            if(cancel?.WasPressedThisFrame()==true&&(!EditingText||cancel.activeControl==k?.escapeKey))
            {Audio.Gesture(()=>{if(Ui.MenuOwnsInput){Ui.Close();return;}if(FreightTool.HasValue||BuildTool.HasValue){ResetFreightTool();BuildTool=null;roadStart=null;ClearPlacement();Audio.Feedback(SfxId.ui_close);return;}if(Ui.Page!="")Ui.Close();else Ui.Show("menu");});return;}
            if(EditingText)return;
            if(Pressed("FrameOverlay")){frameOverlay?.Toggle();Audio.Feedback(SfxId.ui_select);}
            if(Simulation==null||Ui.MenuOwnsInput||Ui.Page=="outcome")return;
            if(Pressed("Pause"))SetSpeed(Clock.Speed==0?1:0);
            if(Pressed("Speed1"))SetSpeed(1);if(Pressed("Speed2"))SetSpeed(2);if(Pressed("Speed4"))SetSpeed(4);
            if(Pressed("OpenBuild"))Audio.Gesture(()=>Ui.Show("build"));
            if(Pressed("RotateBuilding")&&BuildTool.HasValue){Rotation=(Rotation+1)%4;Audio.Feedback(SfxId.plan_rotate);}
            if(Pressed("Save"))Save("quick");
        }
        private CellPos AccessFor(CellPos origin)
        {if(State.Industry!=null&&Rotation==0&&IndustryRules.Recipe(Config,BuildTool.Value)?.Inputs.Length==0)return IndustryWorld.Access(origin);int x=0,y=-1;for(int i=0;i<Rotation;i++){int old=x;x=-y;y=old;}return new CellPos(origin.X+x,origin.Y+y);}
        private void PointerInput()
        {
            if (Application.isMobilePlatform && Touchscreen.current != null)
            {
                TouchWorldInput(Touchscreen.current);
                return;
            }
            var mouse=Mouse.current;if(mouse==null||Simulation==null||World==null){CameraController.AbortDrag();return;}
            var pointer=mouse.position.ReadValue();
            if(!Application.isFocused||pointer.x<0||pointer.y<0||pointer.x>=Screen.width||pointer.y>=Screen.height||float.IsNaN(pointer.x)||float.IsNaN(pointer.y))
            {CameraController.AbortDrag();HidePlacement();return;}
            bool overUi=Ui.IsPointerOver(pointer);
            if(CameraController.InputBlocked){CameraController.AbortDrag();ClearPlacement();return;}
            var drag=controls?.FindAction("Drag");
            if(drag!=null)
            {
                var gesture=CameraController.UpdateDrag(pointer,drag.WasPressedThisFrame()&&!EditingText,drag.IsPressed(),drag.WasReleasedThisFrame(),overUi);
                if(gesture==CameraController.DragResult.Tap){if(FreightTool.HasValue||BuildTool.HasValue)Audio.Feedback(SfxId.ui_close);ResetFreightTool();BuildTool=null;roadStart=null;ClearPlacement();return;}
                if(gesture==CameraController.DragResult.Grab){ClearPlacement();return;}
            }
            if(overUi){ClearPlacement();return;}
            var interact=controls?.FindAction("Interact");
            bool confirm=interact?.WasPressedThisFrame()==true&&(!EditingText||interact.activeControl?.device is Mouse);
            InteractAt(pointer, confirm);
        }

        private void InteractAt(Vector2 pointer, bool confirm, bool touch = false)
        {
            if(!Physics.Raycast(Camera.main.ScreenPointToRay(pointer),out var hit,1500)){HidePlacement();return;}
            var cell=World.CellAt(hit.point);
            if (touch && (BuildTool.HasValue || FreightTool.HasValue))
            {
                confirm = touchPlacementCell.HasValue && touchPlacementCell.Value.Equals(cell);
                touchPlacementCell = confirm ? (CellPos?)null : cell;
            }
            if(BuildTool.HasValue)UpdatePlacement(cell,confirm);
            else
            {
                World.Preview(cell,BuildingKind.Warehouse,0,false,false);
                if(FreightTool.HasValue){PlaceFreight(cell,confirm);return;}
                if(confirm){var identity=hit.collider.GetComponentInParent<EntityIdentity>();if(identity!=null){Selection=identity.Id;Audio.Feedback(SfxId.ui_select);Ui.Show("inspector");}
                    else if(State.Industry!=null&&State.InBounds(cell)&&Ui.Page=="survey"){Ui.FocusSector(IndustryWorld.SectorAt(cell));Audio.Feedback(SfxId.ui_select);}}
            }
        }
        public void UpdatePlacement(CellPos? position,bool confirm)
        {
            if(!position.HasValue){HidePlacement();return;}
            var cell=position.Value;
            if(BuildTool.HasValue)
            {
                var reason=BuildTool.Value==BuildingKind.Road?(roadStart.HasValue?Simulation.PreviewRoad(roadStart.Value,cell):State.InBounds(cell)?Reason.None:Reason.InvalidPlacement):Simulation.PreviewBuilding(BuildTool.Value,cell,Rotation,AccessFor(cell));
                if(reason==Reason.None&&BuildTool.Value!=BuildingKind.Road&&!World.VacantPlot(BuildTool.Value,cell,Rotation))reason=Reason.InvalidPlacement;
                World.Preview(cell,BuildTool.Value,Rotation,reason==Reason.None,true);
                if(BuildTool.Value==BuildingKind.Road && roadStart.HasValue)World.PreviewRoadLine(roadStart.Value,cell);
                int employed=0;foreach(var worker in State.Workers)if(worker.Employed)employed++;
                int units=BuildTool.Value==BuildingKind.Road && roadStart.HasValue?Math.Abs(cell.X-roadStart.Value.X)+Math.Abs(cell.Y-roadStart.Value.Y):1;
                if(!previewHintCurrent||hintKind!=BuildTool.Value||hintReason!=reason||hintUnits!=units||hintWorkers!=employed)
                {
                    previewHintCurrent=true;hintKind=BuildTool.Value;hintReason=reason;hintUnits=units;hintWorkers=employed;
                    var def=Config.Definition(BuildTool.Value);Ui.PlacementHint(L.Text(Application.isMobilePlatform?"build.touchPreview":"build.preview",L.Text("building."+BuildTool.Value),L.Text(reason==Reason.None?"build.previewReady":"reason."+reason),L.Money(def.Fee*units),def.Boards*units,def.Steel*units,BindingLabel("RotateBuilding"),BindingLabel("Drag")));
                }
                if(confirm)
                {
                    if(reason!=Reason.None){Audio.Feedback(SfxId.ui_denied,5);return;}
                    if(BuildTool.Value==BuildingKind.Road)
                    {
                        if(!roadStart.HasValue){roadStart=cell;Ui.Toast(L.Text("build.roadEnd"));Audio.Feedback(SfxId.ui_select);return;}
                        var cells=new List<CellPos>{roadStart.Value};var p=roadStart.Value;int count=0;
                        while(!p.Equals(cell)&&count++<2*(State.WorldSize-1)+2){if(p.X!=cell.X)p.X+=Math.Sign(cell.X-p.X);else p.Y+=Math.Sign(cell.Y-p.Y);cells.Add(p);}
                        Submit(new GameCommand{Kind=CommandKind.PlaceRoadPolyline,Cells=cells});roadStart=null;
                    }
                    else Submit(new GameCommand{Kind=CommandKind.PlaceBuilding,Building=BuildTool.Value,Origin=cell,Rotation=Rotation,Access=AccessFor(cell)});
                }
            }
        }
        private void ClearPlacement(){touchPlacementCell=null;World.PreviewFreight(null,true);previewHintCurrent=false;World.Preview(new CellPos(),BuildingKind.Warehouse,0,false,false);Ui.PlacementHint(null);}
        private void HidePlacement(){touchPlacementCell=null;World.PreviewFreight(null,true);previewHintCurrent=false;World.Preview(new CellPos(),BuildingKind.Warehouse,0,false,false);Ui.PlacementHint(BuildTool.HasValue?L.Text("build.outsideWorld"):null);}
        private bool quitting,returningToMenu,quitRequestedDuringIo;
        internal bool LeavingUi=>quitting||returningToMenu;
        private long savedTick;
        private string savedHash;
        private RivalSummary? savedRival;
        internal bool HasUnsavedProgress=>Simulation!=null&&(savedHash==null||savedTick!=Simulation.CurrentTick||
            !Nullable.Equals(savedRival,Rival?.Summary)||savedHash!=CanonicalStateWriter.Hex(Simulation.ComputeLogicalHash()));
        internal void ReturnToMainMenu()
        {
            if(Simulation==null||returningToMenu||quitting)return;
            if(IoBusy){Ui.Toast(L.Text("save.busy"));return;}
            if(volumeSaveAt>0)PersistSettings();
            returningToMenu=true;
            frameOverlay?.Hide();
            IoBusy=true;
            SetSpeed(0);
            CameraController.InputBlocked=true;
            Ui.Canvas.GetComponent<GraphicRaycaster>().enabled=false;
            EventSystem.current?.SetSelectedGameObject(null);
            if(AppliedGraphicsPreset==GraphicsPreset.Ultra||Settings.Quality==GraphicsPreset.Ultra)
            {
                StartCoroutine(ReturnToMainMenuUltraCoroutine());
                return;
            }
            SceneManager.LoadSceneAsync(BootstrapScene,LoadSceneMode.Single);
        }

        private System.Collections.IEnumerator ReturnToMainMenuUltraCoroutine()
        {
            var transferPackage=ultraPackage;
            ultraPackage=null;
            if(World!=null)World.SetUltraCatalog(null);
            if(Camera.main!=null)ConfigureUltraCamera(Camera.main,false);
            if(Content.LowPipeline!=null)QualitySettings.renderPipeline=Content.LowPipeline;

            var transition=UltraTransitionHost.BeginReturnToMainMenu(this,transferPackage);
            Ui.SyncLoadingUi();
            yield return null;

            var load=SceneManager.LoadSceneAsync(BootstrapScene,LoadSceneMode.Single);
            while(load!=null&&!load.isDone)
            {
                transition.UpdateProgress(UltraLoadStage.Scene,Mathf.Clamp01(load.progress)*.10f);
                yield return null;
            }
            transition.UpdateProgress(UltraLoadStage.Scene,.10f);
        }

        public void QuitWithFeedback()
        {
            Audio.ClaimGesture();
            if(quitting||returningToMenu||Ui.ExitConfirmationOpen)return;
            if(ActiveBenchmark!=null)ClosePlayerBenchmark();
            if(IoBusy||ModalInputLocked)
            {
                quitRequestedDuringIo=true;
                if(GraphicsCanCancel)CancelGraphics(false);
                return;
            }
            if(Simulation!=null){Ui.RequestExit(false);return;}
            ExitWithoutSaving(false);
        }

        private bool CanQuit()
        {
            if(quitting||HarnessMode||Application.isBatchMode||Simulation==null&&!IoBusy)return true;
            if(Ui.Page=="leave"&&!IoBusy){Ui.RequestExit(false);return false;}
            QuitWithFeedback();
            return false;
        }

        internal void ExitWithoutSaving(bool toMenu)
        {
            if(IoBusy||quitting||returningToMenu)return;
            if(toMenu){ReturnToMainMenu();return;}
            Audio.ClaimGesture();
            quitting=true;
            if(Settings.Sfx==0){Application.Quit();return;}
            Audio.Play(SfxId.ui_close);
            StartCoroutine(FinishQuit());
        }

        private System.Collections.IEnumerator FinishQuit()
        {
            yield return new WaitForSecondsRealtime(.1f);
            Application.Quit();
        }
        public async void Save(string slot)=>await SaveSlot(slot);

        internal async void SaveAndExit(bool toMenu)
        {
            if(IoBusy||Simulation==null||quitting||returningToMenu)return;
            var saving=SaveSlot("quick");
            if(IoBusy)Ui.ReloadPage();
            Reason result=await saving;
            if(this==null)return;
            if(result==Reason.None)ExitWithoutSaving(toMenu);
            else Ui.ShowExitSaveError(result);
        }

        internal async Task<Reason> SaveSlot(string slot,bool allowOverwrite=true)
        {
            if(IoBusy||Simulation==null)return Reason.SaveWriteFailed;
            Audio.ClaimGesture();
            Calendar.Advance(Simulation.CurrentTick,Clock.BacklogSeconds,Clock.Speed>0&&Simulation.Result==Outcome.Running&&!SimulationHeld);
            IoBusy=true;Ui.Toast(L.Text("save.writing"));
            try
            {
                var snapshot=Simulation.Capture();
                var rival=Rival?.Summary;
                var rivalSnapshot=Rival?.Capture(false);
                string journalRoot=rankedRoot;
                var rankedSlot=CaptureRankedSlot(slot,snapshot,rivalSnapshot);
                var result=await CurrentSaveStore().SaveSessionAsync(slot,snapshot,new HostMetadata{
                    Calendar=Calendar.Capture(Simulation.CurrentTick),Speed=Clock.Speed,
                    ActiveMilliseconds=(long)(Clock.ActiveRealSeconds*1000),PausedMilliseconds=(long)(Clock.PausedSeconds*1000),
                    CameraXMillimeters=(int)(CameraController.Target.x*1000),CameraZMillimeters=(int)(CameraController.Target.z*1000),
                    CameraYawDegrees=(int)CameraController.Yaw,CameraDistanceMillimeters=(int)(CameraController.Distance*1000),
                    BuildId=Content.BuildId,SavedAtUtc=DateTime.UtcNow.ToString("O")},rivalSnapshot,allowOverwrite:allowOverwrite);
                if(this==null)return result.Reason;
                Ui.Toast(L.Text(result.Success?"save.done":"reason."+result.Reason));
                Audio.Play(result.Success?SfxId.ui_save:SfxId.ui_denied);
                if(result.Success)
                {
                    savedTick=snapshot.State.Tick;savedHash=result.LogicalHash;savedRival=rival;
                    CanContinue|=slot=="quick";SaveOnlineMetadata(slot,result.LogicalHash);
                    SaveRankedSlot(rankedSlot,journalRoot,result.LogicalHash);
                }
                else Report("save_failed",reason:result.Reason);
                return result.Success?Reason.None:result.Reason;
            }
            catch(Exception error) when(error is IOException||error is UnauthorizedAccessException)
            {
                Reason reason=SaveStore.Classify(error);
                Ui.Toast(L.Text("reason."+reason));
                Audio.Play(SfxId.ui_denied);
                Report("save_failed",reason:reason);
                return reason;
            }
            finally{IoBusy=false;}
        }
        public async void Load(string slot,bool backup=false)
        {
            if(IoBusy||ModalInputLocked||returningToMenu||quitting)return;
            Audio.ClaimGesture();
            IoBusy=true;
            bool lockForTransition=!HarnessMode||AppliedGraphicsPreset==GraphicsPreset.Ultra;
            worldLoadPending=lockForTransition;
            Ui.SyncLoadingUi();
            Ui.Toast(L.Text("save.busy"));
            GraphicsOperation op=null;
            CancellationTokenSource cancellation=null;
            Reason loadError=Reason.None;
            try
            {
                var result=await saves.ValidateLoadAsync(slot,null,backup);
                if(this==null||returningToMenu)return;
                if(result.Success)
                {
                    if(AppliedGraphicsPreset==GraphicsPreset.Ultra&&!HarnessMode)
                    {
                        cancellation=new CancellationTokenSource();
                        op=new GraphicsOperation(UltraTransitionHost.NextOperationId(),
                            GraphicsOperationReason.WorldTransition,GraphicsPreset.Ultra,false,"game",cancellation);
                        graphicsOp=op;
                        SetOperationProgress(op,UltraLoadStage.Applying,.82f);
                        RecordOperationEvent(op,"Started");
                        await WaitRenderedFrame();
                        if(this==null||returningToMenu)return;
#if UNITY_EDITOR || VL_INTERNAL_BUILD
                        if(DiagnosticStageHold!=null)await DiagnosticStageHold(op.Reason,UltraLoadStage.Applying,cancellation.Token);
#endif
                    }

                    InstallSimulation(result.Candidate,result.Host.Calendar,result.Rival);
                    savedTick=Simulation.CurrentTick;
                    savedHash=CanonicalStateWriter.Hex(Simulation.ComputeLogicalHash());RestoreOnlineRun(slot,savedHash);
                    savedRival=Rival?.Summary;
                    blockers.Clear();
                    lastBlockerTick=-1;
                    Report("session_loaded",hash:State.ConfigHash,quantity:State.Seed);
                    Clock.ResetSession(result.Host.ActiveMilliseconds/1000.0,result.Host.PausedMilliseconds/1000.0);
                    Clock.SetSpeed(result.Host.Speed);
                    CameraController.Target=new Vector3(result.Host.CameraXMillimeters/1000f,2,result.Host.CameraZMillimeters/1000f);
                    CameraController.Yaw=result.Host.CameraYawDegrees;
                    CameraController.Distance=result.Host.CameraDistanceMillimeters/1000f;
                    CameraController.Snap();

                    if(op!=null)
                    {
                        await FinishUltraWorldApply(op);
                        if(this==null||returningToMenu)return;
                        graphicsOp=null;
                    }

                    worldLoadPending=false;
                    clockTime=HostSuspension.NowSeconds;
                    Ui.SyncLoadingUi();
                    Ui.BeginUnlockInputGuard();
                    if(Simulation.Result!=Outcome.Running){outcomeShown=true;Ui.Show("outcome");}
                    else if(!Ui.UnlockGuardActive)Ui.RestoreValidFocus();
                    bool ranked = RestoreRankedSlot(slot,backup,Ui.RankedOwner);
                    if (ranked && Simulation.Result!=Outcome.Running) Ui.ReloadPage();
                    Ui.Toast(L.Text(ranked ? "leaderboard.resumed" : "save.loaded"));
                    Audio.Play(SfxId.ui_load);
                }
                else
                {
                    if(Simulation==null&&!backup&&slot=="quick")CanContinue=false;
                    worldLoadPending=false;
                    Ui.SyncLoadingUi();
                    Ui.BeginUnlockInputGuard();
                    if(!Ui.UnlockGuardActive)Ui.RestoreValidFocus();
                    Ui.Toast(L.Text("reason."+result.Reason));
                    loadError=result.Reason;
                    Report("load_failed",reason:result.Reason);
                    Audio.Play(SfxId.ui_denied);
                }
            }
            finally
            {
                cancellation?.Dispose();
                if(this!=null)
                {
                    if(op!=null&&graphicsOp==op)graphicsOp=null;
                    worldLoadPending=false;
                    IoBusy=false;
                    Ui?.SyncLoadingUi();
                    if(loadError!=Reason.None)Ui.ShowMenuLoadError(loadError);
                }
            }
        }
        public async Task<string> DescribeSlot(string slot)
        {var result=await saves.ValidateLoadAsync(slot,null);var backup=await saves.ValidateLoadAsync(slot,null,true);return result.Success?L.Text("save.metadata",slot,result.Candidate.CurrentTick,result.Host.SavedAtUtc,result.Host.BuildId,L.Text(backup.Success?"save.backupValid":"save.backupAbsent"))+"\n"+L.Calendar(new SessionCalendar(result.Host.Calendar).At(result.Candidate.CurrentTick))+" (UTC"+(result.Host.Calendar.StartOffsetMinutes>=0?"+":"-")+TimeSpan.FromMinutes(Math.Abs(result.Host.Calendar.StartOffsetMinutes)).ToString(@"hh\:mm")+")"+(result.Host.Calendar.OriginKind==CalendarOrigin.LegacyTimestamp||result.Host.Calendar.OriginKind==CalendarOrigin.LegacyFallback?"\n"+L.Text("calendar.legacy"):""):L.Text("save.invalidMetadata",slot,L.Text("reason."+result.Reason),L.Text(backup.Success?"save.backupValid":"save.backupAbsent"));}
        public string[] SaveSlots(){return saves.Slots().Select(Path.GetFileNameWithoutExtension).ToArray();}
        internal Task<LoadResult> InspectSlot(string slot,bool backup=false)=>saves.ValidateLoadAsync(slot,null,backup);

        public void ApplySettings(bool persist=true)
        {
            if(Settings.Quality==GraphicsPreset.Ultra&&ultraPackage==null&&graphicsOp==null)
            {
                RequestedGraphicsPreset=GraphicsPreset.Ultra;
                Settings.Quality=ValidFallbackPreset();
                GraphicsPresetFailure=CheckSupportsApi()?"settings.ultraContentUnavailable":"settings.ultraApiUnsupported";
            }
            if(Settings.Quality!=GraphicsPreset.Ultra)Settings.PreviousQuality=Settings.Quality;
            if(GraphicsPresetFailure==null&&!GraphicsChanging&&graphicsOp==null)RequestedGraphicsPreset=Settings.Quality;
            UiTheme.MotionMode=Settings.Animations==0&&Settings.ReducedMotion?1:Settings.Animations;
            ApplyGraphics();
            CollectUltra();
            CameraController.ReducedMotion=Settings.ReducedMotion||Settings.Animations>0||UiTheme.SystemReduced;
            Audio.Apply(Settings);
            UltraTransitionHost.Active?.UpdateLocalization(L,Settings.UiScale);
            Ui.ApplyScale(Settings.UiScale);
            frameOverlay?.ApplyScale(Settings.UiScale);
            if(persist)PersistSettings();
        }
        public void PersistSettings()
        {
            volumeSaveAt=0;
            Reason error=WriteSettings(Settings);
            if(error!=Reason.None)Ui.Toast(L.Text("reason."+error));
        }
        private Reason WriteSettings(HostSettings updated)
        {
            try
            {
                settingsStore.Save(updated);
                volumeSaveAt=0;
                return Reason.None;
            }
            catch(UnauthorizedAccessException){return Reason.SavePermissionDenied;}
            catch(IOException error){return SaveStore.Classify(error);}
        }
        internal Reason ResetSettings()
        {
            var defaults=new HostSettings{ControlOverrides=Array.Empty<ControlOverride>()};
            Reason error=WriteSettings(defaults);
            if(error!=Reason.None)return error;
            bool leaveFullscreen=Screen.fullScreen||Settings.Fullscreen;
            CancelGraphics(false);
            Settings=defaults;
            GraphicsPresetFailure=null;
            L=CreateCatalog(defaults.Language);
            Bindings?.Load(defaults.ControlOverrides);
            previewHintCurrent=false;
            if(leaveFullscreen)ApplyDisplayMode(defaults.Width,defaults.Height,FullScreenMode.Windowed);
            ApplySettings(false);
            Ui.Rebuild();
            return Reason.None;
        }
        internal Reason ResetAudioSettings()
        {
            var updated=Settings.Copy();
            updated.Music=HostSettings.DefaultMusic;
            updated.Sfx=HostSettings.DefaultSfx;
            Reason error=WriteSettings(updated);
            if(error!=Reason.None)return error;
            Settings.Music=updated.Music;
            Settings.Sfx=updated.Sfx;
            Audio.Apply(Settings);
            return Reason.None;
        }
        private void OnApplicationQuit()
        {
            graphicsShuttingDown=true;
            if(Application.isEditor||HarnessMode||Settings==null||Ui==null)return;
            bool rememberWindow=Application.platform!=RuntimePlatform.Android&&!DisplayArgumentsOverride(Environment.GetCommandLineArgs())&&
                !Settings.Fullscreen&&!Screen.fullScreen&&!Ui.DisplayPreviewActive&&
                Settings.RememberWindow(Screen.width,Screen.height);
            if(rememberWindow||volumeSaveAt>0)PersistSettings();
        }

        internal static bool DisplayArgumentsOverride(string[] args)=>args.Any(x=>
            x=="-screen-width"||x=="-screen-height"||x=="-screen-fullscreen"||x=="-window-mode");

        internal static void ApplyDisplayMode(int width,int height,FullScreenMode mode)
        {
            if(Application.platform==RuntimePlatform.Android)return;
            if(Screen.width!=width||Screen.height!=height||Screen.fullScreenMode!=mode)
                Screen.SetResolution(width,height,mode);
        }
#if UNITY_EDITOR || VL_INTERNAL_BUILD
        internal void ApplyDiagnosticSettings()
        {
            ApplyDisplayMode(Settings.Width,Settings.Height,Settings.Fullscreen?FullScreenMode.FullScreenWindow:FullScreenMode.Windowed);
            ApplySettings();
        }
#endif
        private LocalizationCatalog CreateCatalog(string preference)
        {
            string language=LocalizationCatalog.ResolveLanguage(preference);
            return new LocalizationCatalog((language=="en"&&Content.English!=null?Content.English:Content.Russian).text,language);
        }
        public void SetLanguage(string language){Settings.Language=language;L=CreateCatalog(language);ApplySettings();Ui.Rebuild();Ui.ReloadPage();}

        internal void SetVolume(bool music,int value)
        {
            if(music)Settings.Music=value;
            else Settings.Sfx=value;
            Audio.Apply(Settings);
            volumeSaveAt=Time.unscaledTime+.35f;
        }
        public void Center(long id)
        {
            var b=State.Buildings.FirstOrDefault(x=>x.Id==id);if(b!=null)CameraController.Center(World.Position(b.Access));
            var deposit=State.Industry?.Deposits.FirstOrDefault(d=>d.Revealed&&d.Id==id);if(deposit!=null)CameraController.Center(World.Position(deposit.Origin));
            var w=State.Workers.FirstOrDefault(x=>x.Id==id);if(w!=null)CameraController.Center(World.Position(w.Motion.Cell));
            var v=State.Vehicles.FirstOrDefault(x=>x.Id==id);if(v!=null)CameraController.Center(World.Position(v.Motion.Cell));
        }
        private void WriteResult()
        {
            var rival=Rival?.Summary;
            try
            {
                string directory=Path.Combine(dataRoot,"Logs");
                Directory.CreateDirectory(directory);
                File.WriteAllText(Path.Combine(directory,"last-result.json"),SystemJson.Write(new{outcome=Simulation.Result.ToString(),tick=Simulation.CurrentTick,seed=State.Seed,configHash=State.ConfigHash,preset=Config.PresetId,rules=Config.RulesVersion,build=Content.BuildId,activeRealSeconds=Clock.ActiveRealSeconds,pausedSeconds=Clock.PausedSeconds,
                    rival=rival.HasValue?new{tick=rival.Value.Tick,outcome=rival.Value.Outcome.ToString(),failure=rival.Value.Failure.ToString(),strategy=RivalSnapshot.CurrentStrategy}:null}));
            }
            catch(IOException error){Report("result_log_failed",reason:SaveStore.Classify(error));}
            catch(UnauthorizedAccessException error){Report("result_log_failed",reason:SaveStore.Classify(error));}
        }
    }
}
