using VectorLogistics.Core;

namespace VectorLogistics.Infrastructure
{
    public static class BenchmarkScenario
    {
        public const uint Seed = 6;
        public const int FinalTick = 12300;

        public static IndustryDemo Create()
        {
            var config = EventRules.Config(IndustryDifficulty.Easy);
            // This fixed route fits the regional events into a short standalone demonstration.
            config.Events.CrisisDay = 7;
            config.Events.CrisisChoices = 1;
            config.Events.FireDay = 12;
            config.Events.FireChoices = 1;
            config.Events.FireLastDay = 14;
            config.Events.AccidentDay = 16;
            config.Events.AccidentChoices = 1;
            config.Events.AccidentLastDay = 18;
            return new IndustryDemo(IndustryDifficulty.Easy, Seed, mixed:true, eventConfig:config,
                staggerConstruction:true);
        }
    }
}
