using System;
using System.Linq;

namespace VectorLogistics.Core
{
    [Serializable] public sealed class TownConfig
    {
        public int ResidentLimit=1000, BuildingLimit=512, WorkWindowTicks=450, InitialMood=70, FoundationSlopeDm=3;
        public int DepartureThreshold=30, DepartureDays=3, GraceDays=3, SettlementMood=60, SettlementCoverage=800, SettlementDays=3;
        public int MaxDailyFall=10, MaxDailyRise=5, ResidentsPerUnit=10, ServiceDistance=160000, ServiceInventoryCapacity=120;
        public int BaseCandidateInterval=60, MinAttraction=100, BusCapacity=8, HouseholdDelay=200;
        public long HouseholdShipping=1000;
        public long[] MarketWages={200,300,250};
        public int[] ServiceCapacity={100,100,250};
        public int MoodWageWeight=8, WageFall=4, WageRise=2, ServiceMoodWeight=3, ServiceMoodBase=2;
        public int DebtMoodWeight=4, DebtAgeCap=2, PermanentMood=1;
        public int AttractionMoodWeight=500, AttractionMoodBase=70, AttractionCoverageWeight=250, AttractionDebtBonus=250, AttractionMin=250, AttractionMax=1000;
        public long TargetResidents=24;
        public BuildingDefinition[] Buildings={
            new BuildingDefinition{Kind=BuildingKind.Residence,Width=3,Height=3,Boards=12,Steel=8,Fee=45000,Maintenance=400,Work=1200,Beds=24},
            new BuildingDefinition{Kind=BuildingKind.Canteen,Width=3,Height=2,Boards=8,Steel=4,Fee=30000,Maintenance=300,Work=800},
            new BuildingDefinition{Kind=BuildingKind.Shop,Width=2,Height=2,Boards=8,Steel=4,Fee=25000,Maintenance=300,Work=600},
            new BuildingDefinition{Kind=BuildingKind.Clinic,Width=2,Height=2,Boards=8,Steel=6,Fee=35000,Maintenance=400,Work=800}};
        public void Validate(GameConfig c)
        {
            if(ResidentLimit!=1000||BuildingLimit!=512||WorkWindowTicks<=0||WorkWindowTicks>=c.DayTicks||InitialMood<0||InitialMood>100||FoundationSlopeDm<0||FoundationSlopeDm>3||
                DepartureThreshold<0||DepartureThreshold>100||DepartureDays<1||GraceDays<0||SettlementMood<DepartureThreshold||SettlementMood>100||SettlementCoverage<0||SettlementCoverage>1000||SettlementDays<1||
                MaxDailyFall<1||MaxDailyFall>100||MaxDailyRise<1||MaxDailyRise>100||ResidentsPerUnit<1||ResidentsPerUnit>1000||ServiceDistance<4000||ServiceDistance>512000||ServiceInventoryCapacity<1||ServiceInventoryCapacity>4096||
                BaseCandidateInterval<1||BaseCandidateInterval>6000||MinAttraction<1||MinAttraction>1000||BusCapacity<1||BusCapacity>8||HouseholdDelay<1||HouseholdDelay>36000||HouseholdShipping<=0||HouseholdShipping>1000000||
                MarketWages==null||MarketWages.Length!=3||MarketWages.Any(w=>w<1||w>1000000)||ServiceCapacity==null||ServiceCapacity.Length!=3||ServiceCapacity.Any(v=>v<1||v>10000)||
                TargetResidents<1||TargetResidents>ResidentLimit||Buildings==null||Buildings.Length!=4||Buildings.Select(b=>b.Kind).Distinct().Count()!=4||
                Buildings.Any(b=>!TownRules.IsBuilding(b.Kind)||b.Width<1||b.Width>3||b.Height<1||b.Height>3||b.Beds<0||b.Beds>1000||b.Work<=0||b.Work>100000||b.Boards<0||b.Boards>128||b.Steel<0||b.Steel>128||b.Fee<=0||b.Fee>100000000||b.Maintenance<0)||
                Buildings.Single(b=>b.Kind==BuildingKind.Residence).Beds<1||MoodWageWeight<1||MoodWageWeight>100||WageFall<0||WageRise<0||ServiceMoodWeight<1||ServiceMoodBase<0||DebtMoodWeight<1||DebtAgeCap<0||PermanentMood<0||
                WageFall>100||WageRise>100||ServiceMoodWeight>100||ServiceMoodBase>100||DebtMoodWeight>100||DebtAgeCap>100||PermanentMood>100||AttractionMoodBase<=0||AttractionMoodWeight<0||AttractionMoodWeight>100000||AttractionCoverageWeight<0||AttractionCoverageWeight>100000||AttractionDebtBonus<0||AttractionDebtBonus>100000||AttractionMin<1||AttractionMax>1000||AttractionMin>AttractionMax)
                throw new InvalidOperationException("ConfigInvalid");
        }
    }
    public static class TownRules
    {
        public const string Version="m2.1";
        public static bool HasFreight(string rules)=>rules==FreightRules.Version||rules==Version||rules==IndustryRules.Version||rules==EventRules.Version;
        public static bool IsBuilding(BuildingKind kind)=>kind>=BuildingKind.Residence&&kind<=BuildingKind.Clinic;
        public static bool IsHousing(BuildingKind kind)=>kind==BuildingKind.Camp||kind==BuildingKind.Bunkhouse||kind==BuildingKind.Residence;
        public static bool Active(PassengerGroup g)=>g.Stage!=PassengerStage.Completed&&g.Stage!=PassengerStage.Cancelled;
        public static int ServiceIndex(BuildingKind kind)=>kind==BuildingKind.Canteen?0:kind==BuildingKind.Shop?1:kind==BuildingKind.Clinic?2:-1;
        public static int BuildingLimit(GameConfig c)=>c.Town==null?64:c.Town.BuildingLimit;
        public static bool ResourceAllowed(GameState s,Resource r)=>(int)r>=0&&(int)r<s.Resources.Length;
        public static int Clamp(int value,int min,int max)=>Math.Max(min,Math.Min(max,value));
        public static int InitialAttraction(TownConfig c)=>Clamp(c.AttractionMoodWeight*c.InitialMood/c.AttractionMoodBase+c.AttractionDebtBonus,c.AttractionMin,c.AttractionMax);
        public static GameConfig Config(string id)
        {
            var c=new GameConfig{PresetId=id,SchemaVersion=3,RulesVersion=Version,Advance=3000000,TargetProfit=100000,TargetSteel=40,DeadlineTicks=36000,WorkerLimit=300,WorkerSpeed=400,ImportPrices=new long[]{500,2000,0,1000,500,800},Town=new TownConfig()};
            if(id!="m2-town-v1"){c.Advance=100000000;c.TargetProfit=100000000000;c.TargetSteel=100000;c.Town.TargetResidents=1000;}
            if(id=="m2-load-v1")c.DeadlineTicks=86400;
            return c;
        }
    }
}
