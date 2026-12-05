using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
        private Route routeDraft;private int routeRevision;private bool routeMapPreview;private int expandedStop=-1;
        private void RouteEditor(){if(!routeMapPreview){routeDraft=CanonicalStateWriter.Clone(host.State.Route);routeRevision=host.State.Route.Revision;}routeMapPreview=false;DrawRoute();}
        public void ShowRouteMap(){if(routeDraft==null||routeDraft.Stops.Count<2)return;host.BuildTool=null;host.World.PreviewRoute(routeDraft);routeMapPreview=true;page="route-map";details=null;if(drawer!=null)drawer.gameObject.SetActive(false);if(UnityEngine.EventSystems.EventSystem.current!=null)UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);Toast(L.Text("route.mapHint"));}
        private string FacilityName(Building b){var peers=host.State.Buildings.Where(x=>x.Kind==b.Kind&&x.Stage!=Stage.Cancelled).OrderBy(x=>x.Id).ToArray();return L.Text("building."+b.Kind)+(peers.Length>1?" "+(Array.FindIndex(peers,x=>x.Id==b.Id)+1):"");}
        private void DrawRoute()
        {
            host.World.PreviewRoute(routeDraft);var col=Panel(L.Text("nav.route"));var name=ui.Input(col,routeDraft.Name=="route.steel"?L.Text("route.steel"):routeDraft.Name,L.Text("route.name"),64);name.onValueChanged.AddListener(value=>routeDraft.Name=value);
            var top=ui.Row(col);ui.Button(top,L.Text("route.template"),()=>{try{routeDraft=ScenarioCommands.CanonicalRoute(host.State);routeDraft.Id=host.State.Route.Id;expandedStop=-1;DrawRoute();}catch{Toast(L.Text("route.buildFirst"));}},true,false,UiIcon.Route);
            ui.IconButton(top,UiIcon.Add,L.Text("route.addStop"),()=>{if(routeDraft.Stops.Count>=256)return;var facility=host.State.Buildings.First(x=>x.Stage==Stage.Ready);routeDraft.Stops.Add(new RouteStop{BuildingId=facility.Id,Operations=new List<RouteOperation>{ScenarioCommands.Op(OperationKind.Load,Resource.Coal)}});expandedStop=routeDraft.Stops.Count-1;DrawRoute();});
            var facilities=host.State.Buildings.Where(x=>x.Stage==Stage.Ready&&(x.Kind==BuildingKind.Gate||x.Kind==BuildingKind.Camp||x.Kind==BuildingKind.Warehouse||x.Kind==BuildingKind.Mine||x.Kind==BuildingKind.Steelworks)).OrderBy(x=>x.Id).ToArray();
            if(routeDraft.Stops.Count==0){var empty=ui.Card(col);ui.Icon(empty,UiIcon.Route,40,UiFactory.Muted);ui.Label(empty,L.Text("ui.noStops"),17);}
            for(int index=0;index<routeDraft.Stops.Count;index++)
            {
                int i=index;var stop=routeDraft.Stops[i];var facility=host.State.Buildings.FirstOrDefault(x=>x.Id==stop.BuildingId);var card=ui.Card(col,10);var row=ui.Row(card);
                ui.Icon(row,IconLibrary.ForKey("building."+(facility==null?BuildingKind.Gate:facility.Kind)),32,UiTheme.Accent);var title=ui.Label(row,L.Text("route.stop",i+1),16);title.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth=1;
                ui.IconButton(row,UiIcon.Up,L.Text("action.up"),()=>{routeDraft.Stops.RemoveAt(i);routeDraft.Stops.Insert(i-1,stop);expandedStop=-1;DrawRoute();},i>0,30);
                ui.IconButton(row,UiIcon.Down,L.Text("action.down"),()=>{routeDraft.Stops.RemoveAt(i);routeDraft.Stops.Insert(i+1,stop);expandedStop=-1;DrawRoute();},i<routeDraft.Stops.Count-1,30);
                ui.IconButton(row,UiIcon.Delete,L.Text("action.delete"),()=>{routeDraft.Stops.RemoveAt(i);expandedStop=-1;DrawRoute();},true,30);
                ui.Button(card,facility==null?L.Text("building.Gate"):FacilityName(facility),()=>{expandedStop=expandedStop==i?-1:i;DrawRoute();},true,false,facility==null?UiIcon.Gate:IconLibrary.ForKey("building."+facility.Kind));
                if(expandedStop==i)
                {
                    ui.Dropdown(card,facilities.Select(FacilityName).ToArray(),Math.Max(0,Array.FindIndex(facilities,x=>x.Id==stop.BuildingId)),value=>{stop.BuildingId=facilities[value].Id;host.World.PreviewRoute(routeDraft);});
                    for(int operation=0;operation<stop.Operations.Count;operation++)
                    {
                        var op=stop.Operations[operation];var operationCard=ui.Card(card,6);var opRow=ui.Row(operationCard);
                        ui.Dropdown(opRow,new[]{L.Text("route.load"),L.Text("route.unload")},(int)op.Kind,value=>op.Kind=(OperationKind)value);
                        ui.IconButton(opRow,UiIcon.Delete,L.Text("action.delete"),()=>{stop.Operations.Remove(op);DrawRoute();},true,32);
                        ui.Dropdown(operationCard,Enum.GetValues(typeof(Resource)).Cast<Resource>().Select(x=>L.Text("resource."+x)).ToArray(),(int)op.Resource,value=>op.Resource=(Resource)value);
                        var quantityRow=ui.Row(operationCard);ui.Label(quantityRow,L.Text("market.quantity"),14,UiFactory.Muted);var quantity=ui.Input(quantityRow,op.Quantity.ToString(),L.Text("market.quantity"),2);quantity.onValueChanged.AddListener(value=>op.Quantity=int.TryParse(value,out int parsed)?parsed:0);
                        ui.Dropdown(operationCard,new[]{L.Text("route.any"),L.Text("route.own")},op.OwnOnly?1:0,value=>op.OwnOnly=value==1);ui.Dropdown(operationCard,new[]{L.Text("route.full"),L.Text("route.immediate")},(int)op.Wait,value=>op.Wait=(WaitMode)value);
                        var wait=ui.Row(operationCard);ui.Label(wait,L.Text("ui.wait"),14,UiFactory.Muted);var timeout=ui.Input(wait,op.Timeout.ToString(),L.Text("route.timeout"),3);timeout.onValueChanged.AddListener(value=>op.Timeout=int.TryParse(value,out int parsed)?parsed:0);
                    }
                    var add=ui.Row(card);ui.Button(add,L.Text("route.addLoad"),()=>{if(stop.Operations.Count<16)stop.Operations.Add(ScenarioCommands.Op(OperationKind.Load,Resource.Coal));DrawRoute();},true,false,UiIcon.Load);ui.Button(add,L.Text("route.addUnload"),()=>{if(stop.Operations.Count<16)stop.Operations.Add(ScenarioCommands.Op(OperationKind.Unload,Resource.Coal));DrawRoute();},true,false,UiIcon.Unload);
                }
                else
                {
                    var cargo=ui.Row(card);foreach(var op in stop.Operations.Take(5)){ui.Icon(cargo,op.Kind==OperationKind.Load?UiIcon.Load:UiIcon.Unload,18,UiFactory.Muted);ui.Icon(cargo,IconLibrary.ForKey("resource."+op.Resource),22);}
                }
                if(i<routeDraft.Stops.Count-1)ui.Icon(col,UiIcon.Down,20,UiTheme.Accent);
            }
            var trucks=host.State.Vehicles.Where(x=>x.Kind==VehicleKind.Truck).OrderBy(x=>x.Id).ToArray();
            for(int i=0;i<trucks.Length;i++){var truck=trucks[i];var row=ui.Row(col);ui.Button(row,L.Text("route.assign",i+1,L.Text("vehicleStatus."+truck.Status)),()=>host.Submit(new GameCommand{Kind=CommandKind.AssignTruck,EntityId=truck.Id}),true,truck.Assigned,UiIcon.Truck);ui.Tip(row,L.Text("vehicleStatus."+truck.Status));}
            ui.Help(col,L.Text("route.description")+"\n\n"+L.Text("route.timeoutHint")+"\n\n"+L.Text("route.cargoWarning"));
            var actions=Footer();ui.Button(actions,L.Text("route.apply"),()=>host.Submit(new GameCommand{Kind=CommandKind.ReplaceRoute,Route=CanonicalStateWriter.Clone(routeDraft),ExpectedRevision=routeRevision}),true,true,UiIcon.Check);
            ui.IconButton(actions,UiIcon.Center,L.Text("route.mapPreview"),ShowRouteMap,routeDraft.Stops.Count>=2);
            ui.IconButton(actions,host.State.Route.Enabled?UiIcon.Pause:UiIcon.Play,L.Text(host.State.Route.Enabled?"route.disable":"route.enable"),()=>host.Submit(new GameCommand{Kind=CommandKind.SetRouteEnabled,Enabled=!host.State.Route.Enabled}));
            ui.IconButton(actions,UiIcon.Check,L.Text("route.validate"),ValidateDraft);
        }
        private void ValidateDraft()
        {
            try
            {
                var candidate=Simulation.Restore(host.Config,host.Simulation.Capture());
                var receipt=candidate.Enqueue(new GameCommand{
                    Sequence=host.State.Receipts.Count==0?1:host.State.Receipts.Max(x=>x.Sequence)+1,
                    TargetTick=candidate.CurrentTick+1,Kind=CommandKind.ReplaceRoute,
                    ExpectedRevision=routeRevision,Route=CanonicalStateWriter.Clone(routeDraft)});
                if(receipt.Status==ReceiptStatus.Queued)receipt=candidate.Step().Commands.Last();
                bool accepted=receipt.Status==ReceiptStatus.Accepted;
                Toast(L.Text(accepted?"route.valid":"reason."+receipt.Reason));
                host.Audio.Feedback(accepted?SfxId.ui_confirm:SfxId.ui_denied,5);
            }
            catch
            {
                Toast(L.Text("reason.InvalidCommand"));
                host.Audio.Feedback(SfxId.ui_denied,5);
            }
        }
    }
}
