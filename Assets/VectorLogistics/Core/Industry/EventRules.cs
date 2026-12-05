using System;
using System.Collections.Generic;
using System.Linq;

namespace VectorLogistics.Core
{
    public enum RegionalEventKind { Crisis, Strike, Fire, Accident }
    public enum RegionalEventPhase { Warning, Active, Containment, Completed, Skipped }
    public enum EventConclusion { None, Recovered, NoTarget, NoStock, ParticipantsLeft }

    [Serializable]
    public sealed class EventConfig
    {
        public int ScheduleVersion = 1;
        public int CrisisDay = 12, CrisisChoices = 7, CrisisWarning = 600, CrisisDuration = 1800;
        public int SaleFactor = 850, ImportFactor = 1100;
        public int FireDay = 24, FireChoices = 4, FireLastDay = 38, FireWarning = 600;
        public int FireDuration = 900, FireContainment = 600, FireFraction = 100, FireLossLimit = 20;
        public int AccidentDay = 42, AccidentChoices = 4, AccidentLastDay = 50, AccidentWarning = 300;
        public int AccidentLossLimit = 4, RepairBoards = 4, RepairSteel = 2, RepairLabor = 240;
        public long RepairFee = 15000;
        public int StrikeMinimum = 2, StrikeBelow = 45, StrikeFraction = 600, StrikeDays = 2;
        public int RecoveryMood = 55, RecoveryFraction = 800, RecoveryDays = 2, StrikeCooldownDays = 5;
        public bool Neutral;

        public void Validate(GameConfig game)
        {
            bool diagnostic = game.PresetId == EventRules.LoadPreset || game.PresetId == EventRules.ControlPreset ||
                game.PresetId == EventRules.MarketPreset;
            if (ScheduleVersion != 1 || Neutral && !diagnostic ||
                CrisisDay < 1 || CrisisDay > 100 || CrisisChoices < 1 || CrisisChoices > 10 ||
                CrisisWarning < 1 || CrisisWarning > CrisisDay * game.DayTicks || CrisisDuration < 1 || CrisisDuration > 3600 ||
                SaleFactor < 1 || SaleFactor > 1000 || ImportFactor < 1000 || ImportFactor > 2000 ||
                game.Industry.SaleFloor.Any(p => p > 0 && p * SaleFactor < 1000) ||
                FireDay < 1 || FireChoices < 1 || FireChoices > 10 || FireDay > 100 || FireLastDay > 100 ||
                FireDay + FireChoices - 1 > FireLastDay || FireWarning < 1 || FireWarning > 1200 ||
                FireDuration < 2 || FireDuration > 1800 || FireContainment < 1 || FireContainment >= FireDuration ||
                FireFraction < 1 || FireFraction > 100 || FireLossLimit < 1 || FireLossLimit > 20 ||
                AccidentDay < 1 || AccidentDay > 100 || AccidentChoices < 1 || AccidentChoices > 10 ||
                AccidentLastDay > 120 || AccidentDay + AccidentChoices - 1 > AccidentLastDay ||
                AccidentWarning < 1 || AccidentWarning > 1200 || AccidentLossLimit < 1 || AccidentLossLimit > 4 ||
                RepairFee < 1 || RepairFee > 10000000 || RepairBoards < 1 || RepairBoards > 32 ||
                RepairSteel < 1 || RepairSteel > 32 || RepairLabor < 1 || RepairLabor > 3600 ||
                StrikeMinimum < 1 || StrikeMinimum > 2 || StrikeBelow <= game.Town.DepartureThreshold ||
                RecoveryMood <= StrikeBelow || RecoveryMood > 100 || StrikeFraction < 1 || StrikeFraction > 1000 ||
                RecoveryFraction < 1 || RecoveryFraction > 1000 || StrikeDays < 2 || StrikeDays > 7 ||
                RecoveryDays < 1 || RecoveryDays > 7 || StrikeCooldownDays < 1 || StrikeCooldownDays > 30 ||
                (CrisisDay + CrisisChoices - 1) * game.DayTicks + CrisisDuration >= game.DeadlineTicks ||
                FireLastDay * game.DayTicks + FireWarning + FireDuration >= game.DeadlineTicks ||
                AccidentLastDay * game.DayTicks + AccidentWarning + (diagnostic ? 0 : 5 * game.DayTicks) >= game.DeadlineTicks)
                throw new InvalidOperationException("ConfigInvalid");
        }
    }

