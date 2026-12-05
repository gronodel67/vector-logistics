using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using VectorLogistics.Core;

namespace VectorLogistics.Infrastructure
{
    public sealed class RivalPlanState
    {
        public ulong Sequence;
        public long LastDecisionTick = -1;
        public List<RivalRetry> Retries = new List<RivalRetry>();
    }

    public sealed class RivalRetry
    {
        public string Key = "";
        public long Until;
        public Reason Reason;
    }

    internal sealed class RivalStrategy
    {
        public const int Interval = 30;
        public const int CommandsPerDecision = 8;
        private readonly GameConfig config;
        private readonly IndustryRecipe final, intermediate;
        private readonly Resource[] raw;
        private IndustryPlan layout;
        private long[] layoutDeposits = Array.Empty<long>();

        public RivalStrategy(GameConfig config, Resource product)
        {
            this.config = config;
            final = config.Industry.Recipes.Single(recipe => recipe.Output == product);
            intermediate = config.Industry.Recipes.Single(recipe => recipe.Output == final.Inputs[0].Resource);
            raw = intermediate.Inputs.Select(input => input.Resource).ToArray();
        }

        internal delegate Reason RoadQuote(List<CellPos> cells, out long cost);
        internal delegate Reason RecruitmentQuote(GameCommand command, out long cost, out int interval);

