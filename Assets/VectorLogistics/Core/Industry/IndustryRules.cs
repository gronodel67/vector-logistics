using System;
using System.Collections.Generic;
using System.Linq;

namespace VectorLogistics.Core
{
    public static class IndustryRules
    {
        public const string Version = "m3.1";
        public const int WorldSize = 256, ResourceCount = 12, IndustrialLimit = 30, Horizon = 72000;
        public const int HistoryLimit = 262144;
        public const string DefaultPreset = "m3-normal-v1";
        public const string LoadPreset = "m3-load-v1";
        public const uint LoadSeed = 6;
        public const int LoadHorizon = 86400;
        public static bool IsProduction(BuildingKind kind) => kind == BuildingKind.Mine || kind == BuildingKind.Steelworks ||
            kind >= BuildingKind.CoalMine && kind <= BuildingKind.ChemicalPlant;
        public static bool CanBuild(GameConfig config, BuildingKind kind) =>
            kind >= BuildingKind.Warehouse && kind <= BuildingKind.Steelworks ||
            config.Town != null && TownRules.IsBuilding(kind) || config.Industry != null && IsProduction(kind);
        public static string Preset(IndustryDifficulty difficulty)
        {
            switch (difficulty)
            {
                case IndustryDifficulty.Easy: return "m3-easy-v1";
                case IndustryDifficulty.Normal: return DefaultPreset;
                case IndustryDifficulty.Hard: return "m3-hard-v1";
                default: throw new ArgumentOutOfRangeException(nameof(difficulty));
            }
        }

        public static bool TryDifficulty(string id, out IndustryDifficulty difficulty)
        {
            difficulty = id == "m3-easy-v1" ? IndustryDifficulty.Easy :
                         id == "m3-hard-v1" || id == LoadPreset ? IndustryDifficulty.Hard : IndustryDifficulty.Normal;
            return id == LoadPreset || id == Preset(difficulty);
        }

        public static GameConfig LoadConfig()
        {
            var config = Config(IndustryDifficulty.Hard);
            config.PresetId = LoadPreset;
            config.Advance = 100000000;
            config.TargetProfit = 100000000000;
            config.DeadlineTicks = LoadHorizon;
            return config;
        }

        public static (GameConfig Config, Resource Product, int Quantity) NewGame(IndustryDifficulty difficulty, uint seed)
        {
            var config = Config(difficulty);
            var assignment = Assign(config.Industry, seed);
            return (config, assignment.Product, assignment.Quantity);
        }

        public static (Resource Product, int Quantity) Assign(IndustryConfig rules, uint seed)
        {
            uint product = WorldGenerator.Hash(seed, (int)rules.Difficulty, rules.AssignmentVersion, 440);
            uint volume = WorldGenerator.Hash(seed, (int)rules.Difficulty, rules.AssignmentVersion, 441);
            return (rules.Products[product % rules.Products.Length],
                rules.MinDelivery + (int)(volume % (rules.MaxDelivery - rules.MinDelivery + 1)));
        }

        public static long DeliveryTarget(GameConfig config, GameState state) => state.Industry?.DeliveryTarget ?? config.TargetSteel;
        public static bool Own(GameState state, Lot lot) => lot.Origin == Origin.OwnProduced ||
            state.Industry != null && lot.Origin == Origin.OwnExtracted;
        public static bool Imported(Lot lot) => lot.Origin == Origin.StarterImported || lot.Origin == Origin.MarketImported;
        public static bool ImportAllowed(Resource resource) => resource == Resource.Boards || resource == Resource.Steel ||
            resource == Resource.Food || resource == Resource.HouseholdGoods;
        public static IndustryRecipe Recipe(GameConfig config, BuildingKind kind) => config.Industry?.Recipes.FirstOrDefault(r => r.Building.Kind == kind);

