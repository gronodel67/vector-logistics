using System;
using System.Collections.Generic;
using System.Linq;

namespace VectorLogistics.Core
{
    public enum Residency { Temporary, Permanent }
    public enum Employment { AwaitingHousing, Employed, Leaving }
    public enum Presence { Outside, Bus, OnMap }
    public enum TownCommandKind { RecruitWorkers, CancelRecruitment, SetWageOffer, SetEmploymentWage, SetWorkplacePolicy, RequestSettlement, OrderHouseholdArrival, SetServiceEnabled, CancelSettlement, CancelHouseholdArrival }
    public enum SeatStatus { Waiting, Candidate, Boarding, Placed, Cancelled }
    public enum PassengerStage { Waiting, Inbound, Walking, Outbound, Completed, Cancelled, Returning, ReturningBus }
    [Serializable] public sealed class TownCommand
    {
        public TownCommandKind Kind;
        public Profession Profession;
        public long Wage;
        public int Priority=1, Limit=2;
    }
    [Serializable] public sealed class TownWorker
    {
        public long WorkerId, OrderId, GroupId, WageNumerator, PlacedTick, SettlementHouse, WorkplaceId, PolicyRevision;
        public int SettlementSlot=-1, LowDays, SettlementDays;
        public bool SettlementCancelled;
        public Residency Residency;
        public Employment Employment;
        public Presence Presence;
        public int WageEffect, DebtEffect, HousingEffect, FoodEffect, GoodsEffect, MedicalEffect;
        public long ProductiveTicks, ApproachTicks, LastProductiveTick;
    }
    [Serializable] public sealed class TownSeat
    {
        public long HouseId, CandidateTick, WorkerId, GroupId;
        public int Slot;
        public SeatStatus Status;
    }
    [Serializable] public sealed class RecruitmentOrder
    {
        public long Id, AcceptedTick, Wage;
        public int Revision, Interval;
        public Profession Profession;
        public List<TownSeat> Seats=new List<TownSeat>();
    }
    [Serializable] public sealed class PassengerGroup
    {
        public long Id, OrderId, HouseId, ReadyTick;
        public PassengerStage Stage;
        public bool Outgoing;
        public List<long> WorkerIds=new List<long>();
        public List<int> Slots=new List<int>();
        public Motion Motion=new Motion();
    }
    [Serializable] public sealed class TownHouse
    {
        public long HouseId;
        public List<int> ResidentSlots=new List<int>();
        public int[] Coverage={0,0,0};
        public long[] LastFullDay={0,0,0};
    }
    [Serializable] public sealed class WorkplacePolicy
    {
        public long BuildingId;
        public int Revision, Priority=1, Limit=2;
        public bool Enabled=true;
        public long PowerMilli, PowerRemainder, Served, Consumed, Demand;
    }
    [Serializable] public sealed class ServiceConsumption
    {
        public long Id, Tick, BuildingId, LotId, SourceEventId, ParentId, Quantity;
        public Resource Resource;
    }
    [Serializable] public sealed class DepartedWorker
    {
        public long WorkerId, Tick;
        public Profession Profession;
    }
    [Serializable] public sealed class TownState
    {
        public List<TownWorker> People=new List<TownWorker>();
        public List<TownHouse> Houses=new List<TownHouse>();
        public List<RecruitmentOrder> Recruitment=new List<RecruitmentOrder>();
        public List<PassengerGroup> Passengers=new List<PassengerGroup>();
        public List<WorkplacePolicy> Workplaces=new List<WorkplacePolicy>();
        public List<ServiceConsumption> Consumption=new List<ServiceConsumption>();
        public List<DepartedWorker> Departed=new List<DepartedWorker>();
        public long[] NextCandidateTick={0,0,0};
        public long[] WageOffers={200,300,250};
        public long[] ServiceConsumed={0,0};
        public long LastServiceDay, LastMoodDay, WorkforceRevision;
        public int Attraction=750;
    }
    public static class TownPopulation
    {
        public static bool Placed(TownWorker p)=>p.PlacedTick>0;
        public static long Permanent(GameState s)=>s.Town==null?0:s.Town.People.LongCount(p=>Placed(p)&&p.Residency==Residency.Permanent)+s.Town.Houses.Sum(h=>(long)h.ResidentSlots.Count);
        public static long Total(GameState s)=>s.Town==null?s.Workers.LongCount(w=>w.Employed):s.Town.People.LongCount(Placed)+s.Town.Houses.Sum(h=>(long)h.ResidentSlots.Count);
        public static long Incoming(GameState s)=>s.Town.Recruitment.Sum(o=>(long)o.Seats.Count(b=>b.Status!=SeatStatus.Placed && b.Status!=SeatStatus.Cancelled))+s.Town.Passengers.Where(g=>!g.Outgoing&&TownRules.Active(g)).Sum(g=>(long)g.Slots.Count);
        public static int Reserved(GameState s,long house)=>s.Town.Recruitment.Sum(o=>o.Seats.Count(b=>b.HouseId==house&&b.Status!=SeatStatus.Placed&&b.Status!=SeatStatus.Cancelled))+s.Town.People.Count(p=>p.SettlementHouse==house)+s.Town.Passengers.Where(g=>g.HouseId==house&&!g.Outgoing&&TownRules.Active(g)).Sum(g=>g.Slots.Count);
    }
}
