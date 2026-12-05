using System;
using System.Linq;

namespace VectorLogistics.Core
{
    [Serializable]
    public sealed class BuildingDefinition
    {
        public BuildingKind Kind;
        public int Width, Height;
        public long Boards, Steel, Fee, Work, Beds, Maintenance;
    }

    [Serializable]
    public sealed class GameConfig
    {
        public int SchemaVersion = 1;
        public string RulesVersion = "m0.1";
        public int GeneratorVersion = 3;
        public string PresetId = "m0-test-v1";
        public int WorldSize = 128, TickMilliseconds = 100, CellMillimeters = 4000;
        public long DayTicks = 600, Advance = 1000000, StarterCharge = 300000;
        public long TargetProfit = 100000, TargetSteel = 40, DeadlineTicks = 9000, InsolvencyTicks = 4200;
        public long Wage = 200, AgencyFee = 10000, HireShipping = 1000, AgencyDelay = 200;
        public long[] ImportPrices = { 500, 2000, 0, 1000 };
        public long GoodsShippingBase = 2000, GoodsShippingUnit = 100, GoodsDelay = 150;
        public long TruckPrice = 100000, TruckShipping = 10000, TruckDelay = 300, SteelSalePrice = 30000;
        public int WorkerLimit = 20, TruckLimit = 5, TruckCapacity = 10;
        public int WorkerSpeed = 150, TruckSpeed = 800, MachineSpeed = 400, BusSpeed = 400, ServiceTicksPerUnit = 2;
        public long MineWork = 40, SteelWork = 80, DepositQuantity = 10000;
        public BuildingDefinition[] Buildings = {
            new BuildingDefinition { Kind=BuildingKind.Camp, Width=3, Height=3, Beds=8, Maintenance=200 },
            new BuildingDefinition { Kind=BuildingKind.Warehouse, Width=2, Height=2, Boards=8, Steel=2, Fee=20000, Work=400, Maintenance=100 },
            new BuildingDefinition { Kind=BuildingKind.Bunkhouse, Width=2, Height=2, Boards=6, Steel=2, Fee=15000, Work=400, Beds=12, Maintenance=100 },
            new BuildingDefinition { Kind=BuildingKind.Mine, Width=3, Height=3, Boards=6, Steel=4, Fee=30000, Work=800, Maintenance=300 },
            new BuildingDefinition { Kind=BuildingKind.Steelworks, Width=3, Height=3, Boards=12, Steel=12, Fee=50000, Work=1200, Maintenance=300 },
            new BuildingDefinition { Kind=BuildingKind.Road, Width=1, Height=1, Boards=1, Fee=500, Work=40 }
        };
        [VersionedExtension] public TownConfig Town;
        [VersionedExtension] public IndustryConfig Industry;
        [VersionedExtension] public EventConfig Events;
        public BuildingDefinition Definition(BuildingKind kind) { return IndustryRules.Recipe(this,kind)?.Building ?? (TownRules.IsBuilding(kind) && Town!=null ? Town.Buildings.Single(x=>x.Kind==kind) : kind >= BuildingKind.FreightStation ? FreightRules.Definition(kind) : Buildings.Single(x => x.Kind == kind)); }
        public void Validate()
        {
            bool m1 = RulesVersion == FreightRules.Version && SchemaVersion == 2 && (PresetId == "m1-network-v1" || PresetId == "m1-load-v1");
            bool m0 = RulesVersion == "m0.1" && SchemaVersion == 1 && (PresetId == "m0-test-v1" || PresetId == "m0-test-v2" || PresetId == "m0-endurance-v1" || PresetId == "m0-endurance-v2");
            bool m2 = RulesVersion == TownRules.Version && SchemaVersion == 3 && (PresetId=="m2-town-v1"||PresetId=="m2-endurance-v1"||PresetId=="m2-load-v1");
            bool m4 = RulesVersion == EventRules.Version && SchemaVersion == EventRules.StateSchema &&
                EventRules.TryDifficulty(PresetId, out var eventDifficulty) && Industry != null && Industry.Difficulty == eventDifficulty;
            bool m3 = m4 || RulesVersion == IndustryRules.Version && SchemaVersion == 4 &&
                IndustryRules.TryDifficulty(PresetId, out var difficulty) && Industry != null && Industry.Difficulty == difficulty;
            if ((Events != null) != m4) throw new InvalidOperationException("ConfigInvalid");
            if ((Town!=null)!=(m2||m3) || (Industry!=null)!=m3)throw new InvalidOperationException("ConfigInvalid");
            if(m2||m3)Town.Validate(this);
            if ((!m1 && !m0 && !m2 && !m3) || GeneratorVersion != (m3?4:3) || WorldSize != (m3?IndustryRules.WorldSize:128) || TickMilliseconds != 100 ||
                DayTicks != 600 || CellMillimeters != 4000 || WorkerLimit != (m2||m3?300:20) || TruckLimit != 5 || TruckCapacity != 10 ||
                Advance <= 0 || Advance > 100000000000 || StarterCharge <= 0 || StarterCharge > Advance ||
                TargetProfit <= 0 || TargetProfit > 1000000000000 || (m3?TargetSteel!=0:TargetSteel<=0||TargetSteel>1000000) ||
                DeadlineTicks < 600 || DeadlineTicks > (m3?((PresetId==IndustryRules.LoadPreset||PresetId==EventRules.LoadPreset)?IndustryRules.LoadHorizon:IndustryRules.Horizon):m2&&PresetId=="m2-load-v1"?86400:36000) || InsolvencyTicks != 4200 ||
                ImportPrices == null || ImportPrices.Length != (m2||m3?6:4) || ImportPrices[2] != 0 || ImportPrices.Any(x=>x<0 || x>10000000) || ((m2||m3)&&(ImportPrices[4]<=0||ImportPrices[5]<=0)) ||
                Buildings == null || Buildings.Length != 6 || Buildings.Select(x=>x.Kind).Distinct().Count() != 6 || Buildings.Any(x=>x.Kind<BuildingKind.Camp || x.Kind>BuildingKind.Road) ||
                Buildings.Any(x=>x.Width<1 || x.Width>3 || x.Height<1 || x.Height>3 || x.Work<0 || x.Work>100000 || x.Fee<0 || x.Fee>100000000 || x.Boards<0 || x.Boards>128 || x.Steel<0 || x.Steel>128) ||
                Wage <= 0 || AgencyFee <= 0 || AgencyDelay <= 0 || GoodsDelay <= 0 || TruckDelay <= 0 ||
                WorkerSpeed<=0 || WorkerSpeed>4000 || TruckSpeed<=0 || TruckSpeed>32000 || MachineSpeed<=0 || BusSpeed<=0 ||
                MineWork<=0 || SteelWork<=0 || ServiceTicksPerUnit<=0 || DepositQuantity!=10000)
                throw new InvalidOperationException("ConfigInvalid");
            if(m3)IndustryRules.Validate(this);
            if(m4)Events.Validate(this);
        }
        public static GameConfig Endurance()
        {
            return new GameConfig { PresetId="m0-endurance-v1", Advance=5000000, TargetProfit=100000000000, TargetSteel=100000, DeadlineTicks=36000 };
        }
    }
}
