using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    public sealed partial class GameHost
    {
        private string onlineRunId;
        private RunArchive runArchive;
        internal RunArchive Runs => runArchive ??= new RunArchive(Path.Combine(dataRoot, "ContractArchive"));
        internal string LocalSaveDirectory => Path.Combine(dataRoot, "Saves");
        internal SaveStore LocalSaveStore => saves;

        private void BeginOnlineRun() => onlineRunId = Guid.NewGuid().ToString("D");

        private void RestoreOnlineRun(string slot, string logicalHash)
        {
            try { onlineRunId = Runs.SlotRun(slot, logicalHash); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { onlineRunId = null; }
        }

        internal string LocalRunId(string slot)
        {
            try { return Runs.SlotRun(slot); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { return null; }
        }

        private void SaveOnlineMetadata(string slot, string logicalHash)
        {
            if (HarnessMode || BenchmarkMode) return;
            try { Runs.LinkSlot(slot, onlineRunId, logicalHash); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { }
            Ui.ScheduleCloudAfterSave(slot);
        }

        internal async Task RememberCloudRun(string slot, CloudVersion version)
        {
            string run = version.Metadata?.RunId;
            if (string.IsNullOrEmpty(run)) return;
            var result = await saves.ValidateLoadAsync(slot, null);
            if (result.Success)
                Runs.LinkSlot(slot, run, CanonicalStateWriter.Hex(result.Candidate.ComputeLogicalHash()));
        }

        private void ArchiveOutcome()
        {
            if (HarnessMode || BenchmarkMode || State == null || State.Outcome == Outcome.Running) return;
            onlineRunId ??= RunArchive.HistoricalId(Config.RulesVersion, State.Seed, CanonicalStateWriter.Hex(Simulation.ComputeLogicalHash()));
            var result = MakeSummary(State, Config, Rival != null, onlineRunId, DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"));
            _ = Task.Run(() => {
                try { Runs.Record(result); }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { }
            });
        }

        internal async Task<List<RunSummary>> HistoricalRuns()
        {
            var collected = await Task.Run(() => Runs.Read());
            var byId = collected.ToDictionary(item => item.RunId);
            foreach (var slot in SaveSlots())
            {
                var loaded = await saves.ValidateLoadAsync(slot, null);
                if (!loaded.Success || loaded.Candidate.Result == Outcome.Running) continue;
                var state = loaded.Candidate.Capture().State;
                var config = loaded.Candidate.Config;
                string hash = CanonicalStateWriter.Hex(loaded.Candidate.ComputeLogicalHash());
                string id = Runs.SlotRun(slot, hash) ?? RunArchive.HistoricalId(config.RulesVersion, state.Seed, hash);
                if (!byId.ContainsKey(id)) byId[id] = MakeSummary(state, config, loaded.Rival != null, id, null);
            }
            return byId.Values.OrderByDescending(item => item.FinishedAt).ToList();
        }

        private static RunSummary MakeSummary(GameState state, GameConfig config, bool rival, string runId, string timestamp)
        {
            var summary = new RunSummary {
                RunId = runId, Ruleset = config.RulesVersion, PresetId = config.PresetId, Mode = rival ? "rival" : "solo",
                Result = state.Outcome == Outcome.Won ? "won" : "lost",
                ReasonCode = state.Outcome == Outcome.LostDeadline ? "deadline" : state.Outcome == Outcome.LostInsolvency ? "insolvency" : null,
                LastTick = state.TerminalTick > 0 ? state.TerminalTick : state.Tick, DayTicks = config.DayTicks,
                Cash = state.Cash, Seed = state.Seed, FinishedAt = timestamp, Scenario = config.PresetId
            };
            foreach (string difficulty in new[] { "easy", "normal", "hard" })
                if (config.PresetId.Contains("-" + difficulty + "-")) summary.Difficulty = difficulty;

            if (state.Industry != null)
            {
                var delivered = state.Industry.Sales.Where(sale => sale.Delivered > 0).ToArray();
                summary.Delivery = delivered.GroupBy(sale => sale.Resource.ToString())
                    .ToDictionary(group => group.Key, group => group.Sum(sale => sale.Delivered));
                summary.DeliveryRevenue = delivered.Sum(sale => sale.Amount * sale.Delivered / sale.Quantity);
            }
            else if (state.Delivered > 0)
                summary.Delivery = new Dictionary<string, long> { ["Steel"] = state.Delivered };

            return summary;
        }
    }
}
