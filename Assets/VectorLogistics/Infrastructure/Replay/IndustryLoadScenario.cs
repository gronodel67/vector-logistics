using System;
using System.Collections.Generic;
using System.Linq;
using VectorLogistics.Core;

namespace VectorLogistics.Infrastructure
{
    public sealed class IndustryLoadDriver
    {
        public Simulation Simulation { get; set; }
        private readonly GameConfig config;

        public IndustryLoadDriver(Simulation simulation = null)
        {
            Simulation = simulation ?? IndustryLoadScenario.Create();
            config = Simulation.Config;
            if (config.PresetId != IndustryLoadScenario.Version && config.PresetId != EventRules.LoadPreset) throw new ArgumentException("Load preset required", nameof(simulation));
        }

        public TickResult Step()
        {
            long tick = Simulation.CurrentTick;
            if (tick % 2400 == 0 || tick % 6000 == 0 || config.Events!=null&&tick%300==0)
            {
                var state = Simulation.Capture().State;
                var gate = state.Buildings.Single(b => b.Kind == BuildingKind.Gate);
                ulong sequence = (ulong)tick * 4 + 20;
                if(EventRules.Active(state.Events?.Accident) && state.Events.Accident.Repair==null)
                {
                    var accident=state.Events.Accident;
                    Queue(new GameCommand {Kind=CommandKind.Repair,Repair=new RepairCommand
                    {EventId=accident.Id,BuildingId=accident.TargetId,MaximumFee=config.Events.RepairFee}});
                }
                var goods = new List<GoodsLine>();
                var resources = tick % 6000 == 0
                    ? new[] { (Resource.Food, 1200), (Resource.HouseholdGoods, 1200), (Resource.Boards, 180), (Resource.Steel, 140) }
                    : new[] { (Resource.Food, 1200), (Resource.HouseholdGoods, 1200) };
                foreach (var (resource, target) in resources.Where(_=>tick%2400==0||tick%6000==0))
                {
                    long present = state.Lots.Where(l => l.InventoryId == gate.InventoryId && l.Resource == resource).Sum(l => l.Quantity);
                    if (present < target) goods.Add(new GoodsLine { Resource = resource, Quantity = target - present });
                }
                if (goods.Count > 0)
                {
                    var quote = IndustryMarket.QuoteOrder(config, state, goods);
                    Queue(new GameCommand { Kind = CommandKind.OrderGoods, Goods = goods,
                        Industry = new IndustryCommand { Action = IndustryAction.OrderGoods, MaximumCost = quote.Total } });
                }
                if (tick % 6000 == 0) PlanConstruction();

                void Queue(GameCommand command)
                {
                    command.TargetTick = tick + 1;
                    command.Sequence = sequence++;
                    var receipt = Simulation.Enqueue(command);
                    if (receipt.Status != ReceiptStatus.Queued) throw new InvalidOperationException("Load queue: " + receipt.Reason);
                }
                void PlanConstruction()
                {
                    var parking = TownLoadParking.Create(state, config);
                    int sites = 0;
                    foreach (var p in Enumerable.Range(2, 22).SelectMany(y => Enumerable.Range(2, 22).Select(x => new CellPos(x*4, y*4)))
                        .OrderBy(p => CellPos.Distance(p, new CellPos(14, 30))).ThenBy(p => p))
                    {
                        if (sites == 2) return;
                        var door = new CellPos(p.X, p.Y - 1);
                        if (parking.Blocks(config, BuildingKind.Residence, p) ||
                            PlacementValidator.Building(state, config, BuildingKind.Residence, p, 0, door) != Reason.None) continue;
                        Queue(new GameCommand { Kind = CommandKind.PlaceBuilding, Building = BuildingKind.Residence, Origin = p, Access = door });
                        state.Buildings.Add(new Building { Id = state.NextId++, Kind = BuildingKind.Residence, Origin = p, Access = door });
                        sites++;
                    }
                    if (sites != 2) throw new InvalidOperationException("Load construction wave");
                }
            }
            var result = Simulation.Step();
            if (result.Commands.Any(c => c.Status != ReceiptStatus.Accepted))
                throw new InvalidOperationException("Load command: " + result.Commands.First(c => c.Status != ReceiptStatus.Accepted).Reason);
            return result;
        }
    }

    public static partial class IndustryLoadScenario
    {
        public const string Version = IndustryRules.LoadPreset;
        public const long LogicalDuration = 18000;

