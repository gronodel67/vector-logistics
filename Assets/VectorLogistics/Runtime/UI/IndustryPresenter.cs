using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VectorLogistics.Core;

namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
        private Action marketQuoteRefresh, marketSalesRefresh, surveyRefresh;
        private Button surveyToast;
        private long surveyNotice;

        private static string DeliveryKey(GameState state) =>
            state.Industry == null ? "ui.ownSteel" : "resource." + state.Industry.Product;

        internal void NotifySurvey(long deposit)
        {
            surveyNotice=deposit;
            Toast(L.Text("industry.surveyComplete"));
        }

        private void OpenSurveyNotice()
        {
            OpenDeposit(surveyNotice);
            surveyToast.gameObject.SetActive(false);
        }

        private void OpenDeposit(long id)
        {
            var deposit=host.State?.Industry?.Deposits.FirstOrDefault(d=>d.Id==id&&d.Revealed);
            if(deposit==null)return;
            host.Selection=id;
            host.Center(id);
            Show("inspector");
        }

        internal void FocusSector(long id)
        {
            if(host.State.Industry.Sectors.Any(s=>s.Id==id && s.Pads.Length>0))
                host.CameraController.Center(host.World.Position(IndustryWorld.Center(id)));
        }

        private void SurveyPanel()
        {
            var panel=Panel(L.Text("nav.survey"));
            foreach (var sector in host.State.Industry.Sectors.Where(s=>s.Pads.Length>0))
            {
                long id=sector.Id;
                var card=ui.Card(panel);
                var title=ui.Row(card);
                ui.Label(title,L.Text("industry.sector",id),18).GetComponent<LayoutElement>().flexibleWidth=1;
                ui.IconButton(title,UiIcon.Center,L.Text("action.center"),()=>FocusSector(id));
                var progress=ui.Label(card,"",15);
                var action=ui.Button(card,L.Text("industry.surveyOrder"),()=>{
                    var opened=host.State.Industry.Deposits.FirstOrDefault(d=>d.Revealed&&d.SectorId==id);
                    if(opened!=null){OpenDeposit(opened.Id);return;}
                    host.Submit(new GameCommand { Kind=CommandKind.Industry,
                        Industry=new IndustryCommand {Action=IndustryAction.Survey,SectorId=id} });
                },icon:UiIcon.Center);
                var caption=action.GetComponentInChildren<TMP_Text>();
                surveyRefresh+=()=>{
                    var state=host.State;
                    var rules=host.Config.Industry;
                    var opened=state.Industry.Deposits.FirstOrDefault(d=>d.Revealed&&d.SectorId==id);
                    var order=state.Industry.Surveys.FirstOrDefault(o=>o.SectorId==id && !o.Completed);
                    var reason=Simulation.SurveyStatus(state,host.Config,id);
                    caption.text=L.Text(opened==null?"industry.surveyOrder":"industry.showDeposit");
                    action.interactable=opened!=null||reason==Reason.None;
                    progress.text=opened!=null?L.Text("industry.revealed",L.Text("resource."+opened.Resource),opened.Remaining):
                        order!=null?L.Text("industry.surveyRemaining",Math.Max(0,order.FinishTick-state.Tick)):
                        L.Text("industry.surveyCost",L.Money(rules.SurveyCost),rules.SurveyTicks)+
                            (reason==Reason.None?"":"\n"+L.Text("reason."+reason));
                };
            }
            surveyRefresh?.Invoke();
        }

        private bool InspectDeposit()
        {
            var deposit=host.State?.Industry?.Deposits.FirstOrDefault(d=>d.Id==host.Selection&&d.Revealed);
            if(deposit==null)return false;
            var recipe=host.Config.Industry.Recipes.Single(r=>r.Output==deposit.Resource);
            var col=Panel(L.Text("resource."+deposit.Resource));
            ui.Label(col,L.Text("inspector.deposit",deposit.Origin.X,deposit.Origin.Y,deposit.Remaining),18);
            ui.Label(col,L.Text("building."+recipe.Building.Kind));
            ui.Label(col,L.Text("build.cost",L.Money(recipe.Building.Fee),recipe.Building.Boards,recipe.Building.Steel,recipe.Building.Work));
            var reason=host.Simulation.PreviewBuilding(recipe.Building.Kind,deposit.Origin,0,deposit.Access);
            if(reason!=Reason.None)ui.Label(col,L.Text("reason."+reason));
            ui.Button(col,L.Text("industry.buildExtractor"),()=>{
                host.Center(deposit.Id);
                host.SetBuildTool(recipe.Building.Kind);
                Close();
            },reason==Reason.None,true,UiIcon.Build);
            ui.Button(col,L.Text("nav.survey"),()=>Show("survey"),icon:UiIcon.Center);
            return true;
        }

        private void AppendIndustryInfo(StringBuilder text, Building building)
        {
            if(host.State.Industry==null)return;
            var recipe=IndustryRules.Recipe(host.Config,building.Kind);
            if(recipe==null)return;
            string inputs=string.Join(" + ",recipe.Inputs.Select(i=>L.Text("industry.units",i.Quantity,L.Text("resource."+i.Resource))));
            string output=L.Text("industry.units",recipe.Quantity,L.Text("resource."+recipe.Output));
            text.AppendLine(L.Text("industry.recipeLine",inputs.Length==0?output:inputs+" → "+output,recipe.Labor,recipe.Jobs));
            if(recipe.Inputs.Length==0)
            {
                var deposit=IndustryWorld.Deposit(host.State,host.Config,building.Kind,building.Origin,building.Access,building.Rotation);
                if(deposit!=null)text.AppendLine(L.Text("industry.revealed",L.Text("resource."+deposit.Resource),deposit.Remaining));
            }
            foreach(var route in host.State.Freight.Routes.Where(r=>r.Stops.Any(s=>s.BuildingId==building.Id)).OrderBy(r=>r.Id))
                text.AppendLine(L.Text("industry.linkedRoute",route.Name));
        }

        internal void RefreshIndustryQuote()=>marketQuoteRefresh?.Invoke();
        private void RefreshIndustryPanels()
        {
            marketSalesRefresh?.Invoke();
            surveyRefresh?.Invoke();
        }

        private void IndustryMarketPanel(Transform col)
        {
            var import=ui.Card(col);
            ui.Label(import,L.Text("industry.import"),20);
            var importable=Enum.GetValues(typeof(Resource)).Cast<Resource>().Where(IndustryRules.ImportAllowed).ToArray();
            Resource resource=importable[0];
            long quantity=10;
            MarketQuote confirmed=default;
            var price=ui.Label(import,"",15);
            var order=ui.Button(import,L.Text("market.order"),()=>{
                host.Submit(new GameCommand { Kind=CommandKind.OrderGoods,
                    Goods={new GoodsLine { Resource=resource, Quantity=quantity }},
                    Industry=new IndustryCommand { Action=IndustryAction.OrderGoods, MaximumCost=confirmed.Total } });
            },icon:UiIcon.Market);
            marketQuoteRefresh=()=>{
                order.interactable=quantity>0;
                confirmed=IndustryMarket.QuoteOrder(host.Config,host.State,new[]{new GoodsLine { Resource=resource, Quantity=quantity }});
                price.text=L.Text("market.quote",L.Wage(IndustryMarket.ImportUnitPrice(host.Config,host.State,resource)),quantity,
                    L.Wage(confirmed.Goods),L.Wage(confirmed.Shipping),L.Wage(confirmed.Total),host.Config.GoodsDelay,L.Money(host.State.Cash));
            };
            ui.Dropdown(import,importable.Select(r=>L.Text("resource."+r)).ToArray(),0,i=>{resource=importable[i];RefreshIndustryQuote();});
            var importQuantity=ui.Input(import,"10",L.Text("market.quantity"),4);
            importQuantity.onValueChanged.AddListener(v=>{quantity=ParseMarketQuantity(v);RefreshIndustryQuote();});
            order.transform.SetAsLastSibling();
            price.transform.SetSiblingIndex(order.transform.GetSiblingIndex()-1);
            RefreshIndustryQuote();

            var export=ui.Card(col);
            ui.Label(export,L.Text("industry.export"),20);
            var products=Enum.GetValues(typeof(Resource)).Cast<Resource>().Where(r=>host.Config.Industry.SaleBase[(int)r]>0).ToArray();
            Resource selected=host.State.Industry.Product;
            long units=10;
            ui.Dropdown(export,products.Select(r=>L.Text("resource."+r)).ToArray(),Array.IndexOf(products,selected),
                i=>{selected=products[i];marketSalesRefresh?.Invoke();});
            var exportQuantity=ui.Input(export,"10",L.Text("market.quantity"),4);
            exportQuantity.onValueChanged.AddListener(v=>{units=ParseMarketQuantity(v);marketSalesRefresh?.Invoke();});
            var quote=ui.Label(export,"",15);
            var previous=ui.Label(export,"",14,UiTheme.Muted);
            long gate=host.State.Buildings.Single(b=>b.Kind==BuildingKind.Gate).InventoryId;
            long lotId=0, sellUnits=0;
            var sell=ui.Button(export,L.Text("industry.sell"),()=>host.Submit(new GameCommand {
                Kind=CommandKind.SellAtGate,EntityId=lotId,Quantity=sellUnits
            }),icon:UiIcon.Unload);
            marketSalesRefresh=()=>{
                var state=host.State;
                var rules=host.Config.Industry;
                var current=IndustryMarket.QuoteSale(host.Config,state,selected,units);
                var pressure=state.Industry.Pressure[(int)selected];
                long recovery=Math.Max(0,(pressure.Tick/rules.RecoveryTicks+pressure.Value)*rules.RecoveryTicks-state.Tick);
                var stock=state.Lots.Where(l=>l.InventoryId==gate&&l.Resource==selected&&Simulation.CanSell(host.Config,state,l))
                    .Select(l=>new{ Lot=l, Quantity=l.Quantity-state.Reservations.Where(r=>r.LotId==l.Id).Sum(r=>r.Quantity) })
                    .Where(l=>l.Quantity>0).OrderBy(l=>l.Lot.Id).ToArray();
                var first=stock.FirstOrDefault();
                lotId=first?.Lot.Id??0;
                sellUnits=Math.Min(units,first?.Quantity??0);
                sell.interactable=sellUnits>0;
                quote.text=L.Text("industry.saleQuote",L.Wage(current.FirstPrice),units,L.Wage(current.Amount),recovery,stock.Sum(l=>l.Quantity));
                sell.GetComponentInChildren<TMP_Text>().text=L.Text("industry.sellUnits",sellUnits);
                var last=state.Industry.Sales.LastOrDefault(s=>s.Resource==selected);
                previous.text=last==null?"":L.Text("industry.lastSale",last.Quantity,L.Wage(last.Amount),last.Delivered);
            };
            marketSalesRefresh();
            FreightPurchase(col,FreightClass.Truck);
            FreightPurchase(col,FreightClass.DumpTruck);
            ui.Button(col,L.Text("market.orders"),()=>Show("orders"),icon:UiIcon.Market);
        }

        private static long ParseMarketQuantity(string value)=>long.TryParse(value,out long n)&&n>=1&&n<=4096?n:0;
    }
}