    [Serializable]
    public sealed class RegionalEvent
    {
        public long Id, TargetId, WarningTick, StartTick, EndTick;
        public RegionalEventKind Kind;
        public RegionalEventPhase Phase;
        public EventConclusion Conclusion;
        public CellPos Center;
        public long ForestBefore, ForestLost;
        public List<long> Participants = new List<long>();
        public int RecoveryDays;
        [VersionedExtension] public RepairOrder Repair;
        public List<EventStockLoss> StockLosses = new List<EventStockLoss>();
    }

    [Serializable]
    public sealed class EventStockLoss
    {
        public long LotId, BatchId, SourceId, Quantity;
        public Resource Resource;
        public Origin Origin;
    }

    [Serializable]
    public sealed class RepairOrder
    {
        public long Id, InventoryId, LedgerId, PaidTick, Labor, MaterialsTick;
        public List<RepairMaterial> Materials = new List<RepairMaterial>();
    }

    [Serializable]
    public sealed class RepairMaterial
    {
        public long LotId, SourceId, Quantity;
        public Resource Resource;
        public Origin Origin;
    }

    [Serializable]
    public sealed class StrikeRisk
    {
        public long Id, FirstTick;
        public int Days;
    }

    [Serializable]
    public sealed class EventState
    {
        public long FireCheck, AccidentCheck, StrikeCooldownUntil;
        [VersionedExtension] public RegionalEvent Crisis;
        [VersionedExtension] public RegionalEvent Fire;
        [VersionedExtension] public RegionalEvent Accident;
        public List<RegionalEvent> Strikes = new List<RegionalEvent>();
        public List<StrikeRisk> StrikeRisks = new List<StrikeRisk>();
    }

    [Serializable]
    public sealed class RepairCommand
    {
        public long EventId, BuildingId, MaximumFee;
    }

    public static class EventRules
    {
        public const string Version = "m4.1", DefaultPreset = "m4-normal-v1";
        public const string LoadPreset = "m4-load-v1", ControlPreset = "m4-control-v1", MarketPreset = "m4-market-v1";
        public const int StateSchema = 5, RepairDebit = 10, FireRadius = 3, MaxStrikes = 144;

        public static string Preset(IndustryDifficulty difficulty) =>
            "m4-" + difficulty.ToString().ToLowerInvariant() + "-v1";

        public static bool TryDifficulty(string id, out IndustryDifficulty difficulty)
        {
            difficulty = id == "m4-easy-v1" ? IndustryDifficulty.Easy :
                id == "m4-hard-v1" || id == LoadPreset ? IndustryDifficulty.Hard : IndustryDifficulty.Normal;
            return id == Preset(difficulty) || id == LoadPreset || id == ControlPreset || id == MarketPreset;
        }

        public static GameConfig Config(IndustryDifficulty difficulty, string id = null)
        {
            var config = id == LoadPreset ? IndustryRules.LoadConfig() : IndustryRules.Config(difficulty);
            config.PresetId = id ?? Preset(difficulty);
            config.RulesVersion = Version;
            config.SchemaVersion = StateSchema;
            config.Events = new EventConfig();
            if (id == LoadPreset)
            {
                config.Events.CrisisDay = 9;
                config.Events.FireDay = 11;
                config.Events.FireLastDay = 18;
                config.Events.AccidentDay = 20;
                config.Events.AccidentLastDay = 27;
            }
            if (id == ControlPreset)
            {
                config.Events.CrisisDay = 1;
                config.Events.CrisisChoices = 1;
                config.Events.FireDay = 3;
                config.Events.FireChoices = 1;
                config.Events.FireLastDay = 8;
                config.Events.AccidentDay = 10;
                config.Events.AccidentChoices = 1;
                config.Events.AccidentLastDay = 16;
            }
            if (id == MarketPreset)
            {
                config.Events.CrisisDay = 36;
                config.Events.CrisisChoices = 1;
            }
            return config;
        }

        public static (GameConfig Config, Resource Product, int Quantity) NewGame(IndustryDifficulty difficulty, uint seed)
        {
            var config = Config(difficulty);
            var assigned = IndustryRules.Assign(config.Industry, seed);
            return (config, assigned.Product, assigned.Quantity);
        }

        internal static long Schedule(GameConfig config, uint seed, RegionalEventKind kind, int day, int choices) =>
            config.DayTicks * (day + WorldGenerator.Hash(seed, (int)config.Industry.Difficulty, config.Events.ScheduleVersion, 630 + (int)kind) % choices);

        public static long FirstFireCheck(GameConfig config, uint seed) =>
            Schedule(config, seed, RegionalEventKind.Fire, config.Events.FireDay, config.Events.FireChoices);

        internal static EventState Create(GameConfig config, uint seed) => config.Events.Neutral ? new EventState() : new EventState
        {
            FireCheck = FirstFireCheck(config, seed),
            AccidentCheck = Schedule(config, seed, RegionalEventKind.Accident, config.Events.AccidentDay, config.Events.AccidentChoices)
        };