        public List<(string Key, GameCommand Command)> Decide(RivalObservation view, RivalPlanState plan,
            Func<BuildingKind, CellPos, int, CellPos, Reason> previewBuilding, RoadQuote previewRoad,
            Func<FreightRoute, Reason> previewRoute, RecruitmentQuote previewRecruitment,
            Func<IReadOnlyList<GoodsLine>, MarketQuote> quoteGoods)
        {
            var decision = new Decision(view, plan);
            if (!view.ExpeditionArrived) return decision.Commands;
            var gate = view.Buildings.First(b => b.Kind == BuildingKind.Gate);
            var camp = view.Buildings.First(b => b.Kind == BuildingKind.Camp);
            var ready = view.Buildings.Where(b => b.Stage == Stage.Ready).ToArray();
            Building Ready(BuildingKind kind) => ready.FirstOrDefault(b => b.Kind == kind);

            void Goods(string key, params GoodsLine[] lines)
            {
                var actual = lines.Where(line => line.Quantity > 0).ToList();
                if (actual.Count == 0 || decision.Full) return;
                var quote = quoteGoods(actual);
                decision.Add(key, new GameCommand { Kind = CommandKind.OrderGoods, Goods = actual,
                    Industry = new IndustryCommand { Action = IndustryAction.OrderGoods, MaximumCost = quote.Total } }, quote.Total);
            }
            long Stock(Resource resource) => view.Lots.Where(lot => lot.Resource == resource &&
                lot.Origin <= Origin.MarketImported).Sum(lot => lot.Quantity) +
                view.Orders.Where(order => order.Kind == OrderKind.Goods && order.Status < OrderStatus.AtGate)
                    .SelectMany(order => order.Goods).Where(line => line.Resource == resource).Sum(line => line.Quantity);
            long GateStock(Resource resource) => view.Lots.Where(lot => lot.InventoryId == gate.InventoryId && lot.Resource == resource)
                .Sum(lot => lot.Quantity) + view.Orders.Where(order => order.Kind == OrderKind.Goods && order.Status < OrderStatus.AtGate)
                    .SelectMany(order => order.Goods).Where(line => line.Resource == resource).Sum(line => line.Quantity);

            foreach (var incident in view.Incidents)
            {
                if (!EventRules.Active(incident)) continue;
                if (incident.Kind == RegionalEventKind.Accident)
                {
                    if (incident.Repair == null)
                        decision.Add("repair", new GameCommand { Kind = CommandKind.Repair, Repair = new RepairCommand {
                            EventId = incident.Id, BuildingId = incident.TargetId, MaximumFee = config.Events.RepairFee } }, config.Events.RepairFee);
                    if (incident.Repair == null || incident.Repair.MaterialsTick == 0)
                        Goods("repair-supplies", Line(Resource.Boards, config.Events.RepairBoards - Stock(Resource.Boards)),
                            Line(Resource.Steel, config.Events.RepairSteel - Stock(Resource.Steel)));
                }
                if (incident.Kind != RegionalEventKind.Strike) continue;
                foreach (var crew in view.Workers.Where(worker => incident.Participants.Contains(worker.Id)).GroupBy(worker => worker.Profession))
                {
                    long wage = config.Town.MarketWages[(int)crew.Key] * 5 / 4;
                    var adjust = crew.Where(worker => worker.Wage < wage).Select(worker => worker.Id).ToList();
                    if (adjust.Count == 0) continue;
                    decision.Add("strike-" + crew.Key, new GameCommand { Kind = CommandKind.Town, HousingIds = adjust,
                        Town = new TownCommand { Kind = TownCommandKind.SetEmploymentWage, Profession = crew.Key, Wage = wage } });
                }
                foreach (var service in view.Workplaces.Where(workplace => !workplace.Enabled && ready.Any(b =>
                    b.Id == workplace.BuildingId && TownRules.ServiceIndex(b.Kind) >= 0)))
                    decision.Add(Key("service", service.BuildingId), new GameCommand { Kind = CommandKind.Town, EntityId = service.BuildingId,
                        Enabled = true, Town = new TownCommand { Kind = TownCommandKind.SetServiceEnabled } });
            }

            int roadCarriers = view.Carriers.Count(carrier => FreightRules.Mode(carrier.Class) == TransportMode.Road);
            int desiredCarriers = raw.Length + 6;
            bool opening = !view.Orders.Any(order => order.Kind == OrderKind.Goods);
            if (opening)
            {
                var crew = view.Workers.Where(worker => worker.Profession == Profession.Universal && worker.Wage < 300).Select(worker => worker.Id).ToList();
                if (crew.Count > 0)
                    decision.Add("opening-wages", new GameCommand { Kind = CommandKind.Town, HousingIds = crew,
                        Town = new TownCommand { Kind = TownCommandKind.SetEmploymentWage, Profession = Profession.Universal, Wage = 300 } });
                Goods("opening-supplies", Line(Resource.Boards, 235), Line(Resource.Steel, 80),
                    Line(Resource.Food, 105), Line(Resource.HouseholdGoods, 105));
            }
            for (int i = roadCarriers; i < desiredCarriers && !decision.Full; i++)
                if (!decision.Add(Key("truck", i), new GameCommand { Kind = CommandKind.Freight,
                    Freight = new FreightCommand { Kind = FreightCommandKind.Order, Class = FreightClass.Truck } },
                    FreightRules.Price(FreightClass.Truck))) break;

            if (!view.SurveyPending && raw.Any(resource => view.Deposits.All(deposit => deposit.Resource != resource)) && view.Surveyable.Count != 0)
                decision.Add("survey", new GameCommand { Kind = CommandKind.Industry,
                    Industry = new IndustryCommand { Action = IndustryAction.Survey, SectorId = view.Surveyable[0] } }, config.Industry.SurveyCost);

            // The generator exposes a prepared starter district. Match completed and
            // ordered assets by public locations so the plan can be derived after load.
            var deposits = view.Deposits.Where(deposit => raw.Contains(deposit.Resource) && deposit.Remaining > 0).ToArray();
            if (layout == null || !layoutDeposits.SequenceEqual(deposits.Select(deposit => deposit.Id)))
            {
                layout = IndustryPlan.Starter(config, view.Product);
                foreach (var deposit in deposits) layout.AddDeposit(config, deposit);
                layoutDeposits = deposits.Select(deposit => deposit.Id).ToArray();
            }
            var roadEdges = new HashSet<(CellPos, CellPos)>(view.Roads.Select(edge => Edge(edge.A, edge.B)));
            roadEdges.UnionWith(view.Buildings.Where(b => b.Kind == BuildingKind.Road).Select(b => Edge(b.Origin, b.RoadEnd)));
            foreach (var site in layout.Sites)
            {
                if (decision.Full) break;
                if (view.Buildings.Any(b => b.Kind == site.Building && b.Origin.Equals(site.Origin))) continue;
                var key = Key("site", site.Origin.Y * IndustryRules.WorldSize + site.Origin.X);
                if (!decision.Geometry(key)) continue;
                if (previewBuilding(site.Building, site.Origin, site.Rotation, site.Access) == Reason.None)
                    decision.Add(key, CanonicalStateWriter.Clone(site), config.Definition(site.Building).Fee);
            }
            for (int i = 0; i < layout.Roads.Count && !decision.Full; i++)
            {
                var road = layout.Roads[i];
                if (Enumerable.Range(1, road.Cells.Count - 1).All(index => roadEdges.Contains(Edge(road.Cells[index - 1], road.Cells[index])))) continue;
                var key = Key("road", i);
                if (!decision.Geometry(key)) continue;
                if (previewRoad(road.Cells, out long cost) == Reason.None)
                    decision.Add(key, CanonicalStateWriter.Clone(road), cost);
            }

            void Hire(Profession profession, int target, long wage)
            {
                int count = view.Workers.Count(worker => worker.Profession == profession) +
                    view.Recruitment.Where(order => order.Profession == profession)
                        .Sum(order => order.Seats.Count(seat => seat.Status != SeatStatus.Placed && seat.Status != SeatStatus.Cancelled));
                if (count >= target || decision.Full) return;
                var command = new GameCommand { Kind = CommandKind.Town, Quantity = target - count,
                    Town = new TownCommand { Kind = TownCommandKind.RecruitWorkers, Profession = profession, Wage = wage } };
                if (previewRecruitment(command, out long fee, out _) == Reason.None)
                    decision.Add("hire-" + profession, command, fee);
            }
            if (ready.Count(b => b.Kind == BuildingKind.Bunkhouse) >= 2)
            {
                Hire(Profession.Universal, 12, 300);
                Hire(Profession.Service, 5, 375);
                Hire(Profession.Industrial, (raw.Length + 3) * 2, 450);
            }

            void Route(string name, params FreightStop[] stops)
            {
                if (view.Routes.Any(route => route.Name == name) || !decision.Geometry(name)) return;
                var route = new FreightRoute { Name = name, Mode = TransportMode.Road, Enabled = true, Stops = stops.ToList() };
                if (previewRoute(route) == Reason.None)
                    decision.Add(name, new GameCommand { Kind = CommandKind.Freight, Freight = new FreightCommand {
                        Kind = FreightCommandKind.Route, Route = route } });
            }
            Route("starter", Stop(gate, Load(Resource.Boards)), Stop(camp, Unload(Resource.Boards)));
            foreach (var service in new[] { (BuildingKind.Canteen, Resource.Food), (BuildingKind.Shop, Resource.HouseholdGoods) })
            {
                var site = Ready(service.Item1);
                if (site != null) Route(service.Item1.ToString(), Stop(gate, Load(service.Item2)), Stop(site, Unload(service.Item2)));
            }
            var first = Ready(intermediate.Building.Kind);
            if (first != null)
            {
                foreach (var resource in raw)
                {
                    var source = Ready(config.Industry.Recipes.Single(recipe => recipe.Output == resource).Building.Kind);
                    if (source != null) Route(resource.ToString(), Stop(source, Load(resource, true)), Stop(first, Unload(resource, true)));
                }
                foreach (var site in ready.Where(b => b.Kind == final.Building.Kind))
                    Route(Key("final", site.Id), Stop(first, Load(intermediate.Output, true)),
                        Stop(site, Unload(intermediate.Output, true), Load(final.Output, true)), Stop(gate, Unload(final.Output, true)));
            }

            var available = new Queue<RivalCarrier>(view.Carriers.Where(carrier => carrier.Arrived &&
                FreightRules.Mode(carrier.Class) == TransportMode.Road && carrier.RouteId == 0 && carrier.RequestedRouteId == 0));
            foreach (var route in view.Routes)
            {
                if (available.Count == 0 || decision.Full) break;
                if (view.Carriers.Any(carrier => carrier.RouteId == route.Id || carrier.RequestedRouteId == route.Id)) continue;
                var carrier = available.Dequeue();
                decision.Add(Key("assign", route.Id), new GameCommand { Kind = CommandKind.Freight, EntityId = carrier.Id,
                    Freight = new FreightCommand { Kind = FreightCommandKind.Assign, RouteId = route.Id } });
            }

            if (view.Tick % config.DayTicks == 0 && view.Cash > 150000)
                foreach (var resource in new[] { Resource.Food, Resource.HouseholdGoods })
                    if (GateStock(resource) < 40) Goods("restock-" + resource, Line(resource, 90));

            Settle(view, ready, decision);
            return decision.Commands;
        }

