using System;
using System.Linq;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
        private void Build()
        {
            var col=Panel(L.Text("nav.build"));
            if(host.State?.Freight!=null&&host.State.Town==null)FreightBuildActions(col);
            foreach(var kind in (host.State?.Town==null?Array.Empty<BuildingKind>():new[]{BuildingKind.Residence,BuildingKind.Canteen,BuildingKind.Shop,BuildingKind.Clinic}).Concat(new[]{BuildingKind.Road,BuildingKind.Warehouse,BuildingKind.Bunkhouse,BuildingKind.Mine,BuildingKind.Steelworks}).Concat(host.Config.Industry?.Recipes.Select(r=>r.Building.Kind).Where(IndustryArt.HasModel)??Array.Empty<BuildingKind>()))
            {
                var def=host.Config.Definition(kind);var value=kind;
                var card=ui.Card(col);ui.Button(card,L.Text("building."+kind),()=>host.SetBuildTool(value),true,host.BuildTool==kind,IconLibrary.ForKey("building."+kind));
                var price=ui.Row(card);ui.Icon(price,UiIcon.Cash,20,UiTheme.Accent);ui.Label(price,L.Money(def.Fee),16);ui.Icon(price,UiIcon.Boards,20);ui.Label(price,def.Boards.ToString(),16);ui.Icon(price,UiIcon.Steel,20);ui.Label(price,def.Steel.ToString(),16);
            }
            if(host.State?.Town!=null)FreightBuildActions(col);
            if(host.State?.Industry!=null)ui.Button(col,L.Text("nav.survey"),()=>Show("survey"),icon:UiIcon.Center);
            ui.Button(col,L.Text("build.cancelTool"),()=>{host.BuildTool=null;host.ResetFreightTool();});
            ui.Help(col,L.Text("build.instructions")+"\n\n"+L.Text("build.planDescription"));
            ui.Button(col,L.Text("build.plan"),()=>{
                foreach(var c in ScenarioCommands.Setup().Where(c=>c.Kind==CommandKind.PlaceBuilding||c.Kind==CommandKind.PlaceRoadPolyline))host.Submit(c);
                Toast(L.Text("command.queued"));});
        }
    }
}
