using System;
using System.Collections.Generic;
using System.Linq;

namespace VectorLogistics.Core
{
    public sealed partial class Simulation
    {
        public RivalObservation ObserveRival()
        {
            if (s.Events == null) throw new InvalidOperationException("ConfigInvalid");
            var buildings = s.Buildings.Where(b => b.Stage != Stage.Cancelled).OrderBy(b => b.Id).ToArray();
            var surveyed = new HashSet<long>(s.Industry.Surveys.Select(order => order.SectorId));
            var revealed = s.Industry.Deposits.Where(deposit => deposit.Revealed).OrderBy(deposit => deposit.Id).ToArray();
            surveyed.UnionWith(revealed.Select(deposit => deposit.SectorId));
            var incidents = EventRules.Records(s.Events).Where(item =>
                item.Phase == RegionalEventPhase.Warning || EventRules.Active(item));
            return new RivalObservation(
                s.Tick, s.Cash, s.Delivered, s.ExpeditionState == 4, s.Industry.Product,
                TownPopulation.Permanent(s), TownPopulation.Incoming(s),
                buildings, s.Workers.Where(worker => worker.Employed), s.Town.People,
                buildings.Where(b => b.Kind == BuildingKind.Residence && b.Stage == Stage.Ready)
                    .ToDictionary(b => b.Id, b => FreeBeds(b).Count()),
                s.Town.Recruitment, s.Town.Workplaces, s.Roads.Where(road => !road.Closing), s.Lots,
                s.Freight.Carriers, s.Freight.Routes, revealed,
                s.Industry.Sectors.Where(sector => sector.Pads.Length > 0 && !surveyed.Contains(sector.Id))
                    .Select(sector => sector.Id).OrderBy(id => id),
                s.Industry.Surveys.Any(order => !order.Completed), s.Orders,
                incidents);
        }

        public Reason PreviewRivalRoad(List<CellPos> cells, out long cost)
        {
            var reason = ValidateRoadPlan(cells, out var edges);
            cost = checked(edges.Count * config.Definition(BuildingKind.Road).Fee);
            return reason;
        }

        public MarketQuote QuoteRivalGoods(IReadOnlyList<GoodsLine> goods) => IndustryMarket.QuoteOrder(config, s, goods);
    }

    // A detached projection. The strategy receives no seed, hidden deposits,
    // pending event targets, mutable simulation objects, or other company's data.
    public sealed class RivalObservation
    {
        public long Tick { get; }
        public long Cash { get; }
        public long Delivered { get; }
        public bool ExpeditionArrived { get; }
        public Resource Product { get; }
        public long Residents { get; }
        public long Incoming { get; }
        public IReadOnlyList<Building> Buildings { get; }
        public IReadOnlyList<RivalWorker> Workers { get; }
        public IReadOnlyList<TownWorker> People { get; }
        public IReadOnlyDictionary<long, int> HouseSlots { get; }
        public IReadOnlyList<RecruitmentOrder> Recruitment { get; }
        public IReadOnlyList<WorkplacePolicy> Workplaces { get; }
        public IReadOnlyList<RoadEdge> Roads { get; }
        public IReadOnlyList<Lot> Lots { get; }
        public IReadOnlyList<RivalCarrier> Carriers { get; }
        public IReadOnlyList<FreightRoute> Routes { get; }
        public IReadOnlyList<IndustryDeposit> Deposits { get; }
        public IReadOnlyList<long> Surveyable { get; }
        public bool SurveyPending { get; }
        public IReadOnlyList<ExternalOrder> Orders { get; }
        public IReadOnlyList<RegionalEvent> Incidents { get; }

        internal RivalObservation(long tick, long cash, long delivered, bool arrived, Resource product,
            long residents, long incoming, IEnumerable<Building> buildings, IEnumerable<Worker> workers,
            IEnumerable<TownWorker> people, Dictionary<long, int> slots, IEnumerable<RecruitmentOrder> recruitment,
            IEnumerable<WorkplacePolicy> workplaces, IEnumerable<RoadEdge> roads, IEnumerable<Lot> lots,
            IEnumerable<FreightCarrier> carriers, IEnumerable<FreightRoute> routes, IEnumerable<IndustryDeposit> deposits,
            IEnumerable<long> surveyable, bool surveyPending, IEnumerable<ExternalOrder> orders, IEnumerable<RegionalEvent> incidents)
        {
            Tick = tick; Cash = cash; Delivered = delivered; ExpeditionArrived = arrived; Product = product;
            Residents = residents; Incoming = incoming;
            Buildings = Copy(buildings);
            Workers = Array.AsReadOnly(workers.OrderBy(worker => worker.Id).Select(worker => new RivalWorker(worker)).ToArray());
            People = Copy(people.OrderBy(person => person.WorkerId));
            HouseSlots = new System.Collections.ObjectModel.ReadOnlyDictionary<long, int>(slots);
            Recruitment = Copy(recruitment.OrderBy(order => order.Id));
            Workplaces = Copy(workplaces.OrderBy(workplace => workplace.BuildingId));
            Roads = Copy(roads.OrderBy(road => road.Id));
            Lots = Copy(lots.OrderBy(lot => lot.Id));
            Carriers = Array.AsReadOnly(carriers.OrderBy(carrier => carrier.Id).Select(carrier => new RivalCarrier(carrier)).ToArray());
            Routes = Copy(routes.OrderBy(route => route.Id));
            Deposits = Copy(deposits);
            Surveyable = Array.AsReadOnly(surveyable.ToArray());
            SurveyPending = surveyPending;
            Orders = Copy(orders.OrderBy(order => order.Id));
            Incidents = Copy(incidents.OrderBy(incident => incident.Kind).ThenBy(incident => incident.Id));
        }

        private static IReadOnlyList<T> Copy<T>(IEnumerable<T> items) =>
            Array.AsReadOnly(items.Select(item => CanonicalStateWriter.Clone(item)).ToArray());
    }

    public readonly struct RivalWorker
    {
        public readonly long Id, HousingId, Wage;
        public readonly Profession Profession;
        internal RivalWorker(Worker worker)
        {
            Id = worker.Id; HousingId = worker.HousingId; Wage = worker.Wage; Profession = worker.Profession;
        }
    }

    public readonly struct RivalCarrier
    {
        public readonly long Id, RouteId, RequestedRouteId;
        public readonly FreightClass Class;
        public readonly bool Arrived;
        internal RivalCarrier(FreightCarrier carrier)
        {
            Id = carrier.Id; RouteId = carrier.RouteId; RequestedRouteId = carrier.RequestedRouteId;
            Class = carrier.Class; Arrived = carrier.Arrived;
        }
    }
}