        private void Settle(RivalObservation view, IReadOnlyList<Building> ready, Decision decision)
        {
            if (decision.Full || view.Residents >= config.Town.TargetResidents) return;
            var houses = ready.Where(b => b.Kind == BuildingKind.Residence && view.HouseSlots[b.Id] > 0)
                .OrderByDescending(b => view.HouseSlots[b.Id]).ThenBy(b => b.Id).ToArray();
            if (houses.Length == 0) return;
            var worker = view.People.FirstOrDefault(p => p.Employment == Employment.Employed && p.Residency == Residency.Temporary &&
                p.SettlementHouse == 0 && p.SettlementDays >= config.Town.SettlementDays);
            if (worker != null)
            {
                decision.Add(Key("settle", worker.WorkerId), new GameCommand { Kind = CommandKind.Town, EntityId = worker.WorkerId,
                    HousingIds = { houses[0].Id }, Town = new TownCommand { Kind = TownCommandKind.RequestSettlement } });
                return;
            }
            if (view.Tick % 300 != 0 || view.Delivered == 0 || view.Residents + view.Incoming >= config.Town.TargetResidents ||
                view.People.Any(p => p.Residency != Residency.Permanent && p.SettlementHouse == 0)) return;
            var hosts = new HashSet<long>(view.People.Where(p => p.Residency == Residency.Permanent).Select(p => p.WorkerId));
            var home = houses.FirstOrDefault(house => view.Workers.Any(w => w.HousingId == house.Id && hosts.Contains(w.Id)));
            if (home == null) return;
            long count = Math.Min(4, view.HouseSlots[home.Id]);
            decision.Add(Key("family", home.Id), new GameCommand { Kind = CommandKind.Town, EntityId = home.Id,
                Quantity = count, Town = new TownCommand { Kind = TownCommandKind.OrderHouseholdArrival } }, count * config.Town.HouseholdShipping);
        }

