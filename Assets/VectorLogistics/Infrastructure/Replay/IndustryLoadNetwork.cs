using System;
using System.Collections.Generic;
using System.Linq;
using VectorLogistics.Core;

namespace VectorLogistics.Infrastructure
{
    public static partial class IndustryLoadScenario
    {
        private sealed partial class Blueprint
        {
            private void BuildRail()
            {
                const int start = 50;
                int row = Enumerable.Range(45, 6).First(y =>
                {
                    var water = Enumerable.Range(120, 65).Where(x => !Dry(new CellPos(x, y))).ToArray();
                    return water.Length > 0 && water.Length < FreightRules.MaxBridgeSpan &&
                        water.SequenceEqual(Enumerable.Range(water[0], water.Length)) &&
                        Enumerable.Range(start, water[0] - start).All(x => Dry(new CellPos(x, y))) &&
                        Enumerable.Range(water.Last() + 1, 5).All(x => Dry(new CellPos(x, y)));
                });
                int firstWet = Enumerable.Range(120, 65).First(x => !Dry(new CellPos(x, row)));
                int east = Enumerable.Range(firstWet, 20).First(x => Dry(new CellPos(x, row)));
                for (int x = start; x + 1 < firstWet; x++) AddRail(new CellPos(x, row), new CellPos(x + 1, row));
                AddRail(new CellPos(firstWet - 1, row), new CellPos(east, row));
                for (int x = east; x < east + 2; x++) AddRail(new CellPos(x, row), new CellPos(x + 1, row));
                for (int i = 0; i < FreightRules.TrainLimit; i++)
                {
                    int x = 62 + i * 6;
                    AddRail(new CellPos(x, row), new CellPos(x, row - 1));
                    AddRail(new CellPos(x, row - 1), new CellPos(x, row - 2));
                    state.Freight.Sidings.Add(new CellPos(x, row - 2));
                }
                railFrom = Station(new CellPos(start - 1, row), new CellPos(start, row));
                railTo = Station(new CellPos(east + 3, row), new CellPos(east + 2, row));
            }

            private Building Station(CellPos origin, CellPos terminal)
            {
                var door = new CellPos(origin.X, origin.Y + 1);
                int rotation = FreightStationLayout.Rotation(origin, door);
                if (PlacementValidator.Building(state, config, BuildingKind.FreightStation, origin, rotation, door) != Reason.None)
                    rotation += 4;
                var b = Place(BuildingKind.FreightStation, origin, door, rotation);
                b.RoadEnd = terminal;
                return b;
            }

            private void AddRail(CellPos a, CellPos b)
            {
                int distance = CellPos.Distance(a,b);
                if (!Dry(a) || !Dry(b) || distance < 1 || distance > FreightRules.MaxBridgeSpan ||
                    Math.Abs(Height(a) - Height(b)) > distance * 5)
                    throw new InvalidOperationException("Load track geometry");
                var link = new FreightLink { Id = NextId(), A = a, B = b, Mode = TransportMode.Rail,
                    Bridge = distance > 1, Length = distance * 4000, Slope = Math.Abs(Height(a) - Height(b)) };
                state.Freight.Links.Add(link);
                state.GraphVersion++;
                for (int x = 0; x <= distance; x++)
                    rail.Add(new CellPos(a.X + x * Math.Sign(b.X - a.X), a.Y + x * Math.Sign(b.Y - a.Y)));
                var kind = link.Bridge ? (BuildingKind)((int)BuildingKind.BridgeTwo + distance - 2) : BuildingKind.TrackWorks;
                var def = config.Definition(kind);
                Pay(link.Id, def.Fee, 2);
                Materials(def);
            }

            private static Resource ServiceResource(BuildingKind kind) =>
                kind == BuildingKind.Canteen ? Resource.Food : Resource.HouseholdGoods;

            private static FreightOperation Cargo(OperationKind kind, Resource resource, int quantity = 10) =>
                new FreightOperation { Kind = kind, Resource = resource, OwnOnly = !IndustryRules.ImportAllowed(resource),
                    Quantity = quantity, Wait = FreightWait.Immediate, Timeout = 60 };

            private static FreightStop Stop(Building b, params FreightOperation[] operations) =>
                new FreightStop { BuildingId = b.Id, Operations = operations.ToList() };

