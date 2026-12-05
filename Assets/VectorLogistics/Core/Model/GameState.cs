using System;
using System.Collections.Generic;

namespace VectorLogistics.Core
{
    public enum Resource { Boards=0, Steel=1, IronOre=2, Coal=3, Food=4, HouseholdGoods=5, Timber=6, CrudeOil=7, PetroleumProducts=8, MachineParts=9, Furniture=10, IndustrialChemicals=11 }
    public enum Origin { StarterImported=0, MarketImported=1, OwnExtracted=2, OwnProduced=3 }
    public enum Surface { Ground=0, Water=1, Mountain=2, Forest=3 }
    public enum BuildingKind { Camp=0, Warehouse=1, Bunkhouse=2, Mine=3, Steelworks=4, Road=5, Gate=6, RecoveryCache=7, FreightStation=8, TrackWorks=9, BridgeTwo=10, BridgeThree=11, BridgeFour=12, BridgeFive=13, BridgeSix=14, BridgeSeven=15, BridgeEight=16, BridgeNine=17, BridgeTen=18, BridgeEleven=19, BridgeTwelve=20, BridgeThirteen=21, BridgeFourteen=22, BridgeFifteen=23, BridgeSixteen=24, Residence=25, Canteen=26, Shop=27, Clinic=28, CoalMine=29, LoggingCamp=30, OilField=31, Sawmill=32, Refinery=33, PartsPlant=34, FurnitureFactory=35, ChemicalPlant=36 }
    public enum Stage { Site=0, Frame=1, Ready=2, Cancelled=3 }
    public enum VehicleKind { Truck=0, Machine=1, Bus=2 }
    public enum WorkerTask { Idle=0, Pickup=1, Deliver=2, Build=3, Produce=4, Return=5, ToHousing=6, Service=7, Settle=8, ToDeparture=9 }
    public enum VehicleStatus { Idle=0, ToStop=1, QueuedForService=2, Servicing=3, WaitingNoPath=4, WaitingDestinationFull=5, WaitingCargo=6, WaitingLane=7, WaitingToDepart=8 }
    public enum Outcome { Running=0, Won=1, LostDeadline=2, LostInsolvency=3 }
    public enum OrderKind { Goods=0, Truck=1, Hire=2 }
    public enum OrderStatus { Paid=0, InTransit=1, AtGate=2, Boarding=3, Arrived=4 }
    public enum OperationKind { Load=0, Unload=1 }
    public enum WaitMode { FullRequested=0, Immediate=1 }
    public enum ReceiptStatus { Queued=0, Accepted=1, Rejected=2 }
    public enum TransportMode { Road=0, Rail=1 }
    public enum Profession { Universal=0, Industrial=1, Service=2 }
    public enum Reason {
        None=0, InsufficientCash=1, InsufficientMaterials=2, NoArrivedWorkers=3, NoHousing=4,
        WorkerLimit=5, VehicleLimit=6, RouteLimit=7, InvalidPlacement=8, SlopeExceeded=9, NoPath=10,
        DestinationFull=11, WaitingCargo=12, WaitingLane=13, DepositDepleted=14, InvalidOrigin=15,
        ImportResaleForbidden=16, StaleRouteRevision=17, DuplicateCommandConflict=18, SessionCommandLimit=19,
        GenerationInvariantFailed=20, SaveDiskFull=21, SavePermissionDenied=22, SaveWriteFailed=23,
        SaveChecksumMismatch=24, SaveVersionUnsupported=25, SaveLimitsExceeded=26, SaveInvariantFailed=27,
        ConfigInvalid=28, GraphicsUnavailable=29, InvalidCommand=30, Terminal=31, ExpeditionPending=32,
        Queued=33, Servicing=34, RoadClosing=35, InvalidInput=36, NoPassingSiding=37, BerthTooShort=38, FreightIncompatible=39, FreightUnderConstruction=40, ShiftEnded=41, WrongProfession=42, NoFood=43, NoServiceStaff=44, SettlementNotReady=45, WaitingBus=46, WageOverdue=47, NoResidents=48, SurveyUnavailable=49, SurveyInProgress=50, SurveyAlreadyOrdered=51, QuoteChanged=52, SurveyRequired=53,
        EventFire=54, EventStrike=55, EventAccident=56, RepairUnavailable=57
    }

