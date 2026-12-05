using System;
using System.Collections.Generic;

namespace VectorLogistics.Core
{
    public enum CommandKind { PlaceBuilding=0, PlaceRoadPolyline=1, CancelSite=2, RemoveRoad=3, OrderGoods=4, OrderTruck=5, Recruit=6, ReplaceRoute=7, AssignTruck=8, SetRouteEnabled=9, SellAtGate=10, Freight=11, Town=12, Industry=13, Repair=14 }
    [Serializable]
    public sealed class GameCommand
    {
        public int ProtocolVersion=1;
        public long SenderId=1;
        public ulong Sequence;
        public long TargetTick;
        public CommandKind Kind;
        public BuildingKind Building;
        public CellPos Origin, Access;
        public int Rotation;
        public long EntityId, Quantity, ExpectedRevision;
        public bool Enabled;
        public List<CellPos> Cells = new List<CellPos>();
        public List<GoodsLine> Goods = new List<GoodsLine>();
        public List<long> HousingIds = new List<long>();
        public Route Route = new Route();
        [VersionedExtension] public FreightCommand Freight;
        [VersionedExtension] public TownCommand Town;
        [VersionedExtension] public IndustryCommand Industry;
        [VersionedExtension] public RepairCommand Repair;
    }
}
