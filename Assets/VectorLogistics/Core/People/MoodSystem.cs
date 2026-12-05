using System;
using System.Linq;

namespace VectorLogistics.Core
{
    public sealed partial class Simulation
    {
        private void EvaluateTownMood()
        {
            long day=s.Tick/config.DayTicks;if(s.Town.LastMoodDay>=day)return;var cfg=config.Town;
            foreach(var w in s.Workers.Where(w=>w.Employed).OrderBy(w=>w.Id).ToArray())
            {
                var p=Person(w.Id);var h=House(w.HousingId);long market=cfg.MarketWages[(int)w.Profession];
                p.WageEffect=TownRules.Clamp((int)(cfg.MoodWageWeight*(w.Wage-market)/market),-cfg.WageFall,cfg.WageRise);
                var debts=s.Obligations.Where(o=>o.Kind==0&&o.EntityId==w.Id&&o.Unpaid>0).ToArray();long unpaid=debts.Sum(o=>o.Unpaid);
                long ratio=Math.Min(1000,1000*unpaid/Math.Max(1,w.Wage));
                p.DebtEffect=unpaid==0?0:-(int)((cfg.DebtMoodWeight*ratio+999)/1000)-(int)Math.Min(cfg.DebtAgeCap,(s.Tick-debts.Min(o=>o.DueTick))/config.DayTicks);
                p.HousingEffect=p.Residency==Residency.Permanent?cfg.PermanentMood:0;
                p.FoodEffect=cfg.ServiceMoodWeight*h.Coverage[0]/1000-cfg.ServiceMoodBase;p.GoodsEffect=cfg.ServiceMoodWeight*h.Coverage[1]/1000-cfg.ServiceMoodBase;p.MedicalEffect=cfg.ServiceMoodWeight*h.Coverage[2]/1000-cfg.ServiceMoodBase;
                int delta=TownRules.Clamp(p.WageEffect+p.DebtEffect+p.HousingEffect+p.FoodEffect+p.GoodsEffect+p.MedicalEffect,-cfg.MaxDailyFall,cfg.MaxDailyRise);
                w.Mood=TownRules.Clamp(w.Mood+delta,0,100);
                bool settle=w.Mood>=cfg.SettlementMood&&unpaid==0&&h.Coverage.All(v=>v>=cfg.SettlementCoverage);
                p.SettlementDays=settle?Math.Min(cfg.SettlementDays,p.SettlementDays+1):0;
                p.LowDays=w.Mood<cfg.DepartureThreshold&&s.Tick-p.PlacedTick>=cfg.GraceDays*config.DayTicks?Math.Min(cfg.DepartureDays,p.LowDays+1):0;
                Event("MoodEvaluated",w.Id);
                if(p.LowDays>=cfg.DepartureDays)
                {
                    p.Employment=Employment.Leaving;w.Employed=false;p.WorkplaceId=0;p.SettlementHouse=0;p.SettlementSlot=-1;p.SettlementCancelled=false;p.GroupId=0;
                    if(p.WageNumerator>0){Oblige(w.Id,(p.WageNumerator+config.DayTicks-1)/config.DayTicks,0);p.WageNumerator=0;}
                    Event("WorkerLeaving",w.Id);
                }
            }
            var workers=s.Workers.Where(w=>w.Employed).ToArray();int mood=workers.Length==0?cfg.InitialMood:(int)(workers.Sum(w=>(long)w.Mood)/workers.Length);
            var occupied=s.Town.Houses.Where(h=>h.ResidentSlots.Count>0||s.Workers.Any(w=>w.HousingId==h.HouseId&&Person(w.Id).PlacedTick>0)).ToArray();
            long coverage=occupied.Length==0?0:occupied.Sum(h=>h.Coverage.Sum(v=>(long)v))/(occupied.Length*3);
            int debt=s.Obligations.Any(o=>o.Kind==0&&o.Unpaid>0)?0:cfg.AttractionDebtBonus;
            s.Town.Attraction=TownRules.Clamp((int)(cfg.AttractionMoodWeight*(long)mood/cfg.AttractionMoodBase+cfg.AttractionCoverageWeight*coverage/1000+debt),cfg.AttractionMin,cfg.AttractionMax);s.Town.LastMoodDay=day;
        }
    }
}