            private FreightRoute Route(string name, TransportMode mode, params FreightStop[] stops)
            {
                var route = new FreightRoute { Id = NextId(), Name = name, Enabled = true, Revision = 1,
                    Mode = mode, Stops = stops.ToList() };
                state.Freight.Routes.Add(route);
                return route;
            }

            private Building LocalStore(Building b) => stores.OrderBy(w => CellPos.Distance(w.Access, b.Access)).ThenBy(w => w.Id).First();

            private void BuildRoutes()
            {
                foreach (var line in lines)
                {
                    foreach (var input in line.Input.Inputs)
                    {
                        var source = mines[input.Resource];
                        var demand = Cargo(OperationKind.Load, input.Resource, 4);
                        demand.Wait = FreightWait.Full;
                        demand.Timeout = 300;
                        var route = Route("Raw " + line.First.Id + " " + input.Resource, TransportMode.Road,
                            Stop(source, demand),
                            Stop(line.First, Cargo(OperationKind.Unload, input.Resource)));
                        Truck(route, line.First, 1);
                    }
                    var component = line.Input.Output;
                    var output = line.Output.Output;
                    int quantity = (int)line.Output.Inputs[0].Quantity;
                    var loadComponent = Cargo(OperationKind.Load, component, quantity);
                    loadComponent.OwnOnly = true;
                    loadComponent.Wait = FreightWait.Full;
                    loadComponent.Timeout = 600;
                    var unloadComponent = Cargo(OperationKind.Unload, component, quantity);
                    unloadComponent.OwnOnly = true;
                    var hub = exportStores[output];
                    bool exporter = lines.First(l => l.Output.Output == output).Final.Id == line.Final.Id;
                    var stops = new List<FreightStop> {
                        Stop(line.First, loadComponent),
                        Stop(line.Final, unloadComponent, Cargo(OperationKind.Load, output, 4))
                    };
                    if (exporter)
                    {
                        stops.Add(Stop(hub, Cargo(OperationKind.Load, output, 6)));
                        stops.Add(Stop(gate, Cargo(OperationKind.Unload, output)));
                    }
                    else stops.Add(Stop(hub, Cargo(OperationKind.Unload, output)));
                    var final = Route("Finishing " + line.Final.Id, TransportMode.Road, stops.ToArray());
                    Truck(final, line.First, 0);
                }
                foreach (var service in services.Where(b => b.Kind != BuildingKind.Clinic))
                {
                    var product = ServiceResource(service.Kind);
                    var depot = LocalStore(service);
                    var route = Route("Town supply " + service.Id, TransportMode.Road,
                        Stop(depot, Cargo(OperationKind.Load, product)), Stop(service, Cargo(OperationKind.Unload, product)));
                    Truck(route, service, 1);
                }
                for (int i = 0; i < 5; i++)
                {
                    var a = stores[i];
                    var stops = new List<FreightStop> {
                        Stop(gate, Cargo(OperationKind.Load, Resource.Food, 5), Cargo(OperationKind.Load, Resource.HouseholdGoods, 5)),
                        Stop(a, Cargo(OperationKind.Unload, Resource.Food), Cargo(OperationKind.Unload, Resource.HouseholdGoods))
                    };
                    if (i == 4) stops.Add(Stop(stores[5], Cargo(OperationKind.Unload, Resource.Food), Cargo(OperationKind.Unload, Resource.HouseholdGoods)));
                    Truck(Route("Depot supply " + a.Id, TransportMode.Road, stops.ToArray()), a, 1);
                }
                var bridge = Route("Bridge food shuttle", TransportMode.Rail,
                    Stop(railFrom, Cargo(OperationKind.Unload, Resource.Food, 20), Cargo(OperationKind.Load, Resource.Food, 20)),
                    Stop(railTo, Cargo(OperationKind.Unload, Resource.Food, 20), Cargo(OperationKind.Load, Resource.Food, 20)));
                for (int i = 0; i < FreightRules.TrainLimit; i++)
                {
                    var home = i == 0 ? railTo : railFrom;
                    var cell = i == 0 ? railTo.RoadEnd : i == 1 ? railFrom.RoadEnd : state.Freight.Sidings[i - 2];
                    var train = Purchase(FreightClass.Train, home, cell);
                    train.RequestedRouteId = bridge.Id;
                }
            }

