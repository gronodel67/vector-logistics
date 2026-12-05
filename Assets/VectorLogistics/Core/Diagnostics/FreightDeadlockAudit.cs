using System;
using System.Collections.Generic;
using System.Linq;

namespace VectorLogistics.Core
{
    public sealed partial class Simulation
    {
        public long[][] ObserveFreightDeadlocks(FreightDeadlockAudit audit)
        {
            return audit.Observe(s, carrier =>
            {
                var route = s.Freight.Routes.FirstOrDefault(r => r.Id == carrier.RouteId && r.Enabled);
                if (route == null) return false;
                var stop = route.Stops[carrier.Stop];
                var site = Building(stop.BuildingId);
                var operation = stop.Operations[carrier.Operation];
                bool load = operation.Kind == OperationKind.Load;
                long source = load ? site.InventoryId : carrier.InventoryId;
                long destination = load ? carrier.InventoryId : site.InventoryId;
                return Free(destination, operation.Resource) > 0 &&
                    Available(source, operation.Resource, operation.OwnOnly, load ? null : site) != null;
            });
        }
    }

    // Observes the wait-for graph without changing the simulation. A report
    // requires the same cyclic dependency and progress counters for 600 ticks.
    public sealed class FreightDeadlockAudit
    {
        private readonly Dictionary<string, long> active = new Dictionary<string, long>();
        public const int Horizon = 600;

        public long[][] Observe(GameState state, Func<FreightCarrier, bool> canDeliver)
        {
            var waiting = state.Freight.Carriers.Where(x => x.Arrived && x.TraversedLink == 0 &&
                x.Reason == Reason.WaitingLane && x.BlockingId != 0 && canDeliver(x)).ToDictionary(x => x.Id);
            var cycles = new Dictionary<string, long[]>();
            foreach (long start in waiting.Keys.OrderBy(x => x))
            {
                long id = start;
                var trail = new List<long>();
                var positions = new Dictionary<long, int>();
                while (waiting.TryGetValue(id, out var carrier))
                {
                    if (positions.TryGetValue(id, out int index))
                    {
                        var cycle = trail.Skip(index).OrderBy(x => x).ToArray();
                        string key = string.Join("/", cycle.Select(x =>
                            $"{x}:{waiting[x].BlockingId}:{waiting[x].Steps}:{waiting[x].Deliveries}"));
                        cycles[key] = cycle;
                        break;
                    }
                    positions[id] = trail.Count;
                    trail.Add(id);
                    id = carrier.BlockingId;
                }
            }
            foreach (var key in active.Keys.Where(x => !cycles.ContainsKey(x)).ToArray()) active.Remove(key);
            var stalled = new List<long[]>();
            foreach (var cycle in cycles.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                if (!active.TryGetValue(cycle.Key, out long since)) active[cycle.Key] = since = state.Tick;
                if (state.Tick - since >= Horizon) stalled.Add(cycle.Value);
            }
            return stalled.ToArray();
        }
    }
}
