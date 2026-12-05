using System;
using System.Collections.Generic;

namespace VectorLogistics.Core
{
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class VersionedExtensionAttribute : Attribute { }

    public enum FreightClass { Truck, DumpTruck, Train }
    public enum FreightCommandKind { Track, Bridge, Station, Siding, CloseLink, Route, Assign, Order }
    public enum FreightWait { Full, Immediate, Percent }

    [Serializable]
    public sealed class FreightCommand
    {
        public FreightCommandKind Kind;
        public TransportMode Mode;
        public FreightClass Class;
        public long RouteId;
        public FreightRoute Route = new FreightRoute();
    }

    [Serializable]
    public sealed class FreightOperation
    {
        public OperationKind Kind;
        public Resource Resource;
        public FreightWait Wait;
        public int Quantity = 10, Percent = 100, Timeout = 250;
        public bool OwnOnly;
    }

    [Serializable]
    public sealed class FreightStop
    {
        public long BuildingId;
        public List<FreightOperation> Operations = new List<FreightOperation>();
    }

    [Serializable]
    public sealed class FreightRoute
    {
        public long Id;
        public int Revision, Priority;
        public string Name = "";
        public TransportMode Mode;
        public bool Enabled;
        public List<FreightStop> Stops = new List<FreightStop>();
    }

    [Serializable]
    public sealed class FreightLink
    {
        public long Id;
        public CellPos A, B;
        public TransportMode Mode;
        public bool Bridge, Closing;
        public int Length, Slope;
        public CellPos Other(CellPos cell) => A.Equals(cell) ? B : A;
    }

    [Serializable]
    public sealed class FreightCarrier
    {
        public long Id, InventoryId, DueTick, HomeStation;
        public FreightClass Class;
        public CellPos Cell, Facing;
        public bool Arrived, Visiting, TrainReversed;
        public int Revision, Stop, Operation, Goal = -1, Transferred, WaitTicks, ServiceTicks;
        public int Progress, PathIndex;
        public long RouteId, RequestedRouteId, ReservationId, RequestedTick, PathVersion;
        public long BlockingId, BlockerEntity;
        public Reason Reason;
        public int Deliveries, Steps, BridgeCrossings;
        public List<long> Path = new List<long>();
        public long TraversedLink, TailLink;
        public int RoadBay = -1;
        public long RoadBerth;
    }

    [Serializable]
    public sealed class FreightTransferEvent
    {
        public long FromInventory, ToInventory, LotId, ParentId, ProductionId, SourceEventId, Quantity;
        public Resource Resource;
        public Origin Origin;
    }

    [Serializable]
    public sealed class FreightDemand
    {
        public long RouteId, BuildingId, Since;
        public Resource Resource;
        public bool OwnOnly;
    }

    [Serializable]
    public sealed class FreightNetwork
    {
        public List<FreightLink> Links = new List<FreightLink>();
        public List<FreightCarrier> Carriers = new List<FreightCarrier>();
        public List<FreightRoute> Routes = new List<FreightRoute>();
        public List<CellPos> Sidings = new List<CellPos>();
        public List<FreightDemand> Demand = new List<FreightDemand>();
    }

    public static class FreightRules
    {
        public const string Version = "m1.1";
        public const int RoadLimit = 60, TrainLimit = 10, RouteLimit = 96, LinkLimit = 2048;
        public const int MaxStops = 32, MaxOperations = 8, AgingTicks = 120, Quantum = 4;
        public const int MaxBridgeSpan = 16, TrainTail = 3200, TrainBerthInset = 2250;
        public const int StationCapacity = 120, RoadBays = 5;
        public static TransportMode Mode(FreightClass kind) => kind == FreightClass.Train ? TransportMode.Rail : TransportMode.Road;
        public static int Capacity(FreightClass kind) => kind == FreightClass.Train ? 24 : kind == FreightClass.DumpTruck ? 16 : 10;
        public static int Speed(FreightClass kind) => kind == FreightClass.Train ? 900 : kind == FreightClass.DumpTruck ? 650 : 800;
        public static bool Compatible(FreightClass kind, Resource resource) => kind != FreightClass.DumpTruck || resource == Resource.IronOre || resource == Resource.Coal;
        public static int Price(FreightClass kind) => kind == FreightClass.Train ? 85000 : kind == FreightClass.DumpTruck ? 50000 : 55000;
        public static bool IsLinkSite(BuildingKind kind) => kind >= BuildingKind.TrackWorks && kind <= BuildingKind.BridgeSixteen;
        public static bool IsLinear(BuildingKind kind) => kind == BuildingKind.Road || IsLinkSite(kind);
        public static BuildingDefinition Definition(BuildingKind kind)
        {
            if (kind == BuildingKind.FreightStation)
                return new BuildingDefinition { Kind = kind, Width = 1, Height = 1, Fee = 22000, Boards = 6, Steel = 3, Work = 240 };
            if (kind == BuildingKind.TrackWorks)
                return new BuildingDefinition { Kind = kind, Width = 1, Height = 1, Fee = 750, Boards = 1, Steel = 1, Work = 30 };
            if (!IsLinkSite(kind)) throw new InvalidOperationException("ConfigInvalid");
            int span = (int)kind - (int)BuildingKind.BridgeTwo + 2;
            return new BuildingDefinition { Kind = kind, Width = 1, Height = 1, Fee = 3800 * span, Boards = 2 * span, Steel = 2 * span, Work = 50 * span };
        }

        public static int LoadGoal(FreightOperation op, int aboard, int free, int available)
        {
            int maximum = Math.Min(op.Quantity, free);
            if (op.Wait == FreightWait.Immediate) return Math.Min(maximum, available);
            if (op.Wait == FreightWait.Percent) return Math.Max(0, (op.Percent * (aboard + maximum) + 99) / 100 - aboard);
            return maximum;
        }
    }
}