            private void Truck(FreightRoute route, Building home, int stop)
            {
                FreightCarrier truck;
                if (!usedStarter)
                {
                    truck = state.Freight.Carriers.Single();
                    truck.HomeStation = home.Id;
                    truck.Cell = home.Access;
                    state.Inventories.Single(i => i.Id == truck.InventoryId).Location = home.Access;
                    usedStarter = true;
                }
                else truck = Purchase(FreightClass.Truck, home, home.Access);
                occupiedBays.TryGetValue(home.Id, out int bay);
                if (bay >= FreightRules.RoadBays) throw new InvalidOperationException("Load starting bays");
                occupiedBays[home.Id] = bay + 1;
                truck.RoadBerth = home.Id;
                truck.RoadBay = bay;
                truck.RequestedRouteId = truck.RouteId = route.Id;
                truck.Revision = route.Revision;
                truck.Stop = stop;
            }

            private FreightCarrier Purchase(FreightClass kind, Building home, CellPos cell)
            {
                var carrier = new FreightCarrier { Id = NextId(), Class = kind, HomeStation = home.Id, Cell = cell,
                    Arrived = true, DueTick = state.Tick };
                carrier.InventoryId = Inventory(carrier.Id, cell, FreightRules.Capacity(kind)).Id;
                state.Freight.Carriers.Add(carrier);
                Pay(carrier.Id, FreightRules.Price(kind), 7);
                return carrier;
            }

            private void ReceiveInitialStock()
            {
                foreach (var (resource, amount) in new[] { (Resource.Boards, constructionBoards), (Resource.Steel, constructionSteel) })
                {
                    Receive(resource, amount, retain: false);
                    state.Resources[(int)resource].ConstructionConsumed += amount;
                    var supplied = Receive(resource, 140);
                    Move(supplied, camp, 48);
                    foreach (var b in constructionSites)
                    {
                        var def = config.Definition(b.Kind);
                        Move(supplied, b, resource == Resource.Boards ? def.Boards : def.Steel);
                    }
                }
                foreach (var resource in new[] { Resource.Food, Resource.HouseholdGoods })
                {
                    var supplied = Receive(resource, resource == Resource.Food ? 2590 : 2470);
                    foreach (var b in services.Where(s => s.Kind != BuildingKind.Clinic && ServiceResource(s.Kind) == resource))
                        Move(supplied, b, 100);
                    foreach (var b in stores) Move(supplied, b, 120);
                    if (resource == Resource.Food)
                    {
                        Move(supplied, railFrom, 60);
                        Move(supplied, railTo, 60);
                    }
                }
            }

            private Lot Receive(Resource resource, long amount, bool retain = true)
            {
                if (amount < 1 || amount > 4096) throw new InvalidOperationException("Load receipt size");
                var lines = new[] { new GoodsLine { Resource = resource, Quantity = amount } };
                var quote = IndustryMarket.QuoteOrder(config, state, lines);
                var order = new ExternalOrder { Id = NextId(), Kind = OrderKind.Goods, Status = OrderStatus.AtGate, DueTick = state.Tick,
                    Goods = lines.ToList(), Quantity = amount, IndustryCost = new IndustryOrderCost { Goods = quote.Goods, Shipping = quote.Shipping } };
                state.Orders.Add(order);
                Pay(order.Id, quote.Goods, 7, state.Tick - config.GoodsDelay);
                Pay(order.Id, quote.Shipping, 8, state.Tick - config.GoodsDelay);
                state.Resources[(int)resource].Imports += amount;
                if (!retain) return null;
                var lot = new Lot { Id = NextId(), InventoryId = gate.InventoryId, Resource = resource,
                    Quantity = amount, SourceEventId = order.Id, Origin = Origin.MarketImported };
                state.Lots.Add(lot);
                return lot;
            }

            private void Move(Lot source, Building b, long amount)
            {
                var reservation = new Reservation { Id = NextId(), OwnerId = b.Id, LotId = source.Id,
                    DestinationInventoryId = b.InventoryId, Resource = source.Resource, Quantity = amount };
                state.Reservations.Add(reservation);
                if (StockTransactions.CommitTransfer(state, reservation, NextId) == null)
                    throw new InvalidOperationException("Load stock at " + b.Id);
            }
        }
    }
}