        public static IEnumerable<RegionalEvent> Records(EventState state)
        {
            if (state == null) yield break;
            if (state.Crisis != null) yield return state.Crisis;
            foreach (var strike in state.Strikes) yield return strike;
            if (state.Fire != null) yield return state.Fire;
            if (state.Accident != null) yield return state.Accident;
        }

        public static bool Active(RegionalEvent item) =>
            item != null && (item.Phase == RegionalEventPhase.Active || item.Phase == RegionalEventPhase.Containment);

        public static bool ClosedCell(GameState state, CellPos point) =>
            Active(state.Events?.Fire) && InZone(state.Events.Fire.Center, point);

        public static bool InZone(CellPos center, CellPos point) =>
            Math.Abs(center.X - point.X) <= FireRadius && Math.Abs(center.Y - point.Y) <= FireRadius;

        public static bool ClosedLink(GameState state, CellPos a, CellPos b) =>
            Active(state.Events?.Fire) && Intersects(state.Events.Fire.Center, a, b);

        internal static bool Intersects(CellPos center, CellPos a, CellPos b) =>
            Math.Min(a.X, b.X) <= center.X + FireRadius && Math.Max(a.X, b.X) >= center.X - FireRadius &&
            Math.Min(a.Y, b.Y) <= center.Y + FireRadius && Math.Max(a.Y, b.Y) >= center.Y - FireRadius;

        internal static bool Affects(GameConfig config, CellPos center, Building building)
        {
            if (FreightRules.IsLinear(building.Kind)) return Intersects(center, building.Origin, building.RoadEnd);
            if (InZone(center, building.Access) || InZone(center, building.Origin)) return true;
            return building.Kind != BuildingKind.Gate && building.Kind != BuildingKind.RecoveryCache &&
                PlacementValidator.Footprint(config, building.Kind, building.Origin, building.Rotation).Any(p => InZone(center, p));
        }

        public static bool ClosedSite(GameState state, GameConfig config, Building building) =>
            Active(state.Events?.Fire) && Affects(config, state.Events.Fire.Center, building);

        public static Reason Blocker(GameState state, GameConfig config, Building building)
        {
            if (ClosedSite(state, config, building)) return Reason.EventFire;
            var events = state.Events;
            if (events == null) return Reason.None;
            if (Active(events.Accident) && events.Accident.TargetId == building.Id) return Reason.EventAccident;
            var strike = events.Strikes.LastOrDefault();
            return Active(strike) && strike.TargetId == building.Id ? Reason.EventStrike : Reason.None;
        }

        public static RegionalEvent RepairSite(GameState state, long building) =>
            Active(state.Events?.Accident) && state.Events.Accident.TargetId == building &&
            state.Events.Accident.Repair != null ? state.Events.Accident : null;

        public static long CrisisId(EventState state, long tick)
        {
            var crisis = state?.Crisis;
            return crisis != null && tick >= crisis.StartTick && tick < crisis.EndTick ? crisis.Id : 0;
        }

        internal static long FireLoss(GameConfig config, long remaining)
        {
            var protectedStock = IndustryRules.RawDemand(config.Industry, Resource.Furniture, config.Industry.MaxDelivery)[Resource.Timber];
            return Math.Min(config.Events.FireLossLimit,
                Math.Min(remaining * config.Events.FireFraction / 1000, Math.Max(0, remaining - protectedStock)));
        }

        internal static CellPos? FireCenter(GameState state, GameConfig config, IndustryDeposit forest)
        {
            var protectedSites = state.Buildings.Where(b => b.Kind == BuildingKind.Camp || b.Kind == BuildingKind.Gate).ToArray();
            var candidates = new List<CellPos>();
            for (int y = -2; y <= 2; y++)
            for (int x = -2; x <= 2; x++)
            {
                if (Math.Abs(x) + Math.Abs(y) > 2) continue;
                var point = new CellPos(forest.Access.X + x, forest.Access.Y + y);
                if (!state.InBounds(new CellPos(point.X - FireRadius, point.Y - FireRadius)) ||
                    !state.InBounds(new CellPos(point.X + FireRadius, point.Y + FireRadius)) ||
                    protectedSites.Any(b => Affects(config, point, b))) continue;
                // The timber footprint remains forest resource even on a graded pad.
                if (IndustryWorld.PadCells(forest.Origin).Any(cell => InZone(point, cell))) candidates.Add(point);
            }
            return candidates.OrderBy(p => WorldGenerator.Hash(state.Seed, p.X, p.Y, 632)).ThenBy(p => p)
                .Select(p => (CellPos?)p).FirstOrDefault();
        }
    }
}
