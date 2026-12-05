using System;
using System.Collections.Generic;
using System.Linq;

namespace VectorLogistics.Core
{
    public sealed class FreightGraph
    {
        private readonly Dictionary<long, FreightLink> links = new Dictionary<long, FreightLink>();
        private readonly Dictionary<(TransportMode, CellPos), List<FreightLink>> adjacent =
            new Dictionary<(TransportMode, CellPos), List<FreightLink>>();

        private readonly GameState state;

        public FreightGraph(GameState state)
        {
            this.state = state;
            foreach (var road in state.Roads.OrderBy(x => x.Id))
                Add(new FreightLink { Id = road.Id, A = road.A, B = road.B, Length = 4000, Closing = road.Closing });
            var sites = new HashSet<long>(state.Buildings.Where(x => FreightRules.IsLinkSite(x.Kind)).Select(x => x.Id));
            foreach (var link in state.Freight.Links.OrderBy(x => x.Id))
                if (!sites.Contains(link.Id)) Add(link);
        }

        private void Add(FreightLink link)
        {
            links.Add(link.Id, link);
            if (link.Closing) return;
            foreach (var end in new[] { link.A, link.B })
            {
                var key = (link.Mode, end);
                if (!adjacent.TryGetValue(key, out var list)) adjacent.Add(key, list = new List<FreightLink>());
                list.Add(link);
            }
        }

        public FreightLink Link(long id) => links.TryGetValue(id, out var link) ? link : null;

        public IReadOnlyList<FreightLink> At(TransportMode mode, CellPos cell)
        {
            return adjacent.TryGetValue((mode, cell), out var list) ? (IReadOnlyList<FreightLink>)list : Array.Empty<FreightLink>();
        }

        public bool SafeBerth(CellPos cell)
        {
            var end = At(TransportMode.Rail, cell);
            if (end.Count != 1 || end[0].Bridge) return false;
            var throat = At(TransportMode.Rail, end[0].Other(cell));
            if(throat.Count!=2 || throat.Any(x=>x.Bridge))return false;
            var middle=end[0].Other(cell);
            var second=throat.First(x=>x.Id!=end[0].Id).Other(middle);
            return (cell.X==middle.X && middle.X==second.X) || (cell.Y==middle.Y && middle.Y==second.Y);
        }

        public List<long> Find(TransportMode mode, CellPos from, CellPos to, bool ignoreEvent = false)
        {
            if (from.Equals(to)) return new List<long>();
            var previous = new Dictionary<CellPos, FreightLink>();
            var distance = new Dictionary<CellPos, int> { [from] = 0 };
            var queue = new SortedSet<(int Cost, CellPos Cell)> { (0, from) };
            while (queue.Count > 0)
            {
                var first = queue.Min;
                queue.Remove(first);
                if (first.Cell.Equals(to))
                {
                    var path = new List<long>();
                    while (!to.Equals(from))
                    {
                        var link = previous[to];
                        path.Add(link.Id);
                        to = link.Other(to);
                    }
                    path.Reverse();
                    return path;
                }
                foreach (var link in At(mode, first.Cell))
                {
                    if (!ignoreEvent && EventRules.ClosedLink(state, link.A, link.B)) continue;
                    var next = link.Other(first.Cell);
                    int cost = first.Cost + link.Length;
                    if (distance.TryGetValue(next, out int old))
                    {
                        if (cost >= old) continue;
                        queue.Remove((old, next));
                    }
                    distance[next] = cost;
                    previous[next] = link;
                    queue.Add((cost, next));
                }
            }
            return null;
        }

        public static bool OnSegment(CellPos a, CellPos b, CellPos p)
        {
            return (a.X == b.X && p.X == a.X && p.Y >= Math.Min(a.Y, b.Y) && p.Y <= Math.Max(a.Y, b.Y)) ||
                   (a.Y == b.Y && p.Y == a.Y && p.X >= Math.Min(a.X, b.X) && p.X <= Math.Max(a.X, b.X));
        }
    }

    public sealed partial class Simulation
    {
        private FreightGraph freightGraph;
        private long freightGraphVersion = -1;

        private FreightGraph NetworkGraph
        {
            get
            {
                if (freightGraphVersion != s.GraphVersion)
                {
                    freightGraph = new FreightGraph(s);
                    freightGraphVersion = s.GraphVersion;
                }
                return freightGraph;
            }
        }

        private IEnumerable<CellPos> RailBerths() => s.Freight.Sidings.Concat(
            s.Buildings.Where(x => x.Kind == BuildingKind.FreightStation && x.Stage == Stage.Ready).Select(x => x.RoadEnd));

        private static CellPos FreightAccess(Building building, TransportMode mode) =>
            mode == TransportMode.Rail ? building.RoadEnd : building.Access;

        private bool FreightUsesLink(long id)
        {
            if(s.Freight==null)return false;
            var bridge=s.Freight.Links.FirstOrDefault(x=>x.Id==id && x.Bridge);
            if(bridge!=null && (s.Workers.Any(x=>FreightSurface.Interior(bridge,x.Motion.Cell) || x.Motion.Path.Count>0 && FreightSurface.Interior(bridge,x.Motion.Path[0])) ||
                s.Vehicles.Any(x=>FreightSurface.Interior(bridge,x.Motion.Cell) || x.Motion.Path.Count>0 && FreightSurface.Interior(bridge,x.Motion.Path[0]))))return true;
            return s.Freight.Carriers.Any(x =>
                x.TraversedLink == id || x.TailLink == id || x.Class == FreightClass.Train && (x.Path.Skip(x.PathIndex).Contains(id) || x.PathIndex<2 && x.Path.Count>0 && x.Path[0]==id));
        }

        private bool FreightRoadPermitOccupied(long id, CellPos exit)
        {
            return s.Freight != null && s.Freight.Carriers.Any(x => x.Arrived && x.Class != FreightClass.Train &&
                (x.TraversedLink == id && NetworkGraph.Link(id).Other(x.Cell).Equals(exit) ||
                 x.TraversedLink != 0 && NetworkGraph.Link(x.TraversedLink).Other(x.Cell).Equals(exit) ||
                 x.RoadBerth == 0 && x.Cell.Equals(exit) && !(s.Town!=null&&x.PathIndex<x.Path.Count&&NetworkGraph.Link(x.Path[x.PathIndex]).Other(x.Cell).Equals(NetworkGraph.Link(id).Other(exit)))));
        }
    }
}
