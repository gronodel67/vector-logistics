using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VectorLogistics.Core;

namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
        private FreightRoute freightDraft;
        private readonly List<(TMP_InputField Input, int Min, int Max, Action<int> Change)> freightNumbers =
            new List<(TMP_InputField, int, int, Action<int>)>();
        private TMP_Text freightDetails;
        private long freightInspection;
        private RectTransform freightDrawer;
        private ulong freightSubmission;

        private void FreightBuildActions(Transform col)
        {
            var card = ui.Card(col);
            ui.Button(card, L.Text("freight.track"), () => host.SetFreightTool(FreightCommandKind.Track, TransportMode.Rail), icon: UiIcon.Route);
            ui.Button(card, L.Text("building.FreightStation"), () => host.SetFreightTool(FreightCommandKind.Station, TransportMode.Rail), icon: UiIcon.Warehouse);
            ui.Button(card, L.Text("freight.roadBridge"), () => host.SetFreightTool(FreightCommandKind.Bridge, TransportMode.Road), icon: UiIcon.Road);
            ui.Button(card, L.Text("freight.railBridge"), () => host.SetFreightTool(FreightCommandKind.Bridge, TransportMode.Rail), icon: UiIcon.Route);
            ui.Button(card, L.Text("freight.siding"), () => host.SetFreightTool(FreightCommandKind.Siding, TransportMode.Rail), icon: UiIcon.Center);
        }

        private GameCommand NetworkCommand(FreightCommandKind kind, long entity = 0) =>
            new GameCommand { Kind = CommandKind.Freight, EntityId = entity, Freight = new FreightCommand { Kind = kind } };

        private void FreightPurchase(Transform col, FreightClass kind, long station = 0)
        {
            ui.Button(col, L.Text("freight.class." + kind), () =>
            {
                var command = NetworkCommand(FreightCommandKind.Order, station);
                command.Freight.Class = kind;
                host.Submit(command);
            }, icon: kind == FreightClass.Train ? UiIcon.Route : UiIcon.Truck);
            ui.Label(col, L.Text("freight.orderPrice", L.Money(FreightRules.Price(kind)), host.Config.TruckDelay), 14, UiTheme.Muted);
            ui.Label(col,L.Text("freight.capacity",FreightRules.Capacity(kind))+" В· "+string.Join(" В· ",Enum.GetValues(typeof(Resource)).Cast<Resource>().Where(x=>TownRules.ResourceAllowed(host.State,x)).Where(x=>FreightRules.Compatible(kind,x)).Select(x=>L.Text("resource."+x))),14,UiTheme.Muted);
        }

        private string FreightFacilityName(Building site) => L.Text("building." + site.Kind) + " #" + site.Id;
        private string FreightName(FreightRoute route) => string.IsNullOrEmpty(route.Name) ? L.Text("freight.routeId", route.Id) : route.Name;
        private Building[] FreightFacilities(TransportMode mode) => host.State.Buildings.Where(x => x.Stage == Stage.Ready &&
            !FreightRules.IsLinear(x.Kind) && x.Kind != BuildingKind.RecoveryCache && x.Kind != BuildingKind.Bunkhouse &&
            (mode == TransportMode.Road || x.Kind == BuildingKind.FreightStation)).OrderBy(x => x.Id).ToArray();

        private void FreightRoutes()
        {
            var col = Panel(L.Text("nav.route"));
            foreach (var mode in new[] { TransportMode.Road, TransportMode.Rail })
            {
                ui.Button(col, L.Text("freight.add." + mode), () =>
                {
                    freightDraft = new FreightRoute { Mode = mode, Enabled = true };
                    Show("freightEdit");
                }, icon: UiIcon.Add);
            }
            foreach (var route in host.State.Freight.Routes.OrderBy(x => x.Id))
            {
                var card = ui.Card(col);
                var carriers = host.State.Freight.Carriers.Where(x => x.RequestedRouteId == route.Id).ToArray();
                ui.Button(card, FreightName(route), () =>
                {
                    freightDraft = CanonicalStateWriter.Clone(route);
                    Show("freightEdit");
                }, icon: route.Mode == TransportMode.Rail ? UiIcon.Route : UiIcon.Truck);
                ui.Label(card, L.Text("freight.routeSummary", L.Text("freight.mode." + route.Mode), carriers.Length,
                    L.Text(route.Enabled ? "freight.enabled" : "freight.disabled")), 15, UiTheme.Muted);
                foreach (var carrier in carriers.Where(x => x.Reason != Reason.None).Take(3))
                    ui.Label(card, "#" + carrier.Id + " В· " + L.Text("reason." + carrier.Reason), 14);
            }
            ui.Label(col, L.Text("freight.fleet"), 20);
            foreach (var carrier in host.State.Freight.Carriers.OrderBy(x => x.Id))
                ui.Button(col, L.Text("freight.class." + carrier.Class) + " #" + carrier.Id + (carrier.Arrived ? "" : " В· " + L.Text("freight.enRoute")),
                    () => { host.Selection = carrier.Id; Show("inspector"); }, icon: carrier.Class == FreightClass.Train ? UiIcon.Route : UiIcon.Truck);
            ui.Button(col, L.Text("freight.refresh"), ReloadPage, icon: UiIcon.Check);
        }

        private bool ReadFreightNumbers(bool showError)
        {
            foreach (var field in freightNumbers)
            {
                if (!int.TryParse(field.Input.text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) ||
                    value < field.Min || value > field.Max)
                {
                    if (showError) { field.Input.Select(); Toast(L.Text("freight.numeric", field.Min, field.Max)); }
                    return false;
                }
                field.Change(value);
            }
            return true;
        }

        private void FreightNumber(Transform col, string key, int value, int min, int max, Action<int> change)
        {
            var row = ui.Row(col);
            ui.Label(row, L.Text(key), 14);
            var field = ui.Input(row, value.ToString(CultureInfo.InvariantCulture), "", 5);
            freightNumbers.Add((field, min, max, change));
        }

        private void ReorderFreight(int index, int shift)
        {
            if (!ReadFreightNumbers(true)) return;
            var stop = freightDraft.Stops[index];
            freightDraft.Stops.RemoveAt(index);
            freightDraft.Stops.Insert(index + shift, stop);
            ReloadPage();
        }

        private void EditFreightRoute()
        {
            if (freightDraft == null || host.State?.Freight == null) { Show("route"); return; }
            var col = Panel(L.Text("freight.editor"));
            freightNumbers.Clear();
            var draft = freightDraft;
            var sites = FreightFacilities(draft.Mode);
            ui.Label(col, L.Text("freight.mode." + draft.Mode), 14, UiTheme.Accent);
            var name = ui.Input(col, draft.Name, L.Text("freight.name"), 64);
            name.onValueChanged.AddListener(x => draft.Name = x);
            FreightNumber(col, "freight.priority", draft.Priority, 0, 9, x => draft.Priority = x);
            ui.Dropdown(col, new[] { L.Text("freight.disabled"), L.Text("freight.enabled") }, draft.Enabled ? 1 : 0, x => draft.Enabled = x == 1);

            for (int i = 0; i < draft.Stops.Count; i++)
            {
                var stop = draft.Stops[i];
                int index = i;
                var card = ui.Card(col);
                var toolbar = ui.Row(card);
                ui.Label(toolbar, L.Text("freight.stop", i + 1), 16);
                ui.IconButton(toolbar, UiIcon.Up, L.Text("freight.up"), () => ReorderFreight(index, -1), i > 0, 36);
                ui.IconButton(toolbar, UiIcon.Down, L.Text("freight.down"), () => ReorderFreight(index, 1), i + 1 < draft.Stops.Count, 36);
                ui.IconButton(toolbar, UiIcon.Delete, L.Text("freight.remove"), () =>
                {
                    if (!ReadFreightNumbers(true)) return;
                    draft.Stops.RemoveAt(index);
                    ReloadPage();
                }, true, 36);
                if (sites.Length > 0)
                    ui.Dropdown(card, sites.Select(FreightFacilityName).ToArray(), Math.Max(0, Array.FindIndex(sites, x => x.Id == stop.BuildingId)),
                        value => stop.BuildingId = sites[value].Id);
                foreach (var op in stop.Operations)
                {
                    var section = ui.Card(card, 6);
                    var operations = ui.Row(section);
                    ui.Dropdown(operations, new[] { L.Text("freight.load"), L.Text("freight.unload") }, (int)op.Kind,
                        value => { if (!ReadFreightNumbers(true)) return; op.Kind = (OperationKind)value; ReloadPage(); });
                    ui.IconButton(operations, UiIcon.Delete, L.Text("freight.remove"), () =>
                    {
                        if (!ReadFreightNumbers(true)) return;
                        stop.Operations.Remove(op); ReloadPage();
                    }, stop.Operations.Count > 1, 36);
                    ui.Dropdown(section, Enum.GetValues(typeof(Resource)).Cast<Resource>().Where(x=>TownRules.ResourceAllowed(host.State,x)).Select(x => L.Text("resource." + x)).ToArray(),
                        (int)op.Resource, value => { if (!ReadFreightNumbers(true)) return; op.Resource = (Resource)value; if (host.State.Industry==null&&op.Resource != Resource.Steel) op.OwnOnly = false; ReloadPage(); });
                    if (op.Resource == Resource.Steel||host.State.Industry!=null) ui.Dropdown(section, new[] { L.Text("freight.anyOrigin"), L.Text("freight.ownOrigin") },
                        op.OwnOnly ? 1 : 0, value => op.OwnOnly = value == 1);
                    FreightNumber(section, "freight.quantity", op.Quantity, 1, 24, x => op.Quantity = x);
                    if (op.Kind == OperationKind.Load)
                    {
                        ui.Dropdown(section, Enum.GetValues(typeof(FreightWait)).Cast<FreightWait>().Select(x => L.Text("freight.wait." + x)).ToArray(),
                            (int)op.Wait, value => { if (!ReadFreightNumbers(true)) return; op.Wait = (FreightWait)value; ReloadPage(); });
                        if (op.Wait == FreightWait.Percent) FreightNumber(section, "freight.percent", op.Percent, 0, 100, x => op.Percent = x);
                        if (op.Wait != FreightWait.Immediate) FreightNumber(section, "freight.timeout", op.Timeout, 1, 600, x => op.Timeout = x);
                    }
                }
                ui.Button(card, L.Text("freight.addOp"), () =>
                {
                    if (!ReadFreightNumbers(true)) return;
                    stop.Operations.Add(new FreightOperation { Wait = FreightWait.Immediate, Resource = stop.Operations[0].Resource });
                    ReloadPage();
                }, stop.Operations.Count < FreightRules.MaxOperations, icon: UiIcon.Add);
            }

            ui.Button(col, L.Text("freight.addStop"), () =>
            {
                if (!ReadFreightNumbers(true)) return;
                draft.Stops.Add(new FreightStop { BuildingId = sites[Math.Min(draft.Stops.Count, sites.Length - 1)].Id,
                    Operations = new List<FreightOperation> { new FreightOperation { Kind = draft.Stops.Count == 0 ? OperationKind.Load : OperationKind.Unload,
                        Resource = Resource.Steel, Wait = FreightWait.Immediate } } });
                ReloadPage();
            }, sites.Length > 0 && draft.Stops.Count < FreightRules.MaxStops, icon: UiIcon.Add);
            ui.Button(col, L.Text("freight.check"), () =>
            {
                if (!ReadFreightNumbers(true)) { host.Audio.Feedback(SfxId.ui_denied,5);return; }
                var reason = host.Simulation.CheckFreightRoute(draft, out int index);
                Toast(reason == Reason.None ? L.Text("freight.connected") : L.Text("freight.routeError", index + 1,
                    (index + 1) % Math.Max(1, draft.Stops.Count) + 1, L.Text("reason." + reason)));
                host.Audio.Feedback(reason==Reason.None?SfxId.ui_confirm:SfxId.ui_denied,5);
            }, icon: UiIcon.Check);
            ui.Button(col, L.Text("freight.apply"), () =>
            {
                if (!ReadFreightNumbers(true)) { host.Audio.Feedback(SfxId.ui_denied,5);return; }
                var command = NetworkCommand(FreightCommandKind.Route);
                command.ExpectedRevision = draft.Revision;
                command.Freight.Route = draft;
                host.Submit(command);
                freightSubmission = command.Sequence;
            }, accent: true, icon: UiIcon.Check);
            ui.Button(col, L.Text("freight.back"), () => Show("route"), icon: UiIcon.Route);
        }

        private bool InspectFreight()
        {
            var network = host.State?.Freight;
            if (network == null) return false;
            long id = host.Selection;
            var carrier = network.Carriers.FirstOrDefault(x => x.Id == id);
            var site = host.State.Buildings.FirstOrDefault(x => x.Id == id && x.Kind == BuildingKind.FreightStation);
            var link = network.Links.FirstOrDefault(x => x.Id == id);
            if (carrier == null && site == null && link == null) return false;
            var col = Panel(carrier != null ? L.Text("freight.class." + carrier.Class) : site != null ?
                FreightFacilityName(site) : L.Text(link.Bridge ? (link.Mode == TransportMode.Road ? "freight.roadBridge" : "freight.railBridge") : "freight.track"));
            freightInspection = id;
            freightDrawer = drawer;
            freightDetails = ui.Label(col, "", 15);
            if (carrier != null)
            {
                var routes = network.Routes.Where(x => x.Mode == FreightRules.Mode(carrier.Class)).OrderBy(x => x.Id).ToArray();
                var options = new[] { L.Text("freight.unassigned") }.Concat(routes.Select(FreightName)).ToArray();
                int index = 1 + Array.FindIndex(routes, x => x.Id == carrier.RequestedRouteId);
                int selected = index;
                ui.Dropdown(col, options, index, x => selected = x);
                ui.Button(col, L.Text("freight.assign"), () =>
                {
                    var command = NetworkCommand(FreightCommandKind.Assign, id);
                    command.Freight.RouteId = selected == 0 ? 0 : routes[selected - 1].Id;
                    host.Submit(command);
                }, carrier.Arrived, icon: UiIcon.Check);
                ui.Button(col, L.Text("freight.center"), () => host.CameraController.Center(host.World.Position(
                    host.State.Freight.Carriers.Single(x => x.Id == id).Cell)), icon: UiIcon.Center);
            }
            else if (site?.Stage == Stage.Ready) FreightPurchase(col, FreightClass.Train, site.Id);
            else if (site != null || link != null && host.State.Buildings.Any(x => x.Id == id))
                ui.Button(col, L.Text("freight.cancel"), () => host.Submit(new GameCommand { Kind = CommandKind.CancelSite, EntityId = id }), icon: UiIcon.Delete);
            else if (link != null)
                ui.Button(col, L.Text("freight.close"), () => host.Submit(NetworkCommand(FreightCommandKind.CloseLink, id)), !link.Closing, icon: UiIcon.Delete);
            RefreshFreightPanel();
            return true;
        }

        private void RefreshFreightPanel()
        {
            if (freightSubmission != 0 && host.State.Freight != null)
            {
                var receipt = host.State.Receipts.FirstOrDefault(x => x.Sequence == freightSubmission);
                if (receipt == null || receipt.Status != ReceiptStatus.Queued) freightSubmission = 0;
                if (receipt?.Status == ReceiptStatus.Accepted)
                {
                    freightDraft = CanonicalStateWriter.Clone(host.State.Freight.Routes.Single(x => x.Id == receipt.CreatedIds[0]));
                    Toast(L.Text("freight.applied"));
                    if (page == "freightEdit") Show("route");
                }
            }
            if (drawer != freightDrawer || freightDetails == null || host.State.Freight == null) return;
            var state = host.State;
            var carrier = state.Freight.Carriers.FirstOrDefault(x => x.Id == freightInspection);
            var link = state.Freight.Links.FirstOrDefault(x => x.Id == freightInspection);
            var site = state.Buildings.FirstOrDefault(x => x.Id == freightInspection);
            var lines = new List<string>();
            long inventory = carrier?.InventoryId ?? site?.InventoryId ?? 0;
            if (inventory != 0)
            {
                var lots = state.Lots.Where(x => x.InventoryId == inventory).ToArray();
                var inbound = state.Reservations.Where(x => x.DestinationInventoryId == inventory).ToArray();
                lines.Add(L.Text("freight.stock", lots.Sum(x => x.Quantity), state.Inventories.Single(x => x.Id == inventory).Capacity, inbound.Sum(x => x.Quantity)));
                foreach (var stock in lots.GroupBy(x => (x.Resource, x.Origin)))
                    lines.Add(L.Text("resource." + stock.Key.Resource) + " В· " + L.Text("origin." + stock.Key.Origin) + " В· " + stock.Sum(x => x.Quantity));
                foreach(var lot in lots)lines.Add(L.Text("freight.lot",lot.Id,lot.ParentId,lot.ProductionId,lot.SourceEventId));
                if (carrier != null)
                {
                    var route = state.Freight.Routes.FirstOrDefault(x => x.Id == carrier.RouteId);
                    if (route != null){lines.Add(FreightName(route) + " В· " + L.Text("freight.stop", carrier.Stop + 1));
                        if(carrier.Revision!=route.Revision)lines.Add(L.Text("freight.pendingRevision",carrier.Revision,route.Revision));}
                    if(carrier.RequestedRouteId!=carrier.RouteId)lines.Add(L.Text("freight.pendingAssignment"));
                    if (carrier.Goal >= 0) lines.Add(L.Text("freight.operationProgress", carrier.Transferred, carrier.Goal, carrier.WaitTicks));
                    if (carrier.TraversedLink != 0) lines.Add(L.Text("freight.permit", carrier.TraversedLink));
                    if (carrier.Reason != Reason.None) lines.Add(L.Text("reason." + carrier.Reason) + (carrier.BlockerEntity == 0 ? "" : " В· #" + carrier.BlockerEntity));
                    if (!carrier.Arrived) lines.Add(L.Text("freight.enRoute"));
                }
                else
                {
                    foreach (var other in state.Freight.Carriers.Where(x => x.BlockerEntity == site.Id))
                        lines.Add(L.Text("freight.class." + other.Class) + " #" + other.Id + " В· " + L.Text("reason." + other.Reason));
                }
            }
            if (site != null && site.Stage < Stage.Ready)
                lines.Add(L.Text("freight.work", site.Work, host.Config.Definition(site.Kind).Work) + " В· " + L.Text("reason." + Simulation.Blocker(state, site, host.Config)));
            if (link != null)
            {
                lines.Add(L.Text("freight.segment", link.Length / 1000, link.Slope));
                if (link.Closing) lines.Add(L.Text("reason.RoadClosing"));
                foreach (var other in state.Freight.Carriers.Where(x => x.TraversedLink == link.Id || x.TailLink == link.Id ||
                    x.Class == FreightClass.Train && (x.Path.Skip(x.PathIndex).Contains(link.Id) || x.PathIndex<2 && x.Path.Count>0 && x.Path[0]==link.Id)))
                    lines.Add(L.Text("freight.permit", other.Id));
            }
            freightDetails.text = string.Join("\n", lines);
        }
    }
}