        public static Simulation Create(GameConfig config=null)
        {
            config = config??PresetCatalog.Get(Version);
            var sim = new Simulation(config, IndustryRules.LoadSeed);
            foreach (int sector in new[] { 2, 5, 6 })
            {
                var command = new GameCommand { Kind = CommandKind.Industry, Sequence = (ulong)sector,
                    TargetTick = sim.CurrentTick + 1, Industry = new IndustryCommand { Action = IndustryAction.Survey, SectorId = sector } };
                sim.Enqueue(command);
                var receipt = sim.Step().Commands.Single();
                if (receipt.Status != ReceiptStatus.Accepted) throw new InvalidOperationException("Load survey: " + receipt.Reason);
                for (int tick = 0; tick < config.Industry.SurveyTicks; tick++) sim.Step();
            }
            return new Blueprint(sim.Capture().State, config).Build();
        }

        // A paid prebuilt checkpoint. All subsequent production and transport use the normal tick systems.
        private sealed partial class Blueprint
        {
            private readonly GameState state;
            private readonly GameConfig config;
            private readonly Building gate, camp;
            private readonly HashSet<CellPos> plots = new HashSet<CellPos>();
            private readonly HashSet<CellPos> access = new HashSet<CellPos>();
            private readonly HashSet<CellPos> rail = new HashSet<CellPos>();
            private readonly HashSet<CellPos> road = new HashSet<CellPos>();
            private readonly HashSet<long> freightSites = new HashSet<long>();
            private readonly Dictionary<Resource, Building> mines = new Dictionary<Resource, Building>();
            private readonly Dictionary<long, int> occupiedBays = new Dictionary<long, int>();
            private readonly List<(Building First, Building Final, IndustryRecipe Input, IndustryRecipe Output)> lines =
                new List<(Building, Building, IndustryRecipe, IndustryRecipe)>();
            private readonly List<Building> stores = new List<Building>();
            private readonly Dictionary<Resource, Building> exportStores = new Dictionary<Resource, Building>();
            private readonly List<Building> services = new List<Building>();
            private readonly List<Building> houses = new List<Building>();
            private readonly List<Building> constructionSites = new List<Building>();
            private Building railFrom, railTo;
            private long constructionBoards, constructionSteel;
            private bool usedStarter;

            public Blueprint(GameState state, GameConfig config)
            {
                this.state = state;
                this.config = config;
                gate = state.Buildings.Single(b => b.Kind == BuildingKind.Gate);
                camp = state.Buildings.Single(b => b.Kind == BuildingKind.Camp);
                plots.UnionWith(PlacementValidator.Footprint(config, camp.Kind, camp.Origin, 0));
                access.Add(gate.Access);
                access.Add(camp.Access);
                road.UnionWith(state.Roads.SelectMany(e => new[] { e.A, e.B }));
                road.Add(gate.Access);
            }

            public Simulation Build()
            {
                BuildRail();
                for (int x = gate.Access.X; x < 42; x++)
                    AddRoad(new CellPos(x, gate.Access.Y), new CellPos(x + 1, gate.Access.Y));
                foreach (var deposit in state.Industry.Deposits)
                {
                    var recipe = config.Industry.Recipes.Single(r => r.Output == deposit.Resource);
                    mines.Add(deposit.Resource, Place(recipe.Building.Kind, deposit.Origin, deposit.Access));
                }
                BuildIndustrialDistricts();
                BuildServices();
                var parking = TownLoadParking.Create(state, config, freightSites);
                if (parking.Missing.Count != 0) throw new InvalidOperationException("Load parking: " + string.Join(",", parking.Missing));
                BuildHouses(parking.Cells);
                ConnectRoads();
                Populate();
                BuildRoutes();
                ReceiveInitialStock();
                var result = Simulation.Restore(config, new LogicalSnapshot { State = state });
                var finalParking = TownLoadParking.Create(state, config);
                if (finalParking.Missing.Count != 0) throw new InvalidOperationException("Load parking after routes: " + string.Join(",", finalParking.Missing));
                return result;
            }

