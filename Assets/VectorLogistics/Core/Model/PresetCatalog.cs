using System;
namespace VectorLogistics.Core
{
    public static class PresetCatalog
    {
        public static GameConfig Get(string id)
        {
            GameConfig config;
            if(id=="m0-test-v1"||id=="m0-test-v2")config=new GameConfig();
            else if(id=="m0-endurance-v1"||id=="m0-endurance-v2")config=GameConfig.Endurance();
            else if(id=="m1-load-v1")config=new GameConfig { SchemaVersion=2, RulesVersion=FreightRules.Version, Advance=8000000, DeadlineTicks=36000, WorkerSpeed=400 };
            else if(id=="m1-network-v1")config=new GameConfig { SchemaVersion=2, RulesVersion=FreightRules.Version, Advance=1800000, DeadlineTicks=24000, WorkerSpeed=400 };
            else if(id=="m2-town-v1"||id=="m2-endurance-v1"||id=="m2-load-v1")config=TownRules.Config(id);
            else if(EventRules.TryDifficulty(id,out var eventDifficulty))config=EventRules.Config(eventDifficulty,id);
            else if(id==IndustryRules.LoadPreset)config=IndustryRules.LoadConfig();
            else if(IndustryRules.TryDifficulty(id,out var difficulty))config=IndustryRules.Config(difficulty);
            else throw new InvalidOperationException("ConfigInvalid");
            config.PresetId=id;if(id.EndsWith("-v2",StringComparison.Ordinal))config.WorkerSpeed=400;return config;
        }
    }
}