    [Serializable]
    public struct CellPos : IEquatable<CellPos>, IComparable<CellPos>
    {
        public int X, Y;
        public CellPos(int x, int y) { X=x; Y=y; }
        public bool Equals(CellPos p) { return X==p.X && Y==p.Y; }
        public override bool Equals(object p) { return p is CellPos && Equals((CellPos)p); }
        public override int GetHashCode() { return unchecked(Y*128+X); }
        public int CompareTo(CellPos p) { int c=Y.CompareTo(p.Y); return c!=0?c:X.CompareTo(p.X); }
        public static int Distance(CellPos a, CellPos b) { return Math.Abs(a.X-b.X)+Math.Abs(a.Y-b.Y); }
    }
    [Serializable] public struct Cell { public int HeightDm; public Surface Surface; }
    [Serializable] public sealed class Motion
    {
        public CellPos Cell;
        public List<CellPos> Path = new List<CellPos>();
        public long Progress;
    }
    [Serializable] public sealed class Building
    {
        public long Id;
        public BuildingKind Kind;
        public CellPos Origin, Access, RoadEnd;
        public int Rotation;
        public Stage Stage;
        public long InventoryId, Work, StageWork, JobId, JobWork, ReadyTick;
        public bool Committed;
    }
    [Serializable] public sealed class Worker
    {
        public long Id, InventoryId, HousingId;
        public bool Employed;
        public int Mood=75;
        public WorkerTask Task;
        public long TargetId, ReservationId, ReturnInventoryId;
        public Motion Motion = new Motion();
        public Profession Profession;
        public long Wage,EmployedSinceTick;
        public int BedSlot;
    }
    [Serializable] public sealed class Vehicle
    {
        public long Id;
        public VehicleKind Kind;
        public VehicleStatus Status;
        public Motion Motion = new Motion();
        public long InventoryId, TargetId, OrderId, EdgeId, GraphVersion, FirstWaitingTick, ParkedAt;
        public bool Assigned;
        public int RouteRevision, StopIndex, OperationIndex, EffectiveTarget=-1, Transferred, WaitTicks, ServiceTicks;
        public long ReservationId;
        public int BaySlot=-1;
    }
    [Serializable] public sealed class Inventory
    {
        public long Id, OwnerId, Capacity;
        public CellPos Location;
        public long[] ResourceCaps = new long[] { 4096,4096,4096,4096 };
    }
    [Serializable] public sealed class Lot
    {
        public long Id, InventoryId;
        public Resource Resource;
        public long Quantity;
        public Origin Origin;
        public long SourceEventId, ProductionId, ParentId;
    }
    [Serializable] public sealed class Reservation
    {
        public long Id, OwnerId, LotId, DestinationInventoryId, Quantity;
        public Resource Resource;
    }
    [Serializable] public sealed class RoadEdge
    {
        public long Id;
        public CellPos A,B;
        public bool Closing;
        public TransportMode Mode;
    }
    [Serializable] public sealed class RouteOperation
    {
        public OperationKind Kind;
        public Resource Resource;
        public int Quantity=10;
        public bool OwnOnly;
        public WaitMode Wait;
        public int Timeout=250;
    }
    [Serializable] public sealed class RouteStop
    {
        public long Id, BuildingId;
        public List<RouteOperation> Operations = new List<RouteOperation>();
    }
    [Serializable] public sealed class Route
    {
        public long Id;
        public string Name="";
        public int Revision;
        public bool Enabled;
        public List<RouteStop> Stops = new List<RouteStop>();
    }
    [Serializable] public sealed class GoodsLine { public Resource Resource; public long Quantity; }
    [Serializable] public sealed class ExternalOrder
    {
        public long Id, CommandSequence;
        public OrderKind Kind;
        public OrderStatus Status;
        public long Quantity, DueTick, ReservedHousingId;
        public List<GoodsLine> Goods = new List<GoodsLine>();
        public List<long> EntityIds = new List<long>();
        public List<int> ReservedBedSlots = new List<int>();
        [VersionedExtension] public IndustryOrderCost IndustryCost;
    }
    [Serializable] public sealed class LedgerEntry
    {
        public long Id, Tick, Delta, SourceId, Before, After;
        public int Kind;
    }
    [Serializable] public sealed class Obligation
    {
        public long Id, DueTick, EntityId, Amount, Paid, Unpaid;
        public int Kind;
    }
    [Serializable] public sealed class ResourceAccount
    {
        public long Initial, Imports, Produced, RecipeConsumed, ConstructionConsumed, Exported, Lost;
    }
    [Serializable] public sealed class ProductionReceipt
    {
        public long Id, BuildingId, OreLotId, CoalLotId, OreQuantity, CoalQuantity, SteelQuantity;
        public bool Completed;
        public long WipInventoryId;
        public List<InputPortion> Inputs = new List<InputPortion>();
    }
    [Serializable] public sealed class InputPortion { public long LotId, Quantity; public Resource Resource; public Origin Origin; }
    [Serializable] public sealed class HandoverReceipt
    {
        public long Id, LotId, ProductionId, Quantity, Tick, IncomeEventId;
    }
    [Serializable] public sealed class CommandReceipt
    {
        public long SenderId;
        public ulong Sequence;
        public string PayloadHash="";
        public long TargetTick;
        public ReceiptStatus Status;
        public Reason Reason;
        public List<long> CreatedIds = new List<long>();
        public long RequiredCash,AvailableCash;
    }
    [Serializable] public sealed class GameState
    {
        public int SchemaVersion=1;
        public string RulesVersion="m0.1";
        public int GeneratorVersion=3;
        public string PresetId="", ConfigHash="";
        public uint Seed;
        public long Tick, NextId=1;
        public uint WorldRngState, EventRngState;
        public int ExpeditionState;
        public long ExpeditionProgress;
        public List<long> StarterReservedIds = new List<long>();
        public Cell[] Cells = new Cell[0];
        public long DepositId, DepositRemaining;
        public CellPos DepositAnchor = new CellPos(25,18);
        public List<Building> Buildings = new List<Building>();
        public List<Worker> Workers = new List<Worker>();
        public List<Vehicle> Vehicles = new List<Vehicle>();
        public List<Inventory> Inventories = new List<Inventory>();
        public List<Lot> Lots = new List<Lot>();
        public List<Reservation> Reservations = new List<Reservation>();
        public List<RoadEdge> Roads = new List<RoadEdge>();
        public long GraphVersion;
        public Route Route = new Route();
        public List<ExternalOrder> Orders = new List<ExternalOrder>();
        public List<LedgerEntry> Ledger = new List<LedgerEntry>();
        public List<Obligation> Obligations = new List<Obligation>();
        public ResourceAccount[] Resources = { new ResourceAccount(),new ResourceAccount(),new ResourceAccount(),new ResourceAccount() };
        public List<ProductionReceipt> Production = new List<ProductionReceipt>();
        public List<HandoverReceipt> Handovers = new List<HandoverReceipt>();
        public List<GameCommand> Pending = new List<GameCommand>();
        public List<CommandReceipt> Receipts = new List<CommandReceipt>();
        public long Advance, Cash, NegativeTicks, LastAccrualDay, Delivered;
        public Outcome Outcome;
        public long TerminalTick;
        public bool TerminalVictoryPredicate, TerminalDebtPredicate, TerminalDeadlinePredicate;
        [VersionedExtension] public FreightNetwork Freight;
        [VersionedExtension] public TownState Town;
        [VersionedExtension] public IndustryState Industry;
        [VersionedExtension] public EventState Events;

        public int WorldSize => GeneratorVersion == 4 ? IndustryRules.WorldSize : 128;
        public bool InBounds(CellPos point) => point.X >= 0 && point.X < WorldSize && point.Y >= 0 && point.Y < WorldSize;
        public int Index(CellPos point) => point.Y * WorldSize + point.X;
    }
    public sealed class TickResult
    {
        public long Tick;
        public bool Advanced;
        public Outcome Outcome;
        public List<CommandReceipt> Commands = new List<CommandReceipt>();
        public List<SimulationEvent> Events = new List<SimulationEvent>();
        public List<ConstructionPresentationChange> ConstructionChanges;
        public byte[] DailyHash;
    }
    public readonly struct ConstructionPresentationChange
    {
        public readonly long Entity;
        public readonly CellPos Origin;
        public readonly bool Started, Frame;
        public ConstructionPresentationChange(long entity,CellPos origin,bool started,bool frame)
        {Entity=entity;Origin=origin;Started=started;Frame=frame;}
    }
    public sealed class SimulationEvent { public long Id,Tick,EntityId; public string Code; [VersionedExtension] public FreightTransferEvent Transfer; }
    public sealed class LogicalSnapshot { public GameState State; }
    public sealed class PresentationSnapshot { public GameState State; }
}