            private long NextId() => state.NextId++;
            private Building Place(BuildingKind kind, CellPos origin, CellPos door, int rotation = 0, bool ready = true)
            {
                if (PlacementValidator.Building(state, config, kind, origin, rotation, door) != Reason.None)
                    throw new InvalidOperationException($"Load plot {kind} at {origin.X},{origin.Y}");
                var def = config.Definition(kind);
                var b = new Building { Id = NextId(), Kind = kind, Origin = origin, Access = door, Rotation = rotation,
                    Stage = ready ? Stage.Ready : Stage.Site, Work = ready ? def.Work : 0, ReadyTick = ready ? 129 : 0 };
                var stock = Inventory(b.Id, door, ready && kind == BuildingKind.Warehouse ? 256 : 128);
                b.InventoryId = stock.Id;
                if (ready && config.Industry.Recipes.FirstOrDefault(r => r.Building.Kind == kind) is IndustryRecipe recipe)
                {
                    stock.Capacity = recipe.Capacity;
                    Array.Clear(stock.ResourceCaps, 0, stock.ResourceCaps.Length);
                    stock.ResourceCaps[(int)recipe.Output] = recipe.OutputCapacity;
                    foreach (var line in recipe.Inputs) stock.ResourceCaps[(int)line.Resource] = recipe.InputCapacity;
                }
                if (ready && kind == BuildingKind.FreightStation) stock.Capacity = FreightRules.StationCapacity;
                if (ready && TownRules.ServiceIndex(kind) >= 0)
                {
                    stock.Capacity = config.Town.ServiceInventoryCapacity;
                    Array.Clear(stock.ResourceCaps, 0, stock.ResourceCaps.Length);
                    if (kind != BuildingKind.Clinic)
                        stock.ResourceCaps[(int)ServiceResource(kind)] = config.Town.ServiceInventoryCapacity;
                }
                state.Buildings.Add(b);
                plots.UnionWith(PlacementValidator.Footprint(config, kind, origin, rotation));
                access.Add(door);
                if (IndustryRules.IsProduction(kind) || kind == BuildingKind.Warehouse || kind == BuildingKind.FreightStation ||
                    kind == BuildingKind.Canteen || kind == BuildingKind.Shop)
                    freightSites.Add(b.Id);
                Pay(b.Id, def.Fee, 2);
                if (ready) Materials(def);
                return b;
            }

            private Inventory Inventory(long owner, CellPos location, int capacity)
            {
                var inv = new Inventory { Id = NextId(), OwnerId = owner, Location = location, Capacity = capacity,
                    ResourceCaps = Enumerable.Repeat((long)capacity, IndustryRules.ResourceCount).ToArray() };
                state.Inventories.Add(inv);
                return inv;
            }

            private void Materials(BuildingDefinition def)
            {
                constructionBoards += def.Boards;
                constructionSteel += def.Steel;
            }

            private void Pay(long source, long amount, int kind, long? tick = null)
            {
                state.Ledger.Add(new LedgerEntry { Id = NextId(), SourceId = source, Tick = tick ?? state.Tick, Kind = kind,
                    Before = state.Cash, Delta = -amount, After = state.Cash - amount });
                state.Cash -= amount;
            }

            private bool Dry(CellPos p) => state.InBounds(p) &&
                (state.Cells[state.Index(p)].Surface == Surface.Ground || state.Cells[state.Index(p)].Surface == Surface.Forest);
            private int Height(CellPos p) => state.Cells[state.Index(p)].HeightDm;

            private Building Choose(BuildingKind kind, CellPos near, IEnumerable<CellPos> candidates, ISet<CellPos> reserved = null, bool ready = true)
            {
                foreach (var p in candidates.OrderBy(p => CellPos.Distance(p, near)).ThenBy(p => p))
                {
                    var door = new CellPos(p.X, p.Y - 1);
                    var area = PlacementValidator.Footprint(config, kind, p, 0);
                    if (access.Contains(door) || rail.Contains(door) || area.Any(c => plots.Contains(c) || access.Contains(c) ||
                        road.Contains(c) || rail.Contains(c) || reserved != null && reserved.Contains(c))) continue;
                    if (PlacementValidator.Building(state, config, kind, p, 0, door) == Reason.None)
                        return Place(kind, p, door, ready: ready);
                }
                throw new InvalidOperationException("No load site for " + kind + " near " + near.X + "," + near.Y);
            }