        private static string Key(string prefix, long number) => prefix + "-" + number.ToString(CultureInfo.InvariantCulture);
        private static (CellPos, CellPos) Edge(CellPos a, CellPos b) => a.CompareTo(b) < 0 ? (a, b) : (b, a);
        private static GoodsLine Line(Resource resource, long quantity) => new GoodsLine { Resource = resource, Quantity = quantity };
        private static FreightStop Stop(Building building, params FreightOperation[] operations) =>
            new FreightStop { BuildingId = building.Id, Operations = operations.ToList() };
        private static FreightOperation Load(Resource resource, bool own = false) => Operation(OperationKind.Load, resource, own);
        private static FreightOperation Unload(Resource resource, bool own = false) => Operation(OperationKind.Unload, resource, own);
        private static FreightOperation Operation(OperationKind kind, Resource resource, bool own) =>
            new FreightOperation { Kind = kind, Resource = resource, OwnOnly = own, Quantity = 10, Wait = FreightWait.Immediate, Timeout = 50 };

        private sealed class Decision
        {
            private readonly RivalPlanState plan;
            private readonly long tick;
            private long cash;
            private int previews;
            public readonly List<(string Key, GameCommand Command)> Commands = new List<(string, GameCommand)>();
            public bool Full => Commands.Count == CommandsPerDecision;

            public Decision(RivalObservation view, RivalPlanState plan)
            {
                this.plan = plan;
                cash = Math.Max(0, view.Cash);
                tick = view.Tick;
            }

            private bool Allowed(string key) => !Full && !plan.Retries.Any(retry => retry.Key == key && retry.Until > tick);
            public bool Geometry(string key)
            {
                if (previews == 8 || !Allowed(key)) return false;
                previews++;
                return true;
            }
            public bool Add(string key, GameCommand command, long cost = 0)
            {
                if (!Allowed(key) || cost > cash) return false;
                cash -= cost;
                Commands.Add((key, command));
                return true;
            }
        }
    }
}
