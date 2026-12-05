using System;
using System.Linq;
namespace VectorLogistics.Core
{
    public sealed partial class Simulation
    {
        private LedgerEntry Debit(long amount,int kind,long source)
        {
            long before=s.Cash;s.Cash=checked(s.Cash-amount);var entry=new LedgerEntry {Id=Id(),Tick=s.Tick,Delta=-amount,Kind=kind,SourceId=source,Before=before,After=s.Cash};s.Ledger.Add(entry);return entry;
        }
        private LedgerEntry Credit(long amount,int kind,long source)
        {
            long before=s.Cash;s.Cash=checked(s.Cash+amount);
            var entry=new LedgerEntry {Id=Id(),Tick=s.Tick,Delta=amount,Kind=kind,SourceId=source,Before=before,After=s.Cash};s.Ledger.Add(entry);
            long available=amount;
            foreach(var debt in s.Obligations.Where(x=>x.Unpaid>0).OrderBy(x=>x.DueTick).ThenBy(x=>x.Kind).ThenBy(x=>x.EntityId).ThenBy(x=>x.Id))
            {long paid=Math.Min(debt.Unpaid,available);debt.Unpaid-=paid;debt.Paid+=paid;available-=paid;if(available==0)break;}
            return entry;
        }
        private void Oblige(long entity,long amount,int kind)
        {
            long paid=Math.Min(amount,Math.Max(0,s.Cash));long id=Id();
            s.Obligations.Add(new Obligation {Id=id,DueTick=s.Tick,EntityId=entity,Amount=amount,Paid=paid,Unpaid=amount-paid,Kind=kind});
            Debit(amount,kind==0?5:6,id);
        }
        private void AccrueDaily()
        {
            if(s.LastAccrualDay>=s.Tick/config.DayTicks)return;
            foreach(var worker in s.Workers.Where(x=>x.Employed).OrderBy(x=>x.Id))
            {
                Oblige(worker.Id,worker.Wage,0);
                worker.Mood=s.Obligations.Any(x=>x.EntityId==worker.Id && x.Unpaid>0)?Math.Max(0,worker.Mood-5):Math.Min(75,worker.Mood+2);
            }
            foreach(var b in s.Buildings.Where(x=>x.Stage==Stage.Ready && x.Kind<=BuildingKind.Steelworks).OrderBy(x=>x.Id))Oblige(b.Id,config.Definition(b.Kind).Maintenance,1);
            foreach(var v in s.Vehicles.Where(x=>x.Kind!=VehicleKind.Bus).OrderBy(x=>x.Id))Oblige(v.Id,v.Kind==VehicleKind.Truck?200:100,1);
            s.LastAccrualDay=s.Tick/config.DayTicks;
        }
        public static (Outcome Outcome, bool Victory, bool Debt, bool Deadline) ContractResult(GameConfig config,GameState state)
        {
            bool victory=state.Tick<=config.DeadlineTicks && checked(state.Cash-state.Advance)>=config.TargetProfit &&
                state.Delivered>=IndustryRules.DeliveryTarget(config,state) &&
                (state.Town==null||TownPopulation.Permanent(state)>=config.Town.TargetResidents);
            bool debt=state.NegativeTicks>=config.InsolvencyTicks, deadline=state.Tick>=config.DeadlineTicks;
            return (victory?Outcome.Won:debt?Outcome.LostInsolvency:deadline?Outcome.LostDeadline:Outcome.Running,
                victory,debt,deadline);
        }

        private void CheckOutcome()
        {
            var result=ContractResult(config,s);
            if(result.Outcome==Outcome.Running)return;
            s.Outcome=result.Outcome;s.TerminalTick=s.Tick;
            s.TerminalVictoryPredicate=result.Victory;s.TerminalDebtPredicate=result.Debt;s.TerminalDeadlinePredicate=result.Deadline;
            Event(result.Victory?"ContractWon":"ContractLost",0);
        }
    }
}