        private static IndustryRecipe Define(GameConfig config, BuildingKind kind, Resource output, int units, int labor, params GoodsLine[] inputs)
        {
            bool extraction = inputs.Length == 0;
            var def = CanonicalStateWriter.Clone(config.Definition(extraction ? BuildingKind.Mine : BuildingKind.Steelworks));
            def.Kind = kind;
            return new IndustryRecipe { Building = def, Output = output, Quantity = units, Labor = labor,
                Capacity = extraction ? 40 : 100, InputCapacity = extraction ? 0 : 40,
                OutputCapacity = extraction ? 40 : 20, Inputs = inputs };
        }

        private static GoodsLine Input(Resource resource, long quantity) => new GoodsLine { Resource = resource, Quantity = quantity };
        public static GameConfig Config(IndustryDifficulty difficulty)
        {
            var config = TownRules.Config("m2-town-v1");
            config.PresetId = Preset(difficulty);
            config.SchemaVersion = 4;
            config.RulesVersion = Version;
            config.GeneratorVersion = 4;
            config.WorldSize = WorldSize;
            config.Advance = difficulty == IndustryDifficulty.Easy ? 3600000 : difficulty == IndustryDifficulty.Normal ? 3200000 : 2800000;
            config.TargetProfit = difficulty == IndustryDifficulty.Easy ? 300000 : difficulty == IndustryDifficulty.Normal ? 600000 : 900000;
            config.Town.TargetResidents = difficulty == IndustryDifficulty.Easy ? 24 : difficulty == IndustryDifficulty.Normal ? 48 : 72;
            config.DeadlineTicks = (difficulty == IndustryDifficulty.Easy ? 60 : difficulty == IndustryDifficulty.Normal ? 105 : 120) * config.DayTicks;
            config.TargetSteel = 0;
            config.ImportPrices[(int)Resource.Coal] = 0;
            config.WorkerSpeed = 1200;
            var recipes = new[] {
                Define(config, BuildingKind.Mine, Resource.IronOre, 2, 40),
                Define(config, BuildingKind.CoalMine, Resource.Coal, 2, 50),
                Define(config, BuildingKind.LoggingCamp, Resource.Timber, 2, 40),
                Define(config, BuildingKind.OilField, Resource.CrudeOil, 2, 50),
                Define(config, BuildingKind.Steelworks, Resource.Steel, 1, 160, Input(Resource.IronOre, 2), Input(Resource.Coal, 1)),
                Define(config, BuildingKind.Sawmill, Resource.Boards, 2, 140, Input(Resource.Timber, 2)),
                Define(config, BuildingKind.Refinery, Resource.PetroleumProducts, 1, 160, Input(Resource.CrudeOil, 2)),
                Define(config, BuildingKind.PartsPlant, Resource.MachineParts, 1, 1200, Input(Resource.Steel, 2)),
                Define(config, BuildingKind.FurnitureFactory, Resource.Furniture, 1, 1100, Input(Resource.Boards, 4)),
                Define(config, BuildingKind.ChemicalPlant, Resource.IndustrialChemicals, 1, 1250, Input(Resource.PetroleumProducts, 2))
            };
            long[] prices = { 1200, 2500, 300, 200, 0, 0, 200, 400, 2000, 135000, 110000, 125000 };
            config.Industry = new IndustryConfig {
                Difficulty = difficulty, Recipes = recipes, SaleBase = prices, SaleFloor = prices.Select(p => p / 2).ToArray(),
                MinDelivery = difficulty == IndustryDifficulty.Easy ? 24 : difficulty == IndustryDifficulty.Normal ? 40 : 56,
                MaxDelivery = difficulty == IndustryDifficulty.Easy ? 32 : difficulty == IndustryDifficulty.Normal ? 52 : 72
            };
            return config;
        }

        public static Resource Primary(Resource product) => product == Resource.MachineParts ? Resource.IronOre :
            product == Resource.Furniture ? Resource.Timber : Resource.CrudeOil;