            private void BuildIndustrialDistricts()
            {
                var plots = new[] { 10, 26, 36, 55, 70, 85, 95 }.SelectMany(y =>
                    Enumerable.Range(1, 12).Select(x => new CellPos(8 * x + 2, y))).ToArray();
                foreach (var output in config.Industry.Products)
                {
                    var final = config.Industry.Recipes.Single(r => r.Output == output);
                    var first = config.Industry.Recipes.Single(r => r.Output == final.Inputs[0].Resource);
                    var origin = mines[first.Inputs[0].Resource].Access;
                    int pairs = output == Resource.MachineParts ? 5 : 4;
                    for (int i = 0; i < pairs; i++)
                    {
                        var refinery = Choose(first.Building.Kind, origin, plots);
                        var plant = Choose(final.Building.Kind, refinery.Access, plots);
                        lines.Add((refinery, plant, first, final));
                    }
                }
                foreach (var location in new[] { new CellPos(16, 32), new CellPos(34, 57), new CellPos(68, 63),
                    new CellPos(86, 33), new CellPos(21, 80), new CellPos(87, 87) })
                    stores.Add(Choose(BuildingKind.Warehouse, location, plots));
                foreach (var group in lines.GroupBy(line => line.Output.Output))
                    exportStores.Add(group.Key, Choose(BuildingKind.Warehouse, group.First().Final.Access, plots));
            }

            private void BuildServices()
            {
                var plots = new[] { 11, 22, 32, 43, 61, 74, 90 }.SelectMany(y =>
                    Enumerable.Range(1, 12).Select(x => new CellPos(8 * x + 4, y))).ToArray();
                foreach (var center in new[] { new CellPos(18, 23), new CellPos(42, 23), new CellPos(82, 26),
                    new CellPos(18, 66), new CellPos(43, 66), new CellPos(78, 74) })
                {
                    foreach (var kind in new[] { BuildingKind.Canteen, BuildingKind.Shop, BuildingKind.Clinic, BuildingKind.Canteen, BuildingKind.Shop })
                        services.Add(Choose(kind, center, plots));
                }
            }

            private void BuildHouses(ISet<CellPos> parking)
            {
                var lotGrid = Enumerable.Range(2, 22).SelectMany(y => Enumerable.Range(2, 23).Select(x => new CellPos(x * 4, y * 4))).ToArray();
                for (int i = 0; i < 42; i++)
                {
                    var centre = services.Where(s => s.Kind == BuildingKind.Clinic).ElementAt(i % 6);
                    houses.Add(Choose(BuildingKind.Residence, centre.Access, lotGrid, parking));
                }
                for (int i = 0; i < 5; i++)
                    constructionSites.Add(Choose(BuildingKind.Residence, houses[i * 7].Access, lotGrid, parking, false));
            }

            private void ConnectRoads()
            {
                var stops = freightSites.Select(id => state.Buildings.Single(b => b.Id == id))
                    .Where(b => b.Id != railTo.Id).OrderBy(b => CellPos.Distance(b.Access, gate.Access)).ThenBy(b => b.Id);
                foreach (var b in stops) JoinRoad(b.Access);
            }

            private void JoinRoad(CellPos start)
            {
                if (road.Contains(start)) return;
                var previous = new Dictionary<CellPos, CellPos> { [start] = start };
                var pending = new Queue<CellPos>();
                pending.Enqueue(start);
                while (pending.Count > 0)
                {
                    var p = pending.Dequeue();
                    if (road.Contains(p))
                    {
                        while (!p.Equals(start))
                        {
                            var next = previous[p];
                            AddRoad(p, next);
                            p = next;
                        }
                        return;
                    }
                    foreach (var n in Neighbours(p))
                    {
                        if (!Dry(n) || n.X == 0 && !n.Equals(gate.Access) || plots.Contains(n) || rail.Contains(n) ||
                            IndustryWorld.Reserved(state.Industry, n, false) ||
                            Math.Abs(Height(n) - Height(p)) > 10 || previous.ContainsKey(n)) continue;
                        previous.Add(n, p);
                        pending.Enqueue(n);
                    }
                }
                throw new InvalidOperationException($"Load road unavailable at {start.X},{start.Y}");
            }

            private void AddRoad(CellPos p, CellPos n)
            {
                if (PlacementValidator.Road(state, config, p, n) != Reason.None)
                    throw new InvalidOperationException($"Load road obstructed at {p.X},{p.Y}");
                var id = NextId();
                state.Roads.Add(new RoadEdge { Id = id, A = p, B = n });
                state.GraphVersion++;
                road.Add(p); road.Add(n);
                var def = config.Definition(BuildingKind.Road);
                Pay(id, def.Fee, 2);
                Materials(def);
            }

            private static IEnumerable<CellPos> Neighbours(CellPos p)
            {
                yield return new CellPos(p.X, p.Y-1);
                yield return new CellPos(p.X-1, p.Y);
                yield return new CellPos(p.X+1, p.Y);
                yield return new CellPos(p.X, p.Y+1);
            }
        }
    }
}
