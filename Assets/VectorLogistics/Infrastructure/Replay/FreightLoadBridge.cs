using System;
using System.Collections.Generic;
using System.Linq;
using VectorLogistics.Core;

namespace VectorLogistics.Infrastructure
{
    public static partial class FreightLoadScenario
    {
        private sealed class BridgePlacement
        {
            public CellPos A, B, Step, Origin, Access;
            public int Span, Cost;
        }

        private static void AddLoadBridge(GameState state, Building oldHome, FreightCarrier train)
        {
            var graph = new FreightGraph(state);
            var blocked = new HashSet<CellPos>(state.Roads.SelectMany(x => new[] { x.A, x.B }));
            foreach (var site in state.Buildings.Where(x => x.Kind != BuildingKind.Gate && x.Kind != BuildingKind.RecoveryCache))
                blocked.UnionWith(PlacementValidator.Footprint(PresetCatalog.Get("m1-load-v1"), site.Kind, site.Origin, site.Rotation));
            foreach (var berth in state.Freight.Sidings.Concat(state.Buildings.Where(x => x.Kind == BuildingKind.FreightStation).Select(x => x.RoadEnd)))
            {
                if (!graph.SafeBerth(berth)) continue;
                blocked.Add(berth);
                blocked.Add(graph.At(TransportMode.Rail, berth)[0].Other(berth));
            }
            var start = new CellPos(29, 22);
            var reached = new Dictionary<CellPos, int> { [start] = 0 };
            var previous = new Dictionary<CellPos, CellPos>();
            var queue = new Queue<CellPos>();
            queue.Enqueue(start);
            var directions = new[] { new CellPos(0, -1), new CellPos(-1, 0), new CellPos(1, 0), new CellPos(0, 1) };
            while (queue.Count > 0)
            {
                var cell = queue.Dequeue();
                foreach (var direction in directions)
                {
                    var next = Plus(cell, direction);
                    if (!Dry(state, next) || blocked.Contains(next) || reached.ContainsKey(next) || Rise(state, cell, next) > 5) continue;
                    reached[next] = reached[cell] + 1;
                    previous[next] = cell;
                    queue.Enqueue(next);
                }
            }
            var candidates = new List<BridgePlacement>();
            foreach (var bank in reached.Keys.OrderBy(x => x))
            foreach (var direction in directions)
            {
                var approach=Plus(bank,direction,-1);
                if(!reached.ContainsKey(approach) || Rise(state,bank,approach)>5)continue;
                bool water=false;
                for (int span = 2; span <= FreightRules.MaxBridgeSpan; span++)
                {
                    var interior=Plus(bank,direction,span-1);
                    if(!FixedMath.InBounds(interior))break;
                    water|=state.Cells[FixedMath.Index(interior)].Surface==Surface.Water;
                    if(!water)continue;
                    var end = Plus(bank, direction, span);
                    if (!FixedMath.InBounds(end)) break;
                    if (!Dry(state,end) || Rise(state,bank,end)>span*5)continue;
                    var middle = Plus(end, direction);
                    var terminal = Plus(end, direction, 2);
                    var origin = Plus(end, direction, 3);
                    if (!Dry(state, middle) || !Dry(state, terminal) || !Dry(state, origin) ||
                        blocked.Contains(end) || blocked.Contains(middle) || blocked.Contains(terminal) || blocked.Contains(origin) ||
                        Rise(state, end, middle) > 5 || Rise(state, middle, terminal) > 5) continue;
                    bool clear=true;
                    for(int n=1;n<span;n++)
                    {
                        var point=Plus(bank,direction,n);
                        var cell=state.Cells[FixedMath.Index(point)];
                        int deck=(state.Cells[FixedMath.Index(bank)].HeightDm*(span-n)+state.Cells[FixedMath.Index(end)].HeightDm*n)/span;
                        if(blocked.Contains(point) || cell.Surface==Surface.Mountain || cell.HeightDm>deck){clear=false;break;}
                    }
                    if(!clear)continue;
                    foreach (var side in new[] { new CellPos(-direction.Y, direction.X), new CellPos(direction.Y, -direction.X) })
                    {
                        var access = Plus(origin, side);
                        if (!Dry(state, access) || blocked.Contains(access)) continue;
                        candidates.Add(new BridgePlacement { A = bank, B = end, Step = direction, Span = span,
                            Origin = origin, Access = access, Cost = reached[approach]+1+span });
                        break;
                    }
                }
            }
            foreach (var candidate in candidates.OrderBy(x => x.Cost).ThenBy(x => x.A).ThenBy(x => x.B))
            {
                var path = new List<CellPos>();
                var cursor = Plus(candidate.A,candidate.Step,-1);
                while (!cursor.Equals(start)) { path.Add(cursor); cursor = previous[cursor]; }
                path.Add(start);
                path.Reverse();
                if(path.Contains(candidate.A))continue;
                path.Add(candidate.A);
                var terminal = Plus(candidate.B, candidate.Step, 2);
                if (path.Contains(candidate.B) || path.Contains(candidate.Access) || path.Contains(candidate.Origin) || path.Contains(terminal) || path.Contains(Plus(candidate.B, candidate.Step))) continue;
                int rotation=FreightStationLayout.Rotation(candidate.Origin,candidate.Access);
                bool ClearYard(int r)=>FreightStationLayout.Footprint(candidate.Origin,r).All(p=>Dry(state,p) && Rise(state,p,candidate.Origin)<=3 &&
                    !blocked.Contains(p) && !path.Contains(p) && !FreightGraph.OnSegment(candidate.A,candidate.B,p) &&
                    !FreightGraph.OnSegment(candidate.B,terminal,p) && !state.Freight.Links.Any(l=>FreightGraph.OnSegment(l.A,l.B,p)));
                if(!ClearYard(rotation) && !ClearYard(rotation+4))continue;
                for (int i = 1; i < path.Count; i++)
                    if (!state.Freight.Links.Any(x => x.A.Equals(path[i - 1]) && x.B.Equals(path[i]) || x.A.Equals(path[i]) && x.B.Equals(path[i - 1])))
                        Link(state, path[i - 1], path[i], true);
                // The fixture is prebuilt, just like its other track and stations.
                // The ordinary construction path is covered by the bridge tests.
                state.Freight.Links.Add(new FreightLink { Id = state.NextId++, A = candidate.A, B = candidate.B,
                    Bridge = true, Mode = TransportMode.Rail, Length = candidate.Span * 4000, Slope = Rise(state, candidate.A, candidate.B) });
                state.GraphVersion++;
                Link(state, candidate.B, Plus(candidate.B, candidate.Step), true);
                Link(state, Plus(candidate.B, candidate.Step), terminal, true);
                var remote = Station(state, candidate.Origin, candidate.Access, terminal);
                var route = state.Freight.Routes.Single(x => x.Id == train.RequestedRouteId);
                foreach (var stop in route.Stops.Where(x => x.BuildingId == oldHome.Id)) stop.BuildingId = remote.Id;
                var lot = state.Lots.Single(x => x.InventoryId == oldHome.InventoryId && x.Resource == Resource.Coal);
                var transfer = new Reservation { Id = state.NextId++, OwnerId = remote.Id, LotId = lot.Id,
                    DestinationInventoryId = remote.InventoryId, Resource = Resource.Coal, Quantity = lot.Quantity };
                state.Reservations.Add(transfer);
                StockTransactions.CommitTransfer(state, transfer, () => state.NextId++);
                train.Cell = terminal;
                train.HomeStation = remote.Id;
                state.Inventories.Single(x => x.Id == train.InventoryId).Location = terminal;
                return;
            }
            throw new InvalidOperationException("M1 load bridge unavailable for seed " + state.Seed);
        }

        private static CellPos Plus(CellPos a, CellPos direction, int amount = 1) => new CellPos(a.X + direction.X * amount, a.Y + direction.Y * amount);
        private static int Rise(GameState state, CellPos a, CellPos b) => Math.Abs(state.Cells[FixedMath.Index(a)].HeightDm - state.Cells[FixedMath.Index(b)].HeightDm);
        private static bool Dry(GameState state, CellPos cell) => FixedMath.InBounds(cell) &&
            state.Cells[FixedMath.Index(cell)].Surface != Surface.Water && state.Cells[FixedMath.Index(cell)].Surface != Surface.Mountain;
    }
}
