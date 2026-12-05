using System.Collections.Generic;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    internal sealed class GameplayAudio
    {
        private static readonly Unity.Profiling.ProfilerMarker SnapshotMarker =
            new Unity.Profiling.ProfilerMarker("Gameplay audio snapshot");
        private static readonly Unity.Profiling.ProfilerMarker FrameMarker =
            new Unity.Profiling.ProfilerMarker("Gameplay audio presentation");
        private readonly GameHost host;
        private readonly GameConfig benchmarkConfig;
        private AudioPresenter Audio => host.Audio;
        private WorldView World => host.World;
        private GameConfig Config => benchmarkConfig??host.Config;

        private struct PendingCommand
        {
            public SfxId Success;
            public float Pitch, At;
            public bool Notified;
        }

        private struct MotionSound
        {
            public Vector3 Position;
            public float Phase, Cargo, Tip, LastMovement;
            public bool Moving, Initialized, WasAtGoal;
        }

        private struct Blocker
        {
            public Reason Reason;
            public float Since;
            public bool Heard;
        }

        private readonly Dictionary<(long, ulong), PendingCommand> commands = new Dictionary<(long, ulong), PendingCommand>();
        private readonly List<(long, ulong)> queueDue = new List<(long, ulong)>();
        private readonly List<SimulationEvent> events = new List<SimulationEvent>(32);
        private readonly HashSet<long> seenEvents = new HashSet<long>();
        private readonly Dictionary<long, Vector3> buildingPositions = new Dictionary<long, Vector3>();
        private readonly HashSet<long> buildingWork = new HashSet<long>();
        private readonly HashSet<long> unfinishedSites = new HashSet<long>();
        private readonly Dictionary<long, long> work = new Dictionary<long, long>();
        private readonly Dictionary<long, long> activePlants = new Dictionary<long, long>();
        private readonly Dictionary<long, long> plantWork = new Dictionary<long, long>();
        private readonly Dictionary<long, float> plantActivity = new Dictionary<long, float>();
        private readonly Dictionary<long, Vector3> roads = new Dictionary<long, Vector3>();
        private readonly HashSet<long> roadIds = new HashSet<long>();
        private readonly HashSet<CellPos> roadCells = new HashSet<CellPos>();
        private readonly List<long> removed = new List<long>();
        private readonly HashSet<long> arrived = new HashSet<long>();
        private readonly HashSet<long> depleted = new HashSet<long>();
        private readonly Dictionary<long, MotionSound> motion = new Dictionary<long, MotionSound>();
        private readonly Dictionary<long, Blocker> blockers = new Dictionary<long, Blocker>();
        private readonly Dictionary<long, SimulationEvent> transfers = new Dictionary<long, SimulationEvent>();
        private readonly Dictionary<long, float> transferExpiry = new Dictionary<long, float>();
        private readonly Dictionary<long, Vector3> transferSites = new Dictionary<long, Vector3>();
        private readonly List<AudioPresenter.LoopCandidate> loops = new List<AudioPresenter.LoopCandidate>(80);
        private readonly Worker[] nearestWorkers = new Worker[4];
        private readonly float[] workerDistance = new float[4];
        private float nextScan, routeWarningAt;
        private long lastTick, snapshotTick, lastLedger, lastPayDay, lastServiceDay, lastStrike, remainingOre;
        private int goals, outcomeFrame;
        private bool wasPaused = true, cashNegative, deadlineWarned, rivalAnnounced, weatherInitialized;
        private Outcome lastOutcome;

        internal GameplayAudio(GameHost host,GameConfig benchmarkConfig=null)
        {this.host=host;this.benchmarkConfig=benchmarkConfig;}

        internal void Reset(GameState state)
        {
            Audio.ResetAfterLoad();
            commands.Clear();
            queueDue.Clear();
            events.Clear();
            seenEvents.Clear();
            motion.Clear();
            transfers.Clear();
            transferExpiry.Clear();
            transferSites.Clear();
            buildingPositions.Clear();
            buildingWork.Clear();
            unfinishedSites.Clear();
            work.Clear();
            activePlants.Clear();
            plantWork.Clear();
            plantActivity.Clear();
            roads.Clear();
            roadIds.Clear();
            roadCells.Clear();
            arrived.Clear();
            depleted.Clear();
            blockers.Clear();
            loops.Clear();
            System.Array.Clear(nearestWorkers, 0, nearestWorkers.Length);
            lastStrike = 0;
            weatherInitialized = false;
            nextScan = routeWarningAt = 0;
            wasPaused = true;
            lastTick = state.Tick;
            snapshotTick = -1;
            remainingOre = state.DepositRemaining;
            lastLedger = state.Ledger.Count==0?0:state.Ledger[state.Ledger.Count-1].Id;
            outcomeFrame = -1;
            Audio.MarkTick(state.Tick);
            lastOutcome = state.Outcome;
            lastPayDay = state.Tick / Config.DayTicks;
            lastServiceDay = state.Town?.LastServiceDay ?? 0;
            cashNegative = state.Cash < 0;
            deadlineWarned = Config.DeadlineTicks-state.Tick<=Config.DayTicks;
            goals = Goals(state);
            rivalAnnounced = host.Rival?.Summary.Finished == true;
            foreach (var command in state.Pending)
                commands[(command.SenderId, command.Sequence)] = Describe(command, true);
            Capture(state, true);
        }

        internal void Submitted(GameCommand command, CommandReceipt receipt)
        {
            Audio.ClaimGesture();
            if (receipt.Status == ReceiptStatus.Rejected) { Audio.Play(SfxId.ui_denied); return; }
            if (receipt.Status == ReceiptStatus.Queued)
                commands.TryAdd((receipt.SenderId, receipt.Sequence), Describe(command, false));
        }

        private static PendingCommand Describe(GameCommand command, bool notified)
        {
            float pitch = 1;
            var cue = command.Kind switch
            {
                CommandKind.PlaceBuilding or CommandKind.PlaceRoadPolyline => SfxId.build_plan,
                CommandKind.CancelSite or CommandKind.RemoveRoad => SfxId.build_cancel,
                CommandKind.OrderGoods or CommandKind.OrderTruck or CommandKind.Industry => SfxId.order_paid,
                CommandKind.Recruit => SfxId.people_order,
                CommandKind.ReplaceRoute or CommandKind.AssignTruck or CommandKind.SetRouteEnabled => SfxId.route_apply,
                CommandKind.SellAtGate => SfxId.None,
                CommandKind.Repair => SfxId.repair_order,
                CommandKind.Freight => command.Freight.Kind switch
                {
                    FreightCommandKind.Track or FreightCommandKind.Bridge or FreightCommandKind.Station or FreightCommandKind.Siding => SfxId.build_plan,
                    FreightCommandKind.CloseLink => SfxId.build_cancel,
                    FreightCommandKind.Order => SfxId.order_paid,
                    _ => SfxId.route_apply
                },
                CommandKind.Town => command.Town.Kind switch
                {
                    TownCommandKind.RecruitWorkers or TownCommandKind.RequestSettlement or TownCommandKind.OrderHouseholdArrival => SfxId.people_order,
                    TownCommandKind.CancelRecruitment or TownCommandKind.CancelSettlement or TownCommandKind.CancelHouseholdArrival => SfxId.people_cancel,
                    _ => SfxId.ui_confirm
                },
                _ => SfxId.ui_confirm
            };
            if (command.Kind == CommandKind.SetRouteEnabled && !command.Enabled ||
                command.Kind == CommandKind.ReplaceRoute && !command.Route.Enabled ||
                command.Freight?.Kind == FreightCommandKind.Route && !command.Freight.Route.Enabled)
                pitch = .8909f;
            return new PendingCommand { Success = cue, Pitch = pitch, At = Time.unscaledTime, Notified = notified };
        }

        internal void Observe(TickResult result)
        {
            if (!result.Advanced || result.Tick <= lastTick) return;
            lastTick = result.Tick;
            Audio.MarkTick(result.Tick);
            foreach (var receipt in result.Commands)
            {
                if (!commands.Remove((receipt.SenderId, receipt.Sequence), out var submitted)) continue;
                if (receipt.Status == ReceiptStatus.Rejected) Audio.Play(SfxId.ui_denied);
                else if (receipt.Status == ReceiptStatus.Accepted) Audio.Play(submitted.Success, pitch: submitted.Pitch);
            }
            if (result.ConstructionChanges != null)
                foreach (var workChange in result.ConstructionChanges)
                {
                    var position = World.Position(workChange.Origin);
                    if (workChange.Started) Audio.Play(SfxId.build_start, workChange.Entity, position);
                    if (workChange.Frame) Audio.Play(SfxId.build_frame, workChange.Entity, position);
                }
            seenEvents.Clear();
            foreach (var item in result.Events)
                if (seenEvents.Add(item.Id)) events.Add(item);

            if (lastOutcome == Outcome.Running && result.Outcome != Outcome.Running)
            {
                outcomeFrame=Time.frameCount;
                Audio.Play(result.Outcome switch
                {
                    Outcome.Won => SfxId.result_win,
                    Outcome.LostDeadline => SfxId.result_deadline,
                    _ => SfxId.result_insolvency
                });
            }
            lastOutcome = result.Outcome;
        }

        internal void Capture(GameState state, bool initial = false)
        {
            if (World == null || state == null) return;
            if(!initial&&snapshotTick==state.Tick&&events.Count==0)return;
            using var profile=SnapshotMarker.Auto();
            snapshotTick=state.Tick;
            var now = Time.unscaledTime;
            buildingWork.Clear();
            unfinishedSites.Clear();
            foreach (var building in state.Buildings)
            {
                buildingPositions[building.Id] = World.Position(building.Origin);
                if(building.Stage<Stage.Ready)unfinishedSites.Add(building.Id);
                if (building.Stage < Stage.Ready && work.TryGetValue(building.Id, out long prior) && prior != building.Work)
                    buildingWork.Add(building.Id);
                if(building.Stage==Stage.Ready&&building.JobId!=0&&IndustryLoop(building.Kind)!=SfxId.None)
                {
                    bool worked=plantWork.TryGetValue(building.Id,out long done)&&done!=building.JobWork;
                    if(worked)plantActivity[building.Id]=now;
                    if(worked&&state.Industry==null&&building.Kind==BuildingKind.Mine&&!initial) StartPlant(building.Id);
                    else if(initial)activePlants[building.Id]=lastTick;
                }
                if(IndustryLoop(building.Kind)!=SfxId.None)plantWork[building.Id]=building.JobWork;
                if(state.Industry==null&&building.Kind==BuildingKind.Mine&&!initial&&state.DepositRemaining<remainingOre)
                    At(SfxId.industry_batch,building.Id);
                work[building.Id] = building.Work;
            }
            remainingOre=state.DepositRemaining;
            roadIds.Clear();
            roadCells.Clear();
            foreach (var edge in state.Roads) Road(edge.Id, edge.A, edge.B);
            if (state.Freight != null)
            {
                foreach (var edge in state.Freight.Links)
                    if (!unfinishedSites.Contains(edge.Id))
                        Road(edge.Id,edge.A,edge.B);
                foreach (var carrier in state.Freight.Carriers)
                    if (carrier.Arrived && arrived.Add(carrier.Id) && !initial)
                        Audio.Play(SfxId.order_arrival,carrier.Id);
            }
            removed.Clear();
            foreach (var edge in roads)
                if (!roadIds.Contains(edge.Key))
                {
                    if(!initial) Audio.Play(SfxId.build_remove,edge.Key,edge.Value);
                    removed.Add(edge.Key);
                }
            foreach (var id in removed) roads.Remove(id);
            if (state.Industry == null) Deposit(state.DepositId,state.DepositRemaining <= 0,initial);
            else foreach (var deposit in state.Industry.Deposits)
                if (deposit.Revealed) Deposit(deposit.Id,deposit.Remaining <= 0,initial);
            if (!initial)
            {
                int currentGoals = Goals(state);
                if (state.Outcome == Outcome.Running && (currentGoals & ~goals) != 0) Audio.Play(SfxId.contract_goal);
                goals |= currentGoals;
                if (state.Outcome == Outcome.Running && state.Cash < 0 && !cashNegative)
                {
                    host.Ui.Toast(host.L.Text("audio.cashWarning"));
                    Audio.Play(SfxId.alert_warning);
                }
                cashNegative=state.Cash<0;
                if(!deadlineWarned&&state.Outcome==Outcome.Running&&Config.DeadlineTicks-state.Tick<=Config.DayTicks)
                {
                    deadlineWarned=true;
                    host.Ui.Toast(host.L.Text("audio.deadlineWarning"));
                    Audio.Play(SfxId.alert_warning);
                }
                for(int i=state.Ledger.Count-1;i>=0;i--)
                {
                    var record=state.Ledger[i];
                    if(record.Id<=lastLedger)break;
                    long day = record.Tick / Config.DayTicks;
                    if (record.Kind != 5 || day <= lastPayDay) continue;
                    lastPayDay = day;
                    Audio.Play(SfxId.payroll);
                }
                if(state.Ledger.Count>0)lastLedger=state.Ledger[state.Ledger.Count-1].Id;
                if (state.Town != null && state.Town.LastServiceDay > lastServiceDay)
                {
                    lastServiceDay=state.Town.LastServiceDay;
                    foreach (var policy in state.Town.Workplaces)
                        if (policy.Served > 0 && policy.Consumed == 0)
                            At(SfxId.service_use,policy.BuildingId);
                }
            }
            foreach (var item in events) Dispatch(state,item,now);
            events.Clear();
        }

        private void Road(long id,CellPos a,CellPos b)
        {
            roadIds.Add(id);
            roads[id]=(World.Position(a)+World.Position(b))*.5f;
            roadCells.Add(a);
            roadCells.Add(b);
        }

        private void Deposit(long id,bool empty,bool initial)
        {
            if(empty&&depleted.Add(id)&&!initial)
            {
                host.Ui.Toast(host.L.Text("reason.DepositDepleted"));
                Audio.Play(SfxId.alert_warning,id);
            }
        }

        private void StartPlant(long entity)
        {
            if(!activePlants.TryGetValue(entity,out var tick)||lastTick-tick>6)
                At(SfxId.industry_start,entity);
            activePlants[entity]=lastTick;
        }

        private int Goals(GameState state)
        {
            int result = state.Cash - state.Advance >= Config.TargetProfit ? 1 : 0;
            if (state.Delivered >= IndustryRules.DeliveryTarget(Config,state)) result |= 2;
            if (state.Town != null && TownPopulation.Permanent(state) >= Config.Town.TargetResidents) result |= 4;
            return result;
        }

        private static RegionalEvent FindEvent(EventState state,long id)
        {
            if (state == null) return null;
            if (state.Crisis?.Id == id) return state.Crisis;
            if (state.Fire?.Id == id) return state.Fire;
            if (state.Accident?.Id == id) return state.Accident;
            foreach (var strike in state.Strikes) if (strike.Id == id) return strike;
            return null;
        }

        private void Dispatch(GameState state, SimulationEvent item,float now)
        {
            long entity = item.EntityId;
            var id = item.Code switch
            {
                "ExpeditionArrived" => SfxId.session_arrival,
                "GoodsArrived" or "TruckArrived" => SfxId.order_arrival,
                "TradeComplete" => SfxId.trade_complete,
                "BuildComplete" => SfxId.build_complete,
                "SteelProduced" or "IndustryProduced" => SfxId.industry_batch,
                "CandidateReady" => SfxId.people_candidate,
                "WorkerHoused" or "WorkerSettled" or "HouseholdHoused" => SfxId.people_settle,
                "WorkerLeaving" or "HouseholdReturning" => SfxId.people_depart,
                "ServiceConsumed" => SfxId.service_use,
                "SurveyComplete" => SfxId.survey_complete,
                "RegionalWarning" or "StrikeRisk" => SfxId.alert_warning,
                "RegionalStarted" => FindEvent(state.Events, entity)?.Kind switch
                {
                    RegionalEventKind.Fire => SfxId.alert_critical,
                    RegionalEventKind.Accident => SfxId.alert_accident,
                    RegionalEventKind.Strike => SfxId.alert_strike,
                    _ => SfxId.alert_crisis
                },
                "RegionalRecovered" or "FireContained" => SfxId.alert_clear,
                "RepairMaterialsUsed" => SfxId.worker_dropoff,
                "RepairWorkCompleted" => SfxId.repair_done,
                _ => SfxId.None
            };
            if(item.Code=="ProductionStart")StartPlant(entity);
            else if (item.Code == "CargoTransferred")
            {
                transfers[entity]=item;
                transferExpiry[entity]=now+2.5f;
                transferSites.Remove(entity);
                if(item.Transfer!=null&&state.Freight!=null)
                    foreach(var carrier in state.Freight.Carriers)
                    {
                        if(carrier.Id!=entity)continue;
                        long peer=item.Transfer.ToInventory==carrier.InventoryId?
                            item.Transfer.FromInventory:item.Transfer.ToInventory;
                        foreach(var inventory in state.Inventories)
                            if(inventory.Id==peer)
                            {
                                transferSites[entity]=World.Position(inventory.Location);
                                break;
                            }
                        break;
                    }
            }
            else if (item.Code is "PassengersBoarded" or "PassengersUnloaded" or "WorkersArrived")
            {
                foreach (var vehicle in state.Vehicles)
                    if (vehicle.Kind == VehicleKind.Bus && World.TryAudioPose(vehicle.Id,out var position,out _,out _,out _))
                    {
                        Audio.Play(SfxId.bus_door,vehicle.Id,position);
                        break;
                    }
            }
            else if (id != SfxId.None)
            {
                if(id==SfxId.industry_batch){activePlants[entity]=lastTick;plantActivity[entity]=now;}
                if (item.Code == "RepairMaterialsUsed" || item.Code == "RepairWorkCompleted")
                    entity = FindEvent(state.Events,entity)?.TargetId ?? entity;
                At(id,entity);
            }
        }

        private void At(SfxId id,long entity)
        {
            if (!World.TryAudioPose(entity,out var position,out _,out _,out _))
                buildingPositions.TryGetValue(entity,out position);
            Audio.Play(id,entity,position);
        }

        internal void Frame(GameState state, WeatherFrame weather,bool inMenu,bool paused,bool suspended)
        {
            using var profile=FrameMarker.Auto();
            float now=Time.unscaledTime;
            queueDue.Clear();
            Audio.Suspend(suspended);
            if (!suspended)
            {
                foreach (var entry in commands)
                    if (!entry.Value.Notified && now-entry.Value.At>=.12f) queueDue.Add(entry.Key);
                foreach (var key in queueDue)
                {
                    var entry=commands[key];
                    entry.Notified=true;
                    commands[key]=entry;
                    Audio.Play(SfxId.ui_queue);
                }
            }
            if (state==null||World==null||inMenu||suspended)
            {
                World?.Wildlife?.DiscardSounds();
                Audio.SilenceWorld(true);
                wasPaused=true;
                return;
            }
            Audio.SetListener(World,host.CameraController);
            if (!rivalAnnounced && host.Rival?.Summary.Finished==true &&
                host.Ui.Page is "outcome" or "contract")
            {
                var rival=host.Rival.Summary;
                if (outcomeFrame!=Time.frameCount)
                    Audio.Play(rival.Failure==RivalFailure.None?SfxId.rival_result:SfxId.ui_denied);
                rivalAnnounced=true;
            }
            bool scan=now>=nextScan;
            if (scan)
            {
                nextScan=now+.1f;
                loops.Clear();
                if (!paused) ScanWorkers(state);
                Ambience(state,weather);
            }
            if (paused)
            {
                World.Wildlife?.DiscardSounds();
                if (!wasPaused) Audio.SilenceWorld(false);
                wasPaused=true;
                return;
            }
            foreach (var vehicle in state.Vehicles)
            {
                if (state.Freight!=null&&vehicle.Kind==VehicleKind.Truck)continue;
                var loop=vehicle.Kind switch { VehicleKind.Bus=>SfxId.bus_move_loop,
                    VehicleKind.Machine=>SfxId.machine_move_loop,_=>SfxId.truck_move_loop };
                Actor(vehicle.Id,loop,vehicle.InventoryId,vehicle.Assigned||vehicle.OrderId!=0||
                    vehicle.Kind==VehicleKind.Machine&&vehicle.TargetId!=0,scan,now);
                if(scan&&vehicle.Kind==VehicleKind.Truck)RouteBlocker(vehicle.Id,vehicle.Status switch
                {
                    VehicleStatus.WaitingNoPath=>Reason.NoPath,
                    VehicleStatus.WaitingDestinationFull=>Reason.DestinationFull,
                    VehicleStatus.WaitingCargo=>Reason.WaitingCargo,
                    _=>Reason.None
                },(float)host.Clock.ActiveRealSeconds);
            }
            if (state.Freight != null)
                foreach (var carrier in state.Freight.Carriers)
                {
                    if (!carrier.Arrived) continue;
                    bool train=carrier.Class==FreightClass.Train;
                    Actor(carrier.Id,train?SfxId.train_move_loop:SfxId.truck_move_loop,carrier.InventoryId,
                        carrier.RouteId!=0,scan,now);
                    if (scan) RouteBlocker(carrier.Id,carrier.Reason,(float)host.Clock.ActiveRealSeconds);
                }
            foreach (var worker in nearestWorkers)
                if (worker!=null) WorkerFrame(worker,now);
            if (scan)
            {
                foreach (var building in state.Buildings)
                {
                    var id=buildingWork.Contains(building.Id)?SfxId.build_work_loop:
                        plantActivity.TryGetValue(building.Id,out float at)&&now-at<=.25f?IndustryLoop(building.Kind):SfxId.None;
                    if (id!=SfxId.None) Loop(id,building.Id,World.Position(building.Origin));
                }
                if (EventRules.Active(state.Events?.Fire))
                {
                    var fire=state.Events.Fire;
                    Loop(SfxId.fire_loop,fire.Id,World.Position(fire.Center));
                }
                if (state.Events?.Accident?.Repair is RepairOrder repair && repair.MaterialsTick>0 &&
                    EventRules.Active(state.Events.Accident))
                    if (buildingPositions.TryGetValue(state.Events.Accident.TargetId,out var position))
                        Loop(SfxId.build_work_loop,repair.Id,position);
                Audio.UpdateWorldLoops(loops);
            }
            if(state.Outcome==Outcome.Running)World.Wildlife?.PlaySounds(Audio);
            else Audio.FadeWildlifeVoices(true);
            wasPaused=false;
        }

        internal void Suspend()
        {
            Audio.Suspend(true);
            transfers.Clear();
            transferExpiry.Clear();
            transferSites.Clear();
            events.Clear();
            wasPaused=true;
        }

        private void Ambience(GameState state,WeatherFrame weather)
        {
            var focus=World.CellAt(host.CameraController.Target);
            int forest=0,water=0;
            for (int y=-2;y<=2;y++)
                for (int x=-2;x<=2;x++)
                {
                    var cell=new CellPos(focus.X+x,focus.Y+y);
                    if (!state.InBounds(cell)) continue;
                    var surface=state.Cells[state.Index(cell)].Surface;
                    if (surface==Surface.Forest) forest++;
                    if (surface==Surface.Water) water++;
                }
            Audio.SetLoop(SfxId.amb_wind,0,default,.55f+weather.Storm*.45f);
            Audio.SetLoop(SfxId.amb_forest,0,default,Mathf.Clamp01(forest/12f));
            Audio.SetLoop(SfxId.amb_water,0,default,Mathf.Clamp01(water/12f));
            Audio.SetLoop(SfxId.amb_rain,0,default,weather.Rain);
            Audio.SetLoop(SfxId.amb_snow,0,default,weather.Snow);
            if(!weatherInitialized)
            {
                weatherInitialized=true;
                lastStrike=weather.Strike;
            }
            else if (weather.Strike!=0&&weather.Strike!=lastStrike)
            {
                if (!wasPaused) Audio.Play(SfxId.amb_thunder,weather.Strike);
                lastStrike=weather.Strike;
            }
        }

        private void Loop(SfxId id,long entity,Vector3 position)
        {
            float gain=Audio.RangeScore(id,position);
            if (gain>.001f) loops.Add(new AudioPresenter.LoopCandidate{Id=id,Entity=entity,Position=position,Gain=gain});
        }

        private static SfxId IndustryLoop(BuildingKind kind) => kind switch
        {
            BuildingKind.Mine=>SfxId.mine_iron_loop,BuildingKind.CoalMine=>SfxId.mine_coal_loop,
            BuildingKind.LoggingCamp=>SfxId.logging_loop,BuildingKind.Sawmill=>SfxId.sawmill_loop,
            BuildingKind.Steelworks=>SfxId.furnace_loop,BuildingKind.PartsPlant=>SfxId.machinery_loop,
            BuildingKind.OilField=>SfxId.oilfield_loop,BuildingKind.Refinery=>SfxId.refinery_loop,
            BuildingKind.FurnitureFactory=>SfxId.furniture_loop,BuildingKind.ChemicalPlant=>SfxId.chemical_loop,
            _=>SfxId.None
        };

        private void Actor(long id,SfxId movingLoop,long inventory,bool active,bool scan,float now)
        {
            if (!World.TryAudioPose(id,out var position,out _,out var cargo,out var tip)) return;
            motion.TryGetValue(id,out var previous);
            bool train=movingLoop==SfxId.train_move_loop;
            bool hasPrior=previous.Initialized&&!wasPaused;
            bool moved=previous.Initialized&&(position-previous.Position).sqrMagnitude>.00001f;
            if (moved) previous.LastMovement=now;
            if(wasPaused&&previous.Moving)previous.LastMovement=now;
            bool moving=moved||previous.Initialized&&previous.Moving&&now-previous.LastMovement<.18f;
            if (hasPrior&&previous.Moving!=moving)
                Audio.Play(train?(moving?SfxId.train_coupler:SfxId.train_brake):
                    (moving?SfxId.road_pullaway:SfxId.road_brake),id,position);
            if (hasPrior&&(previous.Tip<2)!=(tip<2)) Audio.Play(SfxId.tipper_hydraulic,id,position);
            if (transfers.TryGetValue(id,out var transfer))
            {
                bool expired=now>transferExpiry[id];
                bool atSite=!transferSites.TryGetValue(id,out var site)||(position-site).sqrMagnitude<=256;
                if (!expired&&atSite&&(!moving||Mathf.Abs(cargo-previous.Cargo)>.005f))
                {
                    var data=transfer.Transfer;
                    bool load=data==null?cargo>=previous.Cargo:data.ToInventory==inventory;
                    var cue=data!=null&&data.Resource is Resource.Coal or Resource.IronOre?SfxId.cargo_bulk:
                        train?SfxId.freight_lift:load?SfxId.cargo_load:SfxId.cargo_unload;
                    Audio.Play(cue,id,position);
                    expired=true;
                }
                if (expired) { transfers.Remove(id);transferExpiry.Remove(id);transferSites.Remove(id); }
            }
            if (scan && (moving||active&&!train))
                Loop(moving?movingLoop:SfxId.road_idle_loop,id,position);
            previous.Position=position;
            previous.Cargo=cargo;
            previous.Tip=tip;
            previous.Moving=moving;
            previous.Initialized=true;
            motion[id]=previous;
        }

        private void ScanWorkers(GameState state)
        {
            System.Array.Clear(nearestWorkers,0,nearestWorkers.Length);
            var focus=host.CameraController.Target;
            foreach (var worker in state.Workers)
            {
                if (!worker.Employed||!World.TryAudioPose(worker.Id,out var position,out _,out _,out _)) continue;
                float distance=(position-focus).sqrMagnitude;
                if (distance>400) continue;
                int i=0;
                while (i<nearestWorkers.Length&&nearestWorkers[i]!=null&&workerDistance[i]<=distance)i++;
                if (i==nearestWorkers.Length) continue;
                for (int j=nearestWorkers.Length-1;j>i;j--) {nearestWorkers[j]=nearestWorkers[j-1];workerDistance[j]=workerDistance[j-1];}
                nearestWorkers[i]=worker;
                workerDistance[i]=distance;
            }
        }

        private void WorkerFrame(Worker worker,float now)
        {
            if (!World.TryAudioPose(worker.Id,out var position,out var phase,out var cargo,out _)) return;
            motion.TryGetValue(worker.Id,out var previous);
            bool atGoal=worker.Motion.Path.Count==0&&worker.Task is WorkerTask.ToHousing or WorkerTask.Settle or WorkerTask.ToDeparture;
            if (previous.Initialized&&!wasPaused)
            {
                if ((int)(previous.Phase/Mathf.PI)!=(int)(phase/Mathf.PI)&&(position-previous.Position).sqrMagnitude>.00001f)
                    Audio.Play(roadCells.Contains(World.CellAt(position))?SfxId.step_road:SfxId.step_gravel,worker.Id,position);
                if (previous.Cargo<.05f&&cargo>=.05f) Audio.Play(SfxId.worker_pickup,worker.Id,position);
                if (previous.Cargo>.05f&&cargo<=.05f) Audio.Play(SfxId.worker_dropoff,worker.Id,position);
                if (atGoal&&!previous.WasAtGoal&&(position-previous.Position).sqrMagnitude<.09f)
                    Audio.Play(SfxId.worker_door,worker.Id,position);
            }
            motion[worker.Id]=new MotionSound{Initialized=true,Position=position,Phase=phase,Cargo=cargo,WasAtGoal=atGoal,LastMovement=now};
        }

        private void RouteBlocker(long id,Reason reason,float now)
        {
            bool blocked=reason is Reason.NoPath or Reason.DestinationFull or Reason.WaitingCargo or Reason.NoPassingSiding;
            blockers.TryGetValue(id,out var prior);
            if (!blocked)
            {
                if (prior.Heard) Audio.Play(SfxId.alert_clear,id);
                blockers.Remove(id);
                return;
            }
            if (prior.Reason!=reason) prior=new Blocker{Reason=reason,Since=now};
            if (!prior.Heard&&now-prior.Since>=3&&now>=routeWarningAt&&host.Selection==id)
            {
                routeWarningAt=now+4;
                prior.Heard=true;
                host.Ui.Toast(host.L.Text("reason."+reason));
                Audio.Play(SfxId.alert_warning,id);
            }
            blockers[id]=prior;
        }
    }
}
