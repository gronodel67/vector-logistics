using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
namespace VectorLogistics.Core
{
    public sealed partial class Simulation
    {
        private int RoadPlanLimit => s.Industry==null?257:511;
        private int CommandHistoryLimit => s.Industry==null?65536:IndustryRules.HistoryLimit;
        internal static long CommandHorizon(GameState state) => state.Industry==null?36000:IndustryRules.Horizon;
        private bool CanAddBuilding(BuildingKind kind) =>
            s.Buildings.Count(b=>b.Stage!=Stage.Cancelled)<TownRules.BuildingLimit(config) &&
            (s.Industry==null || !IndustryRules.IsProduction(kind) ||
             s.Buildings.Count(b=>b.Stage!=Stage.Cancelled && IndustryRules.IsProduction(b.Kind))<IndustryRules.IndustrialLimit);

        public CommandReceipt Enqueue(GameCommand input)
        {
            if(input==null)return Rejected(null,Reason.InvalidCommand);
            if(input.Cells==null || input.Goods==null || input.HousingIds==null || input.Route==null || input.Route.Stops==null ||
                input.Cells.Count>RoadPlanLimit || input.Goods.Count>(s.Town==null?4:6) || input.HousingIds.Count>(s.Town==null?20:300) || input.Route.Stops.Count>256 ||
                input.Route.Name==null || Encoding.UTF8.GetByteCount(input.Route.Name)>256 || input.Route.Stops.Any(x=>x==null || x.Operations==null || x.Operations.Count>16 || x.Operations.Any(y=>y==null)))return Rejected(input,Reason.InvalidCommand);
            if (!ValidFreightPayload(input) || !ValidTownPayload(input) || !ValidIndustryPayload(input) || !ValidRepairPayload(input) || (s.Events==null && input.Repair!=null) || (s.Industry==null && input.Industry!=null)) return Rejected(input,Reason.InvalidCommand);
            string hash=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(input));
            var prior=s.Receipts.FirstOrDefault(x=>x.SenderId==input.SenderId && x.Sequence==input.Sequence);
            if(prior!=null)return prior.PayloadHash==hash?CanonicalStateWriter.Clone(prior):Rejected(input,Reason.DuplicateCommandConflict);
            if(s.Outcome!=Outcome.Running)return Rejected(input,Reason.Terminal);
            if(input.ProtocolVersion!=1 || input.SenderId!=1 || input.Sequence==0 || input.Sequence>long.MaxValue || !Enum.IsDefined(typeof(CommandKind),input.Kind) ||
                input.TargetTick<=s.Tick || s.Industry!=null && input.TargetTick>config.DeadlineTicks || input.TargetTick-s.Tick>CommandHorizon(s) || input.Quantity<0 || input.Quantity>4096 || input.EntityId<0 ||
                s.Receipts.Any(x=>x.SenderId==input.SenderId && x.Sequence>input.Sequence))return Rejected(input,Reason.InvalidCommand);
            if(s.Receipts.Count>=CommandHistoryLimit)return Rejected(input,Reason.SessionCommandLimit);
            if(s.Pending.Count>=4096)
            {
                var limited=new CommandReceipt{SenderId=input.SenderId,Sequence=input.Sequence,PayloadHash=hash,TargetTick=input.TargetTick,Status=ReceiptStatus.Rejected,Reason=Reason.SessionCommandLimit};s.Receipts.Add(limited);return CanonicalStateWriter.Clone(limited);
            }
            var receipt=new CommandReceipt {SenderId=input.SenderId,Sequence=input.Sequence,PayloadHash=hash,TargetTick=input.TargetTick,Status=ReceiptStatus.Queued,Reason=Reason.Queued};
            s.Pending.Add(CanonicalStateWriter.Clone(input));s.Receipts.Add(receipt);return CanonicalStateWriter.Clone(receipt);
        }
        private static CommandReceipt Rejected(GameCommand c,Reason reason)
        {return new CommandReceipt {SenderId=c==null?0:c.SenderId,Sequence=c==null?0:c.Sequence,TargetTick=c==null?0:c.TargetTick,Status=ReceiptStatus.Rejected,Reason=reason};}
        private bool CanPay(long amount) {return amount>=0 && amount<=Math.Max(0,s.Cash);}
        private Reason CashRejected(CommandReceipt receipt,long cost){receipt.RequiredCash=cost;receipt.AvailableCash=Math.Max(0,s.Cash);return Reason.InsufficientCash;}
        private Reason ValidateRoadPlan(System.Collections.Generic.List<CellPos> cells,out System.Collections.Generic.List<Tuple<CellPos,CellPos>> edges)
        {
                    edges=new List<Tuple<CellPos,CellPos>>();if(cells==null||cells.Count<2||cells.Count>RoadPlanLimit)return Reason.InvalidPlacement;
                    var seen=new HashSet<string>();
                    for(int i=1;i<cells.Count;i++)
                    {
                        var a=cells[i-1];var b=cells[i];var valid=PlacementValidator.Road(s,config,a,b);if(valid!=Reason.None)return valid;
                        var key=a.CompareTo(b)<0?a.X+","+a.Y+":"+b.X+","+b.Y:b.X+","+b.Y+":"+a.X+","+a.Y;
                        if(!seen.Add(key))return Reason.InvalidPlacement;
                        if(RoadPathfinder.Edge(s,a,b)!=null)continue;
                        if(s.Buildings.Any(x=>x.Kind==BuildingKind.Road && x.Stage!=Stage.Cancelled && ((x.Origin.Equals(a)&&x.RoadEnd.Equals(b))||(x.Origin.Equals(b)&&x.RoadEnd.Equals(a)))))return Reason.InvalidPlacement;
                        edges.Add(Tuple.Create(a,b));
                    }
                    if(s.Roads.Count+s.Buildings.Count(x=>x.Kind==BuildingKind.Road && x.Stage!=Stage.Cancelled)+edges.Count>4096 || s.Buildings.Count(x=>x.Stage!=Stage.Cancelled)+edges.Count>TownRules.BuildingLimit(config))return Reason.InvalidPlacement;
                    long fee=checked(edges.Count*config.Definition(BuildingKind.Road).Fee);if(!CanPay(fee))return Reason.InsufficientCash;
                    return Reason.None;
        }
        private Reason Apply(GameCommand c,CommandReceipt receipt)
        {
            if(c.Kind==CommandKind.Industry)return StartSurvey(c,receipt);
            if(c.Kind==CommandKind.Town)return ApplyTown(c,receipt);
            if(c.Kind==CommandKind.Freight)return ApplyFreight(c,receipt);
            if(s.Freight!=null && (c.Kind==CommandKind.ReplaceRoute || c.Kind==CommandKind.AssignTruck || c.Kind==CommandKind.SetRouteEnabled))return Reason.InvalidCommand;
            switch(c.Kind)
            {
                case CommandKind.Repair: return StartRepair(c,receipt);
                case CommandKind.PlaceBuilding:
                {
                    if(!IndustryRules.CanBuild(config,c.Building))return Reason.InvalidPlacement;
                    var valid=PlacementValidator.Building(s,config,c.Building,c.Origin,c.Rotation,c.Access);if(valid!=Reason.None)return valid;
                    if(!CanAddBuilding(c.Building))return Reason.InvalidPlacement;
                    var def=config.Definition(c.Building);if(!CanPay(def.Fee))return CashRejected(receipt,def.Fee);
                    long id=Id();Debit(def.Fee,2,id);var building=new Building {Id=id,Kind=c.Building,Origin=c.Origin,Access=c.Access,Rotation=c.Rotation};
                    building.InventoryId=CreateInventory(id,128,c.Access).Id;s.Buildings.Add(building);receipt.CreatedIds.Add(id);return Reason.None;
                }
                case CommandKind.PlaceRoadPolyline:
                {
                    var valid=ValidateRoadPlan(c.Cells,out var edges);long fee=checked(edges.Count*config.Definition(BuildingKind.Road).Fee);
                    if(valid!=Reason.None)return valid==Reason.InsufficientCash?CashRejected(receipt,fee):valid;
                    if(edges.Count>0)Debit(fee,2,0);
                    foreach(var pair in edges){var site=new Building {Id=Id(),Kind=BuildingKind.Road,Origin=pair.Item1,Access=pair.Item1,RoadEnd=pair.Item2};site.InventoryId=CreateInventory(site.Id,128,site.Access).Id;s.Buildings.Add(site);receipt.CreatedIds.Add(site.Id);}
                    return Reason.None;
                }
                case CommandKind.CancelSite:
                {
                    var b=Building(c.EntityId);if(b==null||b.Stage>=Stage.Ready||b.Kind==BuildingKind.Camp||b.Kind==BuildingKind.Gate)return Reason.InvalidPlacement;
                    b.Stage=Stage.Cancelled;s.Reservations.RemoveAll(x=>x.DestinationInventoryId==b.InventoryId);
                    if(s.Lots.Any(x=>x.InventoryId==b.InventoryId)){var cache=new Building {Id=Id(),Kind=BuildingKind.RecoveryCache,Origin=b.Access,Access=b.Access,Stage=Stage.Ready,InventoryId=b.InventoryId};Inventory(b.InventoryId).OwnerId=cache.Id;s.Buildings.Add(cache);b.InventoryId=0;}
                    return Reason.None;
                }
                case CommandKind.RemoveRoad:
                {
                    var edge=s.Roads.FirstOrDefault(x=>x.Id==c.EntityId);if(edge==null||edge.Closing)return Reason.InvalidPlacement;
                    if(s.Vehicles.Any(x=>x.EdgeId==edge.Id) || FreightUsesLink(edge.Id))edge.Closing=true;else s.Roads.Remove(edge);s.GraphVersion++;return Reason.None;
                }
                case CommandKind.OrderGoods:
                {
                    if(c.Goods.Count<1 || c.Goods.Any(x=>x==null||x.Quantity<1||x.Quantity>4096||!TownRules.ResourceAllowed(s,x.Resource)||(s.Industry==null?x.Resource==Resource.IronOre:!IndustryRules.ImportAllowed(x.Resource)))||c.Goods.Select(x=>x.Resource).Distinct().Count()!=c.Goods.Count)return Reason.InvalidCommand;
                    if(s.Orders.Count>=128)return Reason.InvalidCommand;
                    long units=c.Goods.Sum(x=>x.Quantity);if(units>4096 || c.Goods.Any(x=>Free(Gate.InventoryId,x.Resource)<units))return Reason.DestinationFull;
                    MarketQuote quote=s.Industry==null
                        ? new MarketQuote(c.Goods.Sum(x=>checked(x.Quantity*config.ImportPrices[(int)x.Resource])),
                            checked(config.GoodsShippingBase+units*config.GoodsShippingUnit),checked(s.Tick+config.GoodsDelay))
                        : IndustryMarket.QuoteOrder(config,s,c.Goods);
                    if(s.Industry!=null && (c.Industry==null || quote.Total>c.Industry.MaximumCost))
                    {
                        receipt.RequiredCash=quote.Total;
                        return Reason.QuoteChanged;
                    }
                    if(!CanPay(quote.Total))return CashRejected(receipt,quote.Total);
                    var order=new ExternalOrder {Id=Id(),Kind=OrderKind.Goods,DueTick=quote.DueTick,Goods=CanonicalStateWriter.Clone(c.Goods),Quantity=units,CommandSequence=checked((long)c.Sequence),
                        IndustryCost=s.Industry==null?null:new IndustryOrderCost{Goods=quote.Goods,Shipping=quote.Shipping,Crisis=IndustryMarket.CrisisReceipt(s.Events,s.Tick)}};
                    Debit(quote.Goods,7,order.Id);Debit(quote.Shipping,8,order.Id);s.Orders.Add(order);receipt.CreatedIds.Add(order.Id);return Reason.None;
                }
                case CommandKind.OrderTruck:
                {
                    if(s.Freight!=null || c.Quantity<1 || c.Quantity>4)return Reason.InvalidCommand;
                    if((s.ExpeditionState==4?0:1)+s.Vehicles.Count(x=>x.Kind==VehicleKind.Truck)+s.Orders.Where(x=>x.Kind==OrderKind.Truck && x.Status!=OrderStatus.Arrived).Sum(x=>x.Quantity)+c.Quantity>5)return Reason.VehicleLimit;
                    long amount=checked(c.Quantity*(config.TruckPrice+config.TruckShipping));if(!CanPay(amount))return CashRejected(receipt,amount);if(s.Orders.Count>=128)return Reason.InvalidCommand;
                    var order=new ExternalOrder {Id=Id(),Kind=OrderKind.Truck,Quantity=c.Quantity,DueTick=s.Tick+config.TruckDelay,CommandSequence=checked((long)c.Sequence)};
                    Debit(c.Quantity*config.TruckPrice,7,order.Id);Debit(c.Quantity*config.TruckShipping,8,order.Id);s.Orders.Add(order);receipt.CreatedIds.Add(order.Id);return Reason.None;
                }
                case CommandKind.Recruit:
                {
                    if(s.Town!=null)return Reason.InvalidCommand;
                    if(c.Quantity<1||c.Quantity>12)return Reason.InvalidCommand;
                    long pending=s.Orders.Where(x=>x.Kind==OrderKind.Hire && x.Status<OrderStatus.Boarding).Sum(x=>x.Quantity);
                    if((s.ExpeditionState==4?0:8)+s.Workers.Count+pending+c.Quantity>20)return Reason.WorkerLimit;
                    var housing=s.Buildings.Where(x=>x.Stage==Stage.Ready && (x.Kind==BuildingKind.Camp || x.Kind==BuildingKind.Bunkhouse) && (c.HousingIds.Count==0 || c.HousingIds.Contains(x.Id))).OrderBy(x=>x.Id).FirstOrDefault(x=>config.Definition(x.Kind).Beds-(s.ExpeditionState!=4&&x.Kind==BuildingKind.Camp?8:0)-s.Workers.Count(w=>w.HousingId==x.Id)-s.Orders.Where(o=>o.Kind==OrderKind.Hire && o.Status<OrderStatus.Boarding && o.ReservedHousingId==x.Id).Sum(o=>o.Quantity)>=c.Quantity);
                    if(housing==null)return Reason.NoHousing;
                    long cost=checked(c.Quantity*(config.AgencyFee+config.HireShipping));if(!CanPay(cost))return CashRejected(receipt,cost);if(s.Orders.Count>=128)return Reason.InvalidCommand;
                    var order=new ExternalOrder {Id=Id(),Kind=OrderKind.Hire,Quantity=c.Quantity,DueTick=s.Tick+config.AgencyDelay,ReservedHousingId=housing.Id,CommandSequence=checked((long)c.Sequence)};
                    order.ReservedBedSlots=Enumerable.Range(0,(int)config.Definition(housing.Kind).Beds).Where(slot=>!s.Workers.Any(w=>w.HousingId==housing.Id && w.BedSlot==slot) && !s.Orders.Any(o=>o.Kind==OrderKind.Hire && o.ReservedHousingId==housing.Id && o.Status<OrderStatus.Boarding && o.ReservedBedSlots.Contains(slot)) && !(s.ExpeditionState!=4 && housing.Kind==BuildingKind.Camp && slot<8)).Take((int)c.Quantity).ToList();
                    Debit(c.Quantity*config.AgencyFee,7,order.Id);Debit(c.Quantity*config.HireShipping,8,order.Id);s.Orders.Add(order);receipt.CreatedIds.Add(order.Id);return Reason.None;
                }
                case CommandKind.ReplaceRoute:
                {
                    if(c.ExpectedRevision!=s.Route.Revision)return Reason.StaleRouteRevision;
                    if(c.Route.Id!=0 && c.Route.Id!=s.Route.Id)return Reason.RouteLimit;
                    if(c.Route.Name.Length>64 || c.Route.Stops.Count<2 || c.Route.Stops.Count>256)return Reason.InvalidCommand;
                    foreach(var stop in c.Route.Stops)
                    {
                        var b=Building(stop.BuildingId);if(b==null||b.Stage!=Stage.Ready||b.Kind==BuildingKind.Road||b.Kind==BuildingKind.Bunkhouse||b.Kind==BuildingKind.RecoveryCache)return Reason.InvalidPlacement;
                        if(stop.Operations.Count<1 || stop.Operations.Count>16 || stop.Operations.Any(x=>!Enum.IsDefined(typeof(OperationKind),x.Kind)||!TownRules.ResourceAllowed(s,x.Resource)||!Enum.IsDefined(typeof(WaitMode),x.Wait)||x.Quantity<1||x.Quantity>10||x.Timeout<1||x.Timeout>600 || (x.OwnOnly && x.Resource!=Resource.Steel)))return Reason.InvalidCommand;
                    }
                    for(int i=0;i<c.Route.Stops.Count;i++)if(RoadPathfinder.Find(s,Building(c.Route.Stops[i].BuildingId).Access,Building(c.Route.Stops[(i+1)%c.Route.Stops.Count].BuildingId).Access)==null)return Reason.NoPath;
                    var route=CanonicalStateWriter.Clone(c.Route);route.Id=s.Route.Id==0?Id():s.Route.Id;route.Revision=s.Route.Revision+1;route.Enabled=s.Route.Enabled;
                    foreach(var stop in route.Stops)stop.Id=Id();s.Route=route;receipt.CreatedIds.Add(route.Id);return Reason.None;
                }
                case CommandKind.AssignTruck:
                {
                    var truck=s.Vehicles.FirstOrDefault(x=>x.Id==c.EntityId && x.Kind==VehicleKind.Truck);if(truck==null||s.Route.Id==0)return Reason.InvalidCommand;truck.Assigned=true;truck.RouteRevision=0;return Reason.None;
                }
                case CommandKind.SetRouteEnabled:
                {
                    if(s.Route.Id==0 || (c.EntityId!=0 && c.EntityId!=s.Route.Id))return Reason.InvalidCommand;
                    if(c.Enabled)for(int i=0;i<s.Route.Stops.Count;i++)if(RoadPathfinder.Find(s,Building(s.Route.Stops[i].BuildingId).Access,Building(s.Route.Stops[(i+1)%s.Route.Stops.Count].BuildingId).Access)==null)return Reason.NoPath;
                    s.Route.Enabled=c.Enabled;return Reason.None;
                }
                case CommandKind.SellAtGate:
                {
                    var lot=s.Lots.FirstOrDefault(x=>x.Id==c.EntityId);if(lot==null||lot.InventoryId!=Gate.InventoryId||c.Quantity<1||c.Quantity>lot.Quantity-Reserved(lot.Id))return Reason.InvalidCommand;
                    if(!CanSell(config,s,lot))return Reason.ImportResaleForbidden;
                    receipt.CreatedIds.Add(Sell(lot,c.Quantity));return Reason.None;
                }
                default:return Reason.InvalidCommand;
            }
        }
    }
}
