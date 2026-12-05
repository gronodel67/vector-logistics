using System;
using System.Collections.Generic;
using System.Linq;
using VectorLogistics.Core;

namespace VectorLogistics.Infrastructure
{
    // Command-only smoke network on the generator-3 starter apron.
    public sealed class FreightDemo
    {
        public const uint Seed = 20261101;
        public const int Horizon = 5200;
        public static readonly CellPos StationA = new CellPos(3, 17), StationB = new CellPos(11, 17);
        public static readonly CellPos Siding = new CellPos(7, 22);
        private ulong sequence;
        private int phase;
        private long stationA, stationB, gate, camp, inbound, outbound, railA, railB, roadTruck;
        private readonly List<long> buildingIds = new List<long>();
        public readonly ReplayDto Recording;

        public FreightDemo()
        {
            var config = PresetCatalog.Get("m1-network-v1");
            Simulation = new Simulation(config, Seed);
            Recording = new ReplayDto { Seed = Seed, PresetId = config.PresetId, ConfigHash = CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(config)), Scenario = "m1-demo" };
        }

        public Simulation Simulation { get; set; }

        private static GameCommand Freight(FreightCommandKind kind, long entity = 0) =>
            new GameCommand { Kind = CommandKind.Freight, EntityId = entity, Freight = new FreightCommand { Kind = kind } };

        private static GameCommand Station(CellPos origin)
        {
            var command = Freight(FreightCommandKind.Station);
            command.Origin = origin;
            command.Access = new CellPos(origin.X, origin.Y - 1);
            command.Cells.Add(new CellPos(origin.X, origin.Y + 1));
            return command;
        }

        private static GameCommand Track(params CellPos[] points)
        {
            var command = Freight(FreightCommandKind.Track);
            command.Freight.Mode = TransportMode.Rail;
            command.Cells.AddRange(points);
            return command;
        }

        private static GameCommand Order(FreightClass kind, long station = 0)
        {
            var command = Freight(FreightCommandKind.Order, station);
            command.Freight.Class = kind;
            return command;
        }

        private static GameCommand Assign(long carrier, long route)
        {
            var command = Freight(FreightCommandKind.Assign, carrier);
            command.Freight.RouteId = route;
            return command;
        }

        private static FreightStop Stop(long id, OperationKind kind) =>
            new FreightStop { BuildingId = id, Operations = new List<FreightOperation> {
                new FreightOperation { Kind = kind, Resource = Resource.Coal, Quantity = 8, Wait = FreightWait.Immediate }
            } };

        private static GameCommand Route(string name, TransportMode mode, long from, long to)
        {
            var command = Freight(FreightCommandKind.Route);
            command.Freight.Route = new FreightRoute { Name = name, Mode = mode, Enabled = true,
                Stops = new List<FreightStop> { Stop(from, OperationKind.Load), Stop(to, OperationKind.Unload) } };
            if(name=="B feeder")command.Freight.Route.Stops[0].Operations[0].Wait=FreightWait.Full;
            return command;
        }

        private void Queue(params GameCommand[] commands)
        {
            foreach (var command in commands)
            {
                command.Sequence = ++sequence;
                command.TargetTick = Simulation.CurrentTick + 1;
                var queued = Simulation.Enqueue(command);
                if (queued.Status != ReceiptStatus.Queued) throw new InvalidOperationException(queued.Reason.ToString());
                Recording.Commands.Add(CanonicalStateWriter.Clone(command));
            }
        }

        public TickResult Step()
        {
            switch (phase)
            {
                case 0:
                    if (Simulation.CurrentTick != 130) break;
                    var start = Simulation.Capture().State;
                    gate = start.Buildings.Single(x => x.Kind == BuildingKind.Gate).Id;
                    camp = start.Buildings.Single(x => x.Kind == BuildingKind.Camp).Id;
                    Queue(Station(StationA), Station(StationB),
                        Track(new CellPos(3, 18), new CellPos(3, 19), new CellPos(3, 20)),
                        Track(Enumerable.Range(3, 9).Select(x => new CellPos(x, 20)).ToArray()),
                        Track(new CellPos(11, 18), new CellPos(11, 19), new CellPos(11, 20)),
                        Track(new CellPos(7, 20), new CellPos(7, 21), Siding),
                        new GameCommand { Kind = CommandKind.PlaceRoadPolyline, Cells = Enumerable.Range(0, 12).Select(x => new CellPos(x, 16)).ToList() },
                        new GameCommand { Kind = CommandKind.OrderGoods, Goods = new List<GoodsLine> {
                            new GoodsLine { Resource = Resource.Boards, Quantity = 50 }, new GoodsLine { Resource = Resource.Steel, Quantity = 35 },
                            new GoodsLine { Resource = Resource.Coal, Quantity = 96 }
                        } }, Order(FreightClass.DumpTruck));
                    break;
                case 2:
                    if (Simulation.CurrentTick % 20 != 0) break;
                    var state = Simulation.Capture().State;
                    if (state.Buildings.Any(x => x.Stage < Stage.Ready)) break;
                    var siding = Freight(FreightCommandKind.Siding);
                    siding.Origin = Siding;
                    Queue(siding, Route("A feeder", TransportMode.Road, gate, stationA), Route("B feeder", TransportMode.Road, stationB, camp),
                        Route("Eastbound", TransportMode.Rail, stationA, stationB), Route("Westbound", TransportMode.Rail, stationB, stationA),
                        Order(FreightClass.Train, stationA), Order(FreightClass.Train, stationB));
                    break;
                case 4:
                    if (Simulation.CurrentTick % 20 != 0) break;
                    var ready = Simulation.Capture().State;
                    if (ready.Freight.Carriers.Any(x => !x.Arrived)) break;
                    Queue(Assign(roadTruck, inbound), Assign(ready.StarterReservedIds[16], outbound),
                        Assign(ready.Freight.Carriers.Single(x => x.Class == FreightClass.Train && x.HomeStation == stationA).Id, railA),
                        Assign(ready.Freight.Carriers.Single(x => x.Class == FreightClass.Train && x.HomeStation == stationB).Id, railB));
                    break;
            }

            var result = Simulation.Step();
            foreach (var receipt in result.Commands)
                if (receipt.Status != ReceiptStatus.Accepted) throw new InvalidOperationException($"M1 demo command {receipt.Sequence} at {result.Tick}: {receipt.Reason}");
            if (result.Commands.Count > 0)
            {
                var commands = result.Commands;
                if (phase == 0)
                {
                    stationA = commands[0].CreatedIds[0];
                    stationB = commands[1].CreatedIds[0];
                    roadTruck = commands[8].CreatedIds[0];
                }
                if (phase == 2)
                {
                    inbound = commands[1].CreatedIds[0];
                    outbound = commands[2].CreatedIds[0];
                    railA = commands[3].CreatedIds[0];
                    railB = commands[4].CreatedIds[0];
                }
                phase += 2;
            }
            if (result.DailyHash != null)
                Recording.Hashes.Add(new HashSample { Tick = result.Tick, Hash = CanonicalStateWriter.Hex(result.DailyHash) });
            Recording.FinalTick = result.Tick;
            return result;
        }
    }
}
