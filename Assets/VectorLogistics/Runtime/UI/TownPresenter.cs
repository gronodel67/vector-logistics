using System;
using System.Linq;
using TMPro;
using UnityEngine;
using VectorLogistics.Core;

namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
        private TMP_Text townSummary;
        private Action refreshTownQuote;
        private Action refreshTownInspector;
        private readonly TMP_Text[] townWorkerLabels=new TMP_Text[12];
        private readonly long[] townWorkerIds=new long[12];
        private int townWorkerPage;
        private long townSettlementHouse;
        private readonly System.Collections.Generic.List<Action> townHousingUpdates=new System.Collections.Generic.List<Action>();
        private string townHousingStructure="",townHireHouses="";
        private string TownHouseStructure()=>string.Join(",",host.State.Buildings.Where(b=>b.Stage==Stage.Ready&&TownRules.IsHousing(b.Kind)).Select(b=>b.Id))+":"+string.Join(",",host.State.Town.Recruitment.Where(o=>o.Seats.Any(b=>b.Status==SeatStatus.Waiting||b.Status==SeatStatus.Candidate)).Select(o=>o.Id))+":"+string.Join(",",host.State.Town.Passengers.Where(g=>!g.Outgoing&&g.WorkerIds.Count==0&&TownRules.Active(g)).Select(g=>g.Id));
        private string TownHireHouses()=>string.Join(",",host.State.Buildings.Where(b=>b.Stage==Stage.Ready&&b.Kind==BuildingKind.Residence).Select(b=>b.Id));
        private void TownLinksControl(Transform col)
        {
            host.World.SelectTownLinks(host.Selection);
            UnityEngine.UI.Button toggle=null;toggle=ui.Button(col,L.Text(host.World.TownLinksEnabled?"town.linksOn":"town.linksOff"),()=>{host.World.SetTownLinks(!host.World.TownLinksEnabled,host.Selection);toggle.GetComponentInChildren<TMP_Text>().text=L.Text(host.World.TownLinksEnabled?"town.linksOn":"town.linksOff");},icon:UiIcon.Route);
            ui.Help(col,L.Text("town.linksHelp"));
        }
        private void TownJump(Transform row,string key,long id)
        {ui.Button(row,L.Text(key),()=>{host.Selection=id;host.Center(id);Show("inspector");},id!=0,icon:UiIcon.Center);}
        private void TownHire()
        {
            var col=Panel(L.Text("town.title"));var s=host.State;var cfg=host.Config;
            townHireHouses=TownHireHouses();
            townSummary=ui.Label(col,"",15);
            Profession profession=Profession.Industrial;long quantity=1,wage=s.Town.WageOffers[(int)profession];
            TMP_InputField wageInput=null;UnityEngine.UI.Button hire=null;Action refreshQuote=()=>{};
            ui.Dropdown(col,Enum.GetValues(typeof(Profession)).Cast<Profession>().Select(p=>L.Text("profession."+p)).ToArray(),1,i=>{profession=(Profession)i;if(wageInput!=null)wageInput.text=(host.State.Town.WageOffers[i]/100m).ToString(System.Globalization.CultureInfo.InvariantCulture);refreshQuote();});
            var amount=ui.Input(col,"1",L.Text("market.quantity"),3);amount.onValueChanged.AddListener(v=>quantity=long.TryParse(v,out long n)?n:0);
            ui.Label(col,L.Text("town.wageCaption"),13,UiTheme.Muted);
            wageInput=ui.Input(col,(wage/100m).ToString(System.Globalization.CultureInfo.InvariantCulture),L.Text("town.wage"),8);
            wageInput.onValueChanged.AddListener(v=>{wage=decimal.TryParse(v.Replace(',','.'),System.Globalization.NumberStyles.AllowDecimalPoint,System.Globalization.CultureInfo.InvariantCulture,out decimal n)&&n>0&&n<=10000?(long)(n*100):0;});
            var quote=ui.Label(col,"",14);
            void Quote(){if(quote==null)return;var command=new GameCommand{Kind=CommandKind.Town,Quantity=quantity,Town=new TownCommand{Kind=TownCommandKind.RecruitWorkers,Profession=profession,Wage=wage}};var reason=host.Simulation.PreviewRecruitment(command,out _,out _);quote.text=L.Text(reason==Reason.None?"town.available":"reason."+reason)+"\n"+L.Text("town.quote",L.Money(quantity*(cfg.AgencyFee+cfg.HireShipping)),L.Wage(cfg.Town.MarketWages[(int)profession]),host.Simulation.RecruitmentInterval(profession,wage)*cfg.TickMilliseconds/1000m,cfg.AgencyDelay*cfg.TickMilliseconds/1000m);if(hire!=null)hire.interactable=reason==Reason.None&&host.State.Outcome==Core.Outcome.Running;}
            refreshQuote=Quote;refreshTownQuote=Quote;
            amount.onValueChanged.AddListener(_=>Quote());wageInput.onValueChanged.AddListener(_=>Quote());Quote();
            hire=ui.Button(col,L.Text("hire.recruit"),()=>host.Submit(new GameCommand{Kind=CommandKind.Town,Quantity=quantity,Town=new TownCommand{Kind=TownCommandKind.RecruitWorkers,Profession=profession,Wage=wage}}),true,true,UiIcon.Hire);Quote();
            ui.Button(col,L.Text("town.offer"),()=>host.Submit(new GameCommand{Kind=CommandKind.Town,Town=new TownCommand{Kind=TownCommandKind.SetWageOffer,Profession=profession,Wage=wage}}));
            ui.Button(col,L.Text("town.pay"),()=>host.Submit(new GameCommand{Kind=CommandKind.Town,Town=new TownCommand{Kind=TownCommandKind.SetEmploymentWage,Profession=profession,Wage=wage}}));
            ui.Help(col,L.Text("town.shiftHelp"));
            var houses=s.Buildings.Where(b=>b.Kind==BuildingKind.Residence&&b.Stage==Stage.Ready).OrderBy(b=>b.Id).ToArray();
            if(houses.Length>0)
            {
                townSettlementHouse=houses[0].Id;
                ui.Dropdown(col,houses.Select(h=>L.Text("town.houseChoice",h.Id)).ToArray(),0,i=>townSettlementHouse=houses[i].Id);
                ui.Button(col,L.Text("town.family"),()=>host.Submit(new GameCommand{Kind=CommandKind.Town,EntityId=townSettlementHouse,Quantity=4,Town=new TownCommand{Kind=TownCommandKind.OrderHouseholdArrival}}));
            }
            for(int i=0;i<townWorkerLabels.Length;i++)
            {
                int index=i;var card=ui.Card(col,8);townWorkerLabels[i]=ui.Label(card,"",14);
                var row=ui.Row(card);ui.IconButton(row,UiIcon.Center,L.Text("action.center"),()=>{if(townWorkerIds[index]!=0){host.Selection=townWorkerIds[index];host.Center(host.Selection);Show("inspector");}});
                ui.Button(row,L.Text("town.settle"),()=>{if(townWorkerIds[index]!=0)host.Submit(new GameCommand{Kind=CommandKind.Town,EntityId=townWorkerIds[index],HousingIds={townSettlementHouse},Town=new TownCommand{Kind=TownCommandKind.RequestSettlement}});},houses.Length>0,icon:UiIcon.Bunkhouse);
                ui.IconButton(row,UiIcon.Undo,L.Text("town.cancelMove"),()=>{if(townWorkerIds[index]!=0)host.Submit(new GameCommand{Kind=CommandKind.Town,EntityId=townWorkerIds[index],Town=new TownCommand{Kind=TownCommandKind.CancelSettlement}});});
            }
            var pages=ui.Row(col);ui.IconButton(pages,UiIcon.Up,L.Text("town.previous"),()=>{townWorkerPage=Math.Max(0,townWorkerPage-1);RefreshTown();});ui.IconButton(pages,UiIcon.Down,L.Text("town.next"),()=>{townWorkerPage++;RefreshTown();});
            ui.Button(col,L.Text("town.housing"),()=>Show("town"));ui.Button(col,L.Text("market.orders"),()=>Show("orders"));RefreshTown();
        }
        private void RefreshTown()
        {
            if(page=="inspector"&&host.State?.Town!=null)refreshTownInspector?.Invoke();
            if(page=="town"&&host.State?.Town!=null){if(townHousingStructure!=TownHouseStructure())TownHousing();foreach(var update in townHousingUpdates)update();}
            if(page!="hire"||host.State?.Town==null||townSummary==null)return;var s=host.State;var c=host.Config;
            if(townHireHouses!=TownHireHouses()){TownHire();return;}
            refreshTownQuote?.Invoke();
            long beds=s.Buildings.Where(b=>b.Stage==Stage.Ready&&TownRules.IsHousing(b.Kind)).Sum(b=>c.Definition(b.Kind).Beds);
            townSummary.text=L.Text("town.summary",TownPopulation.Permanent(s),c.Town.TargetResidents,s.Workers.Count(w=>w.Employed),TownPopulation.Total(s),beds,TownPopulation.Incoming(s));
            foreach(Profession profession in Enum.GetValues(typeof(Profession)))
            {
                var people=s.Workers.Where(w=>w.Profession==profession).ToArray();int coming=people.Count(w=>s.Town.People.Single(p=>p.WorkerId==w.Id).Employment==Employment.AwaitingHousing)+s.Town.Recruitment.Where(o=>o.Profession==profession).Sum(o=>o.Seats.Count(b=>b.WorkerId==0&&b.Status!=SeatStatus.Cancelled));
                int vacancies=s.Buildings.Where(b=>b.Stage!=Stage.Cancelled).Where(b=>b.Stage<Stage.Ready?profession==Profession.Universal:profession==Profession.Industrial?IndustryRules.IsProduction(b.Kind):profession==Profession.Service&&TownRules.ServiceIndex(b.Kind)>=0).Sum(b=>Math.Max(0,(s.Town.Workplaces.FirstOrDefault(p=>p.BuildingId==b.Id)?.Limit??(b.Stage<Stage.Ready?4:b.Kind==BuildingKind.Clinic?1:2))-(profession==Profession.Universal?s.Workers.Count(w=>w.TargetId==b.Id):s.Town.People.Count(p=>p.WorkplaceId==b.Id))));
                townSummary.text+="\n"+L.Text("town.professionSummary",L.Text("profession."+profession),people.Count(w=>w.Employed),coming,people.Count(w=>s.Town.People.Single(p=>p.WorkerId==w.Id).Employment==Employment.Leaving),vacancies,L.Wage(s.Town.WageOffers[(int)profession]),L.Wage(c.Town.MarketWages[(int)profession]));
            }
            townWorkerPage=Math.Min(townWorkerPage,Math.Max(0,(s.Workers.Count-1)/townWorkerLabels.Length));
            var workers=s.Workers.OrderBy(w=>w.Id).Skip(townWorkerPage*townWorkerLabels.Length).Take(townWorkerLabels.Length).ToArray();
            for(int i=0;i<townWorkerLabels.Length;i++)
            {
                var label=townWorkerLabels[i];if(label==null)continue;label.transform.parent.gameObject.SetActive(i<workers.Length);townWorkerIds[i]=i<workers.Length?workers[i].Id:0;if(i>=workers.Length)continue;
                var w=workers[i];var p=s.Town.People.Single(x=>x.WorkerId==w.Id);
                label.text=L.Text("town.worker",w.Id,L.Text("profession."+w.Profession),L.Text("employment."+p.Employment),L.Wage(w.Wage),w.Mood,L.Text("task."+w.Task),p.SettlementDays,c.Town.SettlementDays);
            }
        }
        private void TownHousing()
        {
            var col=Panel(L.Text("town.housing"));var s=host.State;
            TownLinksControl(col);
            townHousingUpdates.Clear();townHousingStructure=TownHouseStructure();
            foreach(var h in s.Buildings.Where(b=>b.Stage==Stage.Ready&&TownRules.IsHousing(b.Kind)).OrderBy(b=>b.Id))
            {
                var card=ui.Card(col);var record=s.Town.Houses.FirstOrDefault(x=>x.HouseId==h.Id);
                var info=ui.Label(card,"",15);var coverage=record==null?null:ui.Label(card,"",14);
                void UpdateHouse(){var state=host.State;var house=state.Town.Houses.FirstOrDefault(x=>x.HouseId==h.Id);long occupied=state.Workers.Count(w=>w.HousingId==h.Id&&state.Town.People.Single(p=>p.WorkerId==w.Id).PlacedTick>0)+(house?.ResidentSlots.Count??0);info.text=L.Text("town.house",h.Id,L.Text("building."+h.Kind),occupied,TownPopulation.Reserved(state,h.Id),host.Config.Definition(h.Kind).Beds);if(coverage!=null&&house!=null)coverage.text=L.Text("town.coverage",house.Coverage[0]/10,house.Coverage[1]/10,house.Coverage[2]/10);}
                townHousingUpdates.Add(UpdateHouse);UpdateHouse();
                long id=h.Id;ui.Button(card,L.Text("action.center"),()=>{host.Selection=id;host.Center(id);Show("inspector");});
            }
            foreach(var o in s.Town.Recruitment.Where(o=>o.Seats.Any(b=>b.Status==SeatStatus.Waiting||b.Status==SeatStatus.Candidate)).OrderBy(o=>o.Id))
            {
                var card=ui.Card(col);ui.Label(card,L.Text("town.recruitOrder",o.Id,L.Text("profession."+o.Profession),o.Seats.Count(b=>b.Status!=SeatStatus.Cancelled&&b.Status!=SeatStatus.Placed),o.Seats.Max(b=>b.CandidateTick)),14);
                long id=o.Id;int rev=o.Revision;ui.Button(card,L.Text("action.cancel"),()=>{host.Submit(new GameCommand{Kind=CommandKind.Town,EntityId=id,ExpectedRevision=rev,Town=new TownCommand{Kind=TownCommandKind.CancelRecruitment}});ReloadPage();});
            }
            foreach(var g in s.Town.Passengers.Where(g=>!g.Outgoing&&g.WorkerIds.Count==0&&TownRules.Active(g)).OrderBy(g=>g.Id))
            {
                var card=ui.Card(col);var label=ui.Label(card,"",14);long id=g.Id;
                var cancel=ui.Button(card,L.Text("action.cancel"),()=>host.Submit(new GameCommand{Kind=CommandKind.Town,EntityId=id,Town=new TownCommand{Kind=TownCommandKind.CancelHouseholdArrival}}),g.Stage==PassengerStage.Waiting);
                void UpdateGroup(){var group=host.State.Town.Passengers.Single(x=>x.Id==id);label.text=L.Text("town.familyOrder",group.Id,group.HouseId,group.Slots.Count,L.Text("passenger."+group.Stage));cancel.interactable=group.Stage==PassengerStage.Waiting;}townHousingUpdates.Add(UpdateGroup);UpdateGroup();
            }
            ui.Button(col,L.Text("town.title"),()=>Show("hire"));
        }
        private void TownInspector(Transform col,Building building)
        {
            refreshTownInspector=null;
            if(host.State.Town==null)return;var s=host.State;TownLinksControl(col);
            var worker=s.Workers.FirstOrDefault(w=>w.Id==host.Selection);
            if(worker!=null){var row=ui.Row(col);TownJump(row,"town.home",worker.HousingId);var person=s.Town.People.Single(p=>p.WorkerId==worker.Id);TownJump(row,"town.work",person.WorkplaceId!=0?person.WorkplaceId:worker.TargetId);}
            if(building==null)return;
            if(building.Stage<Stage.Ready||IndustryRules.IsProduction(building.Kind)||TownRules.ServiceIndex(building.Kind)>=0)
            {
                var policy=s.Town.Workplaces.FirstOrDefault(p=>p.BuildingId==building.Id);int priority=policy?.Priority??1,limit=policy?.Limit??(building.Stage<Stage.Ready?4:2),revision=policy?.Revision??0;
                ui.Dropdown(col,new[]{L.Text("town.high"),L.Text("town.normal"),L.Text("town.low")},priority,i=>priority=i);
                int maximum=building.Stage<Stage.Ready?4:building.Kind==BuildingKind.Clinic?1:2;limit=Math.Min(limit,maximum);ui.Dropdown(col,Enumerable.Range(0,maximum+1).Select(i=>L.Text("town.slots",i)).ToArray(),limit,i=>limit=i);
                ui.Button(col,L.Text("action.apply"),()=>host.Submit(new GameCommand{Kind=CommandKind.Town,EntityId=building.Id,ExpectedRevision=host.State.Town.Workplaces.FirstOrDefault(p=>p.BuildingId==building.Id)?.Revision??0,Town=new TownCommand{Kind=TownCommandKind.SetWorkplacePolicy,Priority=priority,Limit=limit}}));
                if(TownRules.ServiceIndex(building.Kind)>=0)
                {bool enabled=policy?.Enabled??true;var toggle=ui.Button(col,L.Text(enabled?"town.disable":"town.enable"),()=>host.Submit(new GameCommand{Kind=CommandKind.Town,EntityId=building.Id,Enabled=!(host.State.Town.Workplaces.FirstOrDefault(p=>p.BuildingId==building.Id)?.Enabled??true),Town=new TownCommand{Kind=TownCommandKind.SetServiceEnabled}}));refreshTownInspector=()=>toggle.GetComponentInChildren<TMP_Text>().text=L.Text((host.State.Town.Workplaces.FirstOrDefault(p=>p.BuildingId==building.Id)?.Enabled??true)?"town.disable":"town.enable");}
            }
            if(TownRules.ServiceIndex(building.Kind)>=0)
            {
                var route=s.Freight.Routes.Where(r=>r.Stops.Any(stop=>stop.BuildingId==building.Id&&stop.Operations.Any(o=>o.Kind==OperationKind.Unload))).OrderBy(r=>r.Id).FirstOrDefault();
                ui.Button(col,L.Text("town.supplies"),()=>{if(route==null)Show("route");else{freightDraft=CanonicalStateWriter.Clone(route);Show("freightEdit");}},icon:UiIcon.Truck);
            }
            ui.Button(col,L.Text("town.housing"),()=>Show("town"));
        }
        private string TownInspection(Building b,Worker w)
        {
            var s=host.State;if(s.Town==null)return "";
            if(w!=null){var p=s.Town.People.Single(x=>x.WorkerId==w.Id);return L.Text("town.mood",L.Text("profession."+w.Profession),p.WageEffect,p.DebtEffect,p.HousingEffect,p.FoodEffect,p.GoodsEffect,p.MedicalEffect,p.LowDays,host.Config.Town.DepartureDays);}
            if(b==null)return "";var policy=s.Town.Workplaces.FirstOrDefault(p=>p.BuildingId==b.Id);string labor="";
            if(b.Stage<Stage.Ready||IndustryRules.IsProduction(b.Kind)||TownRules.ServiceIndex(b.Kind)>=0)
            {
                var profession=b.Stage<Stage.Ready?Profession.Universal:TownRules.ServiceIndex(b.Kind)>=0?Profession.Service:Profession.Industrial;
                int assigned=b.Stage<Stage.Ready?s.Workers.Count(x=>x.TargetId==b.Id):s.Town.People.Count(p=>p.WorkplaceId==b.Id);
                int arrived=s.Workers.Count(x=>x.Employed&&x.TargetId==b.Id&&x.Motion.Path.Count==0&&x.Motion.Cell.Equals(b.Access)&&(x.Task==WorkerTask.Build||x.Task==WorkerTask.Produce||x.Task==WorkerTask.Service));
                bool window=(s.Tick-1)%host.Config.DayTicks<host.Config.Town.WorkWindowTicks;int working=window&&Simulation.Blocker(s,b,host.Config)==Reason.None?arrived:0;
                labor=L.Text("town.workforce",L.Text("profession."+profession),assigned,arrived,working,policy?.Limit??0,(s.Tick-1)%host.Config.DayTicks,host.Config.DayTicks)+"\n";
            }
            if(TownRules.ServiceIndex(b.Kind)>=0&&policy!=null)return labor+L.Text("town.service",policy.PowerMilli/1000,policy.Served,policy.Demand,policy.Consumed);
            var h=s.Town.Houses.FirstOrDefault(x=>x.HouseId==b.Id);if(h==null)return labor;
            var residents=s.Workers.Where(person=>person.HousingId==b.Id&&s.Town.People.Single(p=>p.WorkerId==person.Id).PlacedTick>0).ToArray();long occupied=residents.Length+h.ResidentSlots.Count;int reserved=TownPopulation.Reserved(s,b.Id);
            string housing=L.Text("town.houseDetails",occupied,reserved,Math.Max(0,host.Config.Definition(b.Kind).Beds-occupied-reserved));
            if(occupied==0)return labor+housing+"\n"+L.Text("reason.NoResidents");
            return labor+housing+"\n"+L.Text("town.coverage",h.Coverage[0]/10,h.Coverage[1]/10,h.Coverage[2]/10)+"\n"+
                L.Text("town.houseMood",residents.Select(person=>person.Mood).DefaultIfEmpty().Min(),residents.Length==0?0:residents.Sum(person=>person.Mood)/residents.Length,residents.Select(person=>s.Town.People.Single(p=>p.WorkerId==person.Id).LowDays).DefaultIfEmpty().Max());
        }
    }
}