        public static Dictionary<Resource, long> RawDemand(IndustryConfig rules, Resource product, long quantity)
        {
            var demand = new Dictionary<Resource, long>();
            AddDemand(product, quantity);
            return demand;

            void AddDemand(Resource resource, long units)
            {
                var recipe = rules.Recipes.Single(r => r.Output == resource);
                long cycles = checked((units + recipe.Quantity - 1) / recipe.Quantity);
                if (recipe.Inputs.Length == 0)
                {
                    demand.TryGetValue(resource, out long current);
                    demand[resource] = checked(current + cycles * recipe.Quantity);
                    return;
                }
                foreach (var input in recipe.Inputs) AddDemand(input.Resource, checked(cycles * input.Quantity));
            }
        }

        internal static void Validate(GameConfig config)
        {
            var r = config.Industry;
            var expected = Config(r.Difficulty).Industry;
            if (r.AssignmentVersion != 1 || !r.Products.SequenceEqual(expected.Products) ||
                r.MinDelivery < 1 || r.MinDelivery > r.MaxDelivery || r.MaxDelivery > 10000 ||
                r.SurveyCost < 1 || r.SurveyCost > config.Advance || r.SurveyTicks < 1 || r.SurveyTicks > Horizon ||
                r.PressureMax < 1 || r.PressureMax > 1000000 || r.PressurePerUnit < 1 ||
                r.PressurePerUnit > r.PressureMax || r.RecoveryTicks < 1 ||
                r.Recipes.Length != expected.Recipes.Length || r.SaleBase.Length != ResourceCount || r.SaleFloor.Length != ResourceCount)
                throw new InvalidOperationException("ConfigInvalid");
            for (int i = 0; i < ResourceCount; i++)
                if (r.SaleBase[i] > 100000000 || r.SaleFloor[i] > r.SaleBase[i] ||
                    (expected.SaleBase[i] == 0 ? r.SaleBase[i] != 0 || r.SaleFloor[i] != 0 : r.SaleFloor[i] <= 0))
                    throw new InvalidOperationException("ConfigInvalid");
            for (int i = 0; i < r.Recipes.Length; i++)
            {
                var recipe = r.Recipes[i];
                var template = expected.Recipes[i];
                var b = recipe.Building;
                if (b.Kind != template.Building.Kind || recipe.Output != template.Output || recipe.Jobs != 2 ||
                    b.Width != 3 || b.Height != 3 || b.Work <= 0 || b.Work > 100000 || b.Fee <= 0 || b.Fee > config.Advance ||
                    b.Maintenance <= 0 || b.Maintenance > config.Advance || b.Boards < 1 || b.Steel < 1 || b.Boards + b.Steel > 128 ||
                    recipe.Quantity < 1 || recipe.Labor < 1 || recipe.Labor > 100000 || recipe.OutputCapacity < config.TruckCapacity ||
                    recipe.Quantity > recipe.OutputCapacity || recipe.Capacity > 4096 ||
                    recipe.Inputs.Length != template.Inputs.Length ||
                    recipe.Capacity < recipe.OutputCapacity + recipe.InputCapacity * recipe.Inputs.Length)
                    throw new InvalidOperationException("ConfigInvalid");
                for (int n = 0; n < recipe.Inputs.Length; n++)
                {
                    var input = recipe.Inputs[n];
                    if (input.Resource != template.Inputs[n].Resource || input.Quantity <= 0 || input.Quantity > recipe.InputCapacity ||
                        recipe.InputCapacity < config.TruckCapacity || r.SaleFloor[(int)recipe.Output] <= r.SaleBase[(int)input.Resource])
                        throw new InvalidOperationException("ConfigInvalid");
                }
            }
            if (config.ImportPrices[(int)Resource.Coal] != 0 || config.ImportPrices[(int)Resource.Food] <= 0 ||
                config.ImportPrices[(int)Resource.HouseholdGoods] <= 0 || config.Town.TargetResidents > config.Town.ServiceCapacity.Min())
                throw new InvalidOperationException("ConfigInvalid");
        }
    }
}
