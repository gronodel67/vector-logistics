using System;
using System.Collections.Generic;
using System.Linq;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
        private void Market()
        {
            var col=Panel(L.Text("nav.market"));ui.Icon(col,UiIcon.Market,40,UiTheme.Accent);
            if(host.State.Events!=null)crisisMarket=ui.Label(col,"",15);
            if(host.State.Industry!=null){IndustryMarketPanel(col);return;}
            Resource[] resources=host.State.Town==null?new[]{Resource.Boards,Resource.Steel,Resource.Coal}:new[]{Resource.Boards,Resource.Steel,Resource.Coal,Resource.Food,Resource.HouseholdGoods};Resource resource=Resource.Boards;long quantity=10;
            var price=ui.Label(col,"");Action quote=()=>price.text=L.Text("market.quote",L.Money(host.Config.ImportPrices[(int)resource]),quantity,L.Money(quantity*host.Config.ImportPrices[(int)resource]),L.Money(host.Config.GoodsShippingBase+quantity*host.Config.GoodsShippingUnit),L.Money(quantity*host.Config.ImportPrices[(int)resource]+host.Config.GoodsShippingBase+quantity*host.Config.GoodsShippingUnit),host.Config.GoodsDelay,L.Money(host.State?.Cash??0));
            ui.Dropdown(col,resources.Select(x=>L.Text("resource."+x)).ToArray(),0,index=>{resource=resources[index];quote();});
            var input=ui.Input(col,"10",L.Text("market.quantity"),4);input.onValueChanged.AddListener(value=>{quantity=long.TryParse(value,out long parsed)?parsed:0;quote();});quote();
            ui.Button(col,L.Text("market.order"),()=>host.Submit(new GameCommand{Kind=CommandKind.OrderGoods,Goods=new List<GoodsLine>{new GoodsLine{Resource=resource,Quantity=quantity}}}),host.Simulation!=null,true);
            ui.Help(col,L.Text("market.bundleDescription"));ui.Button(col,L.Text("market.bundle"),()=>host.Submit(ScenarioCommands.Setup().First()));
            if(host.State.Freight!=null){FreightPurchase(col,FreightClass.Truck);FreightPurchase(col,FreightClass.DumpTruck);}
            else ui.Label(col,L.Text("market.truckPrice",L.Money(host.Config.TruckPrice),L.Money(host.Config.TruckShipping),host.Config.TruckDelay));if(host.State.Freight==null)ui.Button(col,L.Text("market.buyTruck"),()=>host.Submit(new GameCommand{Kind=CommandKind.OrderTruck,Quantity=1}));
            ui.Help(col,L.Text("market.description")+"\n\n"+L.Text("market.noCancel"));ui.Button(col,L.Text("market.orders"),()=>Show("orders"));
        }
        private void Hire()
        {
            if(host.State.Town!=null){TownHire();return;}
            var col=Panel(L.Text("nav.hire"));ui.Icon(col,UiIcon.Worker,40,UiTheme.Accent);var s=host.State;
            long beds=s.Buildings.Where(x=>x.Stage==Stage.Ready && (x.Kind==BuildingKind.Camp||x.Kind==BuildingKind.Bunkhouse)).Sum(x=>host.Config.Definition(x.Kind).Beds);
            long population=s.Workers.Count+s.Orders.Where(x=>x.Kind==OrderKind.Hire && x.Status<OrderStatus.Boarding).Sum(x=>x.Quantity);
            ui.Label(col,L.Text("hire.capacity",population,20,beds-population));
            long quantity=1;var quote=ui.Label(col,"");Action update=()=>quote.text=L.Text("hire.quote",quantity,L.Money(quantity*host.Config.AgencyFee),L.Money(quantity*host.Config.HireShipping),L.Money(quantity*(host.Config.AgencyFee+host.Config.HireShipping)),host.Config.AgencyDelay);
            var input=ui.Input(col,"1",L.Text("market.quantity"),2);input.onValueChanged.AddListener(value=>{quantity=long.TryParse(value,out long parsed)?parsed:0;update();});update();
            ui.Button(col,L.Text("hire.recruit"),()=>host.Submit(new GameCommand{Kind=CommandKind.Recruit,Quantity=quantity}),true,true);ui.Help(col,L.Text("hire.description")+"\n\n"+L.Text("hire.mood")+"\n\n"+L.Text("market.noCancel"));ui.Button(col,L.Text("market.orders"),()=>Show("orders"));
        }
        private readonly Dictionary<long,TMPro.TMP_Text> orderCards=new Dictionary<long,TMPro.TMP_Text>();
        private void Orders(){var col=Panel(L.Text("market.orders"));orderCards.Clear();if(host.State.Orders.Count==0){ui.Icon(col,UiIcon.Empty,40,UiTheme.Muted);ui.Label(col,L.Text("ui.noOrders"));}foreach(var order in host.State.Orders.OrderByDescending(x=>x.Id)){var card=ui.Card(col);var row=ui.Row(card);ui.Icon(row,order.Kind==OrderKind.Truck?UiIcon.Truck:order.Kind==OrderKind.Hire?UiIcon.Worker:UiIcon.Market,32,UiTheme.Accent);orderCards[order.Id]=ui.Label(row,"",15);orderCards[order.Id].GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth=1;foreach(var goods in order.Goods){var cargo=ui.Row(card);ui.Icon(cargo,IconLibrary.ForKey("resource."+goods.Resource),24);ui.Label(cargo,L.Text("resource."+goods.Resource)+" "+goods.Quantity,15);}}UpdateOrderCards();}
        private void UpdateOrderCards(){if(page!="orders"||host.State==null)return;foreach(var order in host.State.Orders)if(orderCards.TryGetValue(order.Id,out var label)&&label!=null)label.text=L.Text("orders.row",order.Id,L.Text("orderKind."+order.Kind),order.Quantity,order.DueTick,L.Text("orderStatus."+order.Status));}
        private string OrderText()
        {
            if(host.State==null)return "";if(host.State.Orders.Count==0)return L.Text("ui.noOrders");return string.Join("\n\n",host.State.Orders.OrderByDescending(x=>x.Id).Select(x=>L.Text("orders.row",x.Id,L.Text("orderKind."+x.Kind),x.Quantity,x.DueTick,L.Text("orderStatus."+x.Status))));
        }
    }
}
