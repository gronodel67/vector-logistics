using System;
using System.Collections.Generic;

namespace VectorLogistics.Core
{
    public enum IndustryDifficulty { Easy, Normal, Hard }
    public enum IndustryAction { Survey, OrderGoods }

    [Serializable] public sealed class IndustryCommand
    {
        public IndustryAction Action;
        public long SectorId, MaximumCost;
    }

    [Serializable] public sealed class IndustryRecipe
    {
        public BuildingDefinition Building;
        public Resource Output;
        public int Quantity, Labor, Capacity, InputCapacity, OutputCapacity, Jobs = 2;
        public GoodsLine[] Inputs = Array.Empty<GoodsLine>();
    }

    [Serializable] public sealed class IndustryConfig
    {
        public IndustryDifficulty Difficulty;
        public int AssignmentVersion = 1, MinDelivery, MaxDelivery;
        public Resource[] Products = { Resource.MachineParts, Resource.Furniture, Resource.IndustrialChemicals };
        public long SurveyCost = 60000, SurveyTicks = 1200;
        public int PressureMax = 1000, PressurePerUnit = 50, RecoveryTicks = 6;
        public long[] SaleBase, SaleFloor;
        public IndustryRecipe[] Recipes;
    }

    [Serializable] public sealed class IndustryState
    {
        public Resource Product;
        public int DeliveryTarget, GenerationAttempt;
        public List<IndustrySector> Sectors = new List<IndustrySector>();
        public List<IndustryDeposit> Deposits = new List<IndustryDeposit>();
        public List<SurveyOrder> Surveys = new List<SurveyOrder>();
        public List<IndustryBatch> Batches = new List<IndustryBatch>();
        public List<IndustrySale> Sales = new List<IndustrySale>();
        public MarketPressure[] Pressure;
    }

    [Serializable] public sealed class IndustrySector
    {
        public long Id;
        public CellPos[] Pads;
    }

    [Serializable] public sealed class IndustryDeposit
    {
        public long Id, SectorId, Initial, Remaining;
        public Resource Resource;
        public CellPos Origin, Access;
        public bool Revealed;
    }

    [Serializable] public sealed class SurveyOrder
    {
        public long Id, SectorId, PaidTick, FinishTick;
        public bool Completed;
    }

    [Serializable] public sealed class IndustryInput
    {
        public long LotId, SourceId, ProductionId, Quantity;
        public Resource Resource;
        public Origin Origin;
    }

    [Serializable] public sealed class IndustryBatch
    {
        public long Id, BuildingId, DepositId, WipInventoryId, StartedTick, CompletedTick;
        public BuildingKind Kind;
        public List<IndustryInput> Portions = new List<IndustryInput>();
    }

    [Serializable] public sealed class MarketPressure
    {
        public int Value;
        public long Tick;
    }

    [Serializable] public sealed class IndustrySale
    {
        public long Id, Tick, LotId, BatchId, IncomeId, Quantity, Amount, Delivered;
        public int PressureBefore, PressureAfter;
        public long FirstPrice, LastPrice;
        public Resource Resource;
        [VersionedExtension] public CrisisQuote Crisis;
    }

    [Serializable] public sealed class CrisisQuote { public long EventId; }

    [Serializable] public sealed class IndustryOrderCost
    {
        public long Goods, Shipping;
        [VersionedExtension] public CrisisQuote Crisis;
    }

    public readonly struct MarketQuote
    {
        public readonly long Goods, Shipping, DueTick;
        public long Total => checked(Goods + Shipping);
        public MarketQuote(long goods, long shipping, long dueTick)
        { Goods = goods; Shipping = shipping; DueTick = dueTick; }
    }
}
