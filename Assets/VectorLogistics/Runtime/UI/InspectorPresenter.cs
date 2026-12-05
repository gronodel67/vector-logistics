using System.Linq;
using System.Collections.Generic;
using System.Text;
using VectorLogistics.Core;
namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
        private UnityEngine.UI.Image inspectorBar;private long inspectorInventory;private readonly Dictionary<int,TMPro.TMP_Text> inspectorStocks=new Dictionary<int,TMPro.TMP_Text>();
        private void Inspector()
        {
            var col=Panel(L.Text("inspector.title"));var building=host.State.Buildings.FirstOrDefault(x=>x.Id==host.Selection);var status=building==null?Reason.None:Simulation.Blocker(host.State,building,host.Config);
            var inspectedWorker=host.State.Workers.FirstOrDefault(w=>w.Id==host.Selection);
            var professionIcon=host.State.Town==null||inspectedWorker==null?UiIcon.Center:inspectedWorker.Profession==Profession.Industrial?UiIcon.Steelworks:inspectedWorker.Profession==Profession.Service?UiIcon.Market:UiIcon.Worker;
            ui.Icon(col,building==null?professionIcon:IconLibrary.ForKey("building."+building.Kind),48,UiTheme.Accent);
            if(building!=null){var row=ui.Row(col);ui.Icon(row,status==Reason.None?UiIcon.Working:IconLibrary.ForKey("reason."+status),24,status==Reason.None?UiTheme.Accent:UiTheme.Coral);ui.Label(row,L.Text("reason."+status),15);if(building.Stage<Stage.Ready)inspectorBar=ui.Progress(col,(float)building.Work/System.Math.Max(1,host.Config.Definition(building.Kind).Work));}
            AddEventInspector(col,building);TownInspector(col,building);details=ui.Label(col,InspectorText(),16);
            inspectorInventory=building!=null?building.InventoryId:host.State.Vehicles.FirstOrDefault(x=>x.Id==host.Selection)?.InventoryId??host.State.Workers.FirstOrDefault(x=>x.Id==host.Selection)?.InventoryId??0;
            if(inspectorInventory!=0){var stocks=ui.Card(col,8);foreach(Resource resource in System.Enum.GetValues(typeof(Resource)).Cast<Resource>().Where(r=>TownRules.ResourceAllowed(host.State,r)))foreach(Origin origin in System.Enum.GetValues(typeof(Origin))){var row=ui.Row(stocks);ui.Icon(row,IconLibrary.ForKey("resource."+resource),24);var label=ui.Label(row,"",14);label.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth=1;inspectorStocks[(int)resource*4+(int)origin]=label;}UpdateInspectorStocks();}
            ui.Button(col,L.Text("action.center"),()=>host.Center(host.Selection));
            ui.Button(col,L.Text("ui.help"),OpenSelectionHelp,icon:UiIcon.Help);
            var site=host.State.Buildings.FirstOrDefault(x=>x.Id==host.Selection);
            if(site!=null && site.Stage<Stage.Ready)ui.Button(col,L.Text("build.cancelSite"),()=>host.Submit(new GameCommand{Kind=CommandKind.CancelSite,EntityId=site.Id}));
            if(host.State.Roads.Any(x=>x.Id==host.Selection))ui.Button(col,L.Text("build.removeRoad"),()=>host.Submit(new GameCommand{Kind=CommandKind.RemoveRoad,EntityId=host.Selection}));
            ui.Button(col,L.Text("inspector.gate"),()=>{host.Selection=host.State.Buildings.Single(x=>x.Kind==BuildingKind.Gate).Id;host.Center(host.Selection);Show("inspector");});
            ui.Button(col,L.Text("nav.route"),()=>Show("route"));ui.Button(col,L.Text("market.orders"),()=>Show("orders"));
        }
        private void UpdateInspectorStocks()
        {
            if(inspectorInventory==0)return;foreach(var pair in inspectorStocks){if(pair.Value==null)continue;var resource=(Resource)(pair.Key/4);var origin=(Origin)(pair.Key%4);long amount=host.State.Lots.Where(x=>x.InventoryId==inspectorInventory&&x.Resource==resource&&x.Origin==origin).Sum(x=>x.Quantity);pair.Value.transform.parent.gameObject.SetActive(amount>0);pair.Value.text=L.Text("inspector.lot",L.Text("resource."+resource),amount,L.Text("origin."+origin));}
        }
        private string InspectorText()
        {
            if(host.State==null)return "";var s=host.State;var b=s.Buildings.FirstOrDefault(x=>x.Id==host.Selection);var v=s.Vehicles.FirstOrDefault(x=>x.Id==host.Selection);var w=s.Workers.FirstOrDefault(x=>x.Id==host.Selection);
            var text=new StringBuilder();long inventory=0;if(s.ExpeditionState!=4 && (host.Selection==s.StarterReservedIds[16]||host.Selection==s.StarterReservedIds[18]))return L.Text("inspector.expedition",s.ExpeditionProgress/1000m,129);if(s.Industry==null&&host.Selection==s.DepositId)return L.Text("inspector.deposit",s.DepositAnchor.X,s.DepositAnchor.Y,s.DepositRemaining);
            if(b!=null)
            {
                text.AppendLine(L.Text("inspector.entity",L.Text("building."+b.Kind),b.Id,b.Origin.X,b.Origin.Y));text.AppendLine(L.Text("inspector.stage",L.Text("stage."+b.Stage),b.Work));inventory=b.InventoryId;
                text.AppendLine(L.Text("inspector.labor",s.Workers.Count(x=>x.TargetId==b.Id),s.Workers.Count(x=>x.TargetId==b.Id&&x.Motion.Path.Count==0)));
                text.AppendLine(L.Text("reason."+Simulation.Blocker(s,b,host.Config)));
                AppendIndustryInfo(text,b);if(b.JobId!=0)text.AppendLine(L.Text("inspector.job",b.JobId,b.JobWork));
            }
            if(v!=null){text.AppendLine(L.Text("inspector.entity",L.Text("vehicle."+v.Kind),v.Id,v.Motion.Cell.X,v.Motion.Cell.Y));text.AppendLine(L.Text("vehicleStatus."+v.Status));text.AppendLine(L.Text("inspector.vehicle",v.StopIndex+1,v.OperationIndex+1,v.Transferred,v.EffectiveTarget,v.WaitTicks));inventory=v.InventoryId;}
            if(w!=null){text.AppendLine(L.Text("inspector.entity",L.Text(s.Town==null?"worker.universal":"profession."+w.Profession),w.Id,w.Motion.Cell.X,w.Motion.Cell.Y));text.AppendLine(L.Text("worker.info",w.Mood,L.Text("task."+w.Task),w.HousingId,L.Wage(s.Obligations.Where(x=>x.EntityId==w.Id).Sum(x=>x.Unpaid))));text.AppendLine(L.Text("worker.wage",s.Town==null?L.Money(w.Wage):L.Wage(w.Wage),w.EmployedSinceTick,w.BedSlot+1));inventory=w.InventoryId;}
            if(s.Roads.Any(x=>x.Id==host.Selection)){var road=s.Roads.Single(x=>x.Id==host.Selection);text.AppendLine(L.Text("inspector.road",road.Id,road.A.X,road.A.Y,road.B.X,road.B.Y));text.AppendLine(L.Text(road.Closing?"reason.RoadClosing":"reason.None"));}
            if(inventory!=0)
            {
                var inv=s.Inventories.First(x=>x.Id==inventory);text.AppendLine(L.Text("inspector.stock",s.Lots.Where(x=>x.InventoryId==inventory).Sum(x=>x.Quantity),inv.Capacity));

                text.AppendLine(L.Text("inspector.reserved",s.Reservations.Where(x=>x.DestinationInventoryId==inventory).Sum(x=>x.Quantity)));
                foreach(var truck in s.Vehicles.Where(x=>x.TargetId==host.Selection && x.Kind==VehicleKind.Truck))text.AppendLine(L.Text("inspector.incoming",truck.Id,L.Text("vehicleStatus."+truck.Status)));
            }
            text.AppendLine(TownInspection(b,w));return text.ToString();
        }
    }
}
