using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
        private string statisticsDays = "", statisticsOutcome = "", statisticsQuery = "";
        private readonly Dictionary<string,string> statisticsFilters = new Dictionary<string,string>();

        private async void RankedPlayerStatistics()
        {
            var panel = Panel(L.Text("leaderboard.regularStats"), true);
            var token = BeginContentOperation();
            var status = ui.Label(panel, L.Text("online.loading"), 15, UiTheme.Muted);
            try
            {
                if (rankedPlayer == null || !await OpenLeaderboardAccess(panel, status, token)) return;
                var data = await Private<StatisticsView>("GET", "profiles/" + rankedPlayer.ProfileId + "/statistics", null, token);
                if (token.IsCancellationRequested) return;
                status.text = L.Text("leaderboard.summaries");
                ui.Label(panel, L.Text("online.contractCount", data.Contracts), 16);
                foreach (var row in data.Items ?? Array.Empty<RunRow>()) RunCard(panel, row.Summary, row.EffectiveLocalDate);
                CompleteMenuContent(panel);
            }
            catch (Exception error) { RankedError(panel, status, token, error); }
        }

        private async void StatisticsPanel()
        {
            var panel = Panel(L.Text("online.statistics"), true);
            var token = BeginContentOperation();
            var status = ui.Label(panel, L.Text("online.loading"), 15, UiTheme.Muted);
            try
            {
                var archive = await Task.Run(() => host.Runs.Read(), token);
                if (token.IsCancellationRequested) return;
                status.text = L.Text("online.contractCount", archive.Count);
                foreach (var summary in archive.Take(20))
                    RunCard(panel, summary);
                if (!Accounts.SignedIn)
                {
                    ui.Label(panel, L.Text("online.signInAgain"), 15, UiTheme.Muted);
                    return;
                }
                ui.Button(panel, L.Text("online.importPreview"), () => Show("statisticsImport"), icon: UiIcon.Add);
                DrawStatisticsFilters(panel, token);
                CompleteMenuContent(panel);
            }
            catch (Exception error) { AccountError(status, token, error); }
        }

        private async void StatisticsImport()
        {
            var panel = Panel(L.Text("online.importPreview"), true);
            var token = BeginContentOperation();
            var status = ui.Label(panel, L.Text("online.loading"), 15, UiTheme.Muted);
            try
            {
                var rows = await host.HistoricalRuns();
                if (token.IsCancellationRequested) return;
                status.text = L.Text("online.contractCount", rows.Count);
                if (rows.Count == 0) return;
                ui.Label(panel, L.Text("online.statsConsent"), 15, UiTheme.Muted);
                ui.Button(panel, L.Text("online.sendStatistics"), () => RunAccount(status, token, async () => {
                    int sent = 0;
                    foreach (var run in rows)
                    {
                        await Private<object>("POST", "me/statistics/runs", new {
                            runId = run.RunId, summaryVersion = run.SummaryVersion, consentVersion = 1,
                            ruleset = run.Ruleset, presetId = run.PresetId, scenario = run.Scenario, mode = run.Mode, result = run.Result,
                            reasonCode = run.ReasonCode, finishedAt = run.FinishedAt, lastTick = run.LastTick, dayTicks = run.DayTicks,
                            seed = run.Seed, cash = run.Cash, deliveryRevenue = run.DeliveryRevenue, delivery = run.Delivery, difficulty = run.Difficulty,
                            displayName = run.DisplayName
                        }, token);
                        if (token.IsCancellationRequested) return;
                        status.text = L.Text("online.uploadCount", ++sent, rows.Count);
                    }
                }), icon: UiIcon.Check);
                foreach (var summary in rows.Take(100)) RunCard(panel, summary);
                CompleteMenuContent(panel);
            }
            catch (Exception error) { AccountError(status, token, error); }
        }

        private void DrawStatisticsFilters(RectTransform panel, CancellationToken token)
        {
            var filters = ui.Card(panel);
            string[] days = { "", "7", "30", "90" };
            ui.Dropdown(filters, new[] { L.Text("online.allTime"), "7", "30", "90" }, Array.IndexOf(days, statisticsDays), i => statisticsDays = days[i]);
            string[] outcomes = { "", "won", "lost" };
            ui.Dropdown(filters, new[] { L.Text("online.allResults"), L.Text("online.won"), L.Text("online.lost") },
                Array.IndexOf(outcomes, statisticsOutcome), i => statisticsOutcome = outcomes[i]);
            var from = FilterField("from","online.statsFrom",10);
            var to = FilterField("to","online.statsTo",10);
            var scenario = FilterField("scenario","online.statsScenario",64);
            string[] levels = { "", "easy", "normal", "hard" };
            var level = ui.Dropdown(filters, new[] { L.Text("online.statsAllLevels"), L.Text("industry.difficulty.Easy"),
                L.Text("industry.difficulty.Normal"), L.Text("industry.difficulty.Hard") }, Index("difficulty",levels), i=>statisticsFilters["difficulty"]=levels[i]);
            string[] modes = { "", "solo", "rival" };
            var mode = ui.Dropdown(filters, new[] { L.Text("online.statsAllModes"), L.Text("online.statsSolo"),
                L.Text("online.statsRival") }, Index("mode",modes),i=>statisticsFilters["mode"]=modes[i]);
            string[] cargoes = { "", "Boards", "Steel", "IronOre", "Coal", "Food", "HouseholdGoods", "Timber",
                "CrudeOil", "PetroleumProducts", "MachineParts", "Furniture", "IndustrialChemicals" };
            var cargo = ui.Dropdown(filters, cargoes.Select(item => item == "" ? L.Text("online.statsAllCargo") :
                L.Text("resource." + item)).ToArray(),Index("cargo",cargoes),i=>statisticsFilters["cargo"]=cargoes[i]);
            var grouping = ui.Dropdown(filters, new[] { L.Text("online.statsByDay"), L.Text("online.statsByWeek") },
                Filter("interval")=="week"?1:0,i=>statisticsFilters["interval"]=i==1?"week":"day");
            var query = ui.Input(filters, statisticsQuery, L.Text("online.search"), 80);
            query.onValueChanged.AddListener(value=>statisticsQuery=value);
            var zone = FilterField("timezone","online.zoneInput",60,StatisticsZone());
            var server = ui.Column(panel, 8, 0);
            var status = ui.Label(filters, "", 15, UiTheme.Muted);
            int requestNumber = 0;
            Action search = () => {
                statisticsQuery = query.text;
                var input = new Dictionary<string, string> {
                    ["timezone"] = zone.text.Trim(), ["q"] = statisticsQuery, ["days"] = statisticsDays,
                    ["outcome"] = statisticsOutcome, ["from"] = from.text.Trim(), ["to"] = to.text.Trim(),
                    ["scenario"] = scenario.text.Trim(), ["difficulty"] = levels[level.value],
                    ["mode"] = modes[mode.value], ["cargo"] = cargoes[cargo.value], ["interval"] = grouping.value == 1 ? "week" : "day"
                };
                string parameters = string.Join("&", input.Where(pair => !string.IsNullOrEmpty(pair.Value))
                    .Select(pair => pair.Key + "=" + Uri.EscapeDataString(pair.Value)));
                Fetch(parameters);
            };
            ui.Button(filters, L.Text("online.search"), search, icon: UiIcon.Help);
            ui.Button(filters, L.Text("online.statsReset"), () => {
                statisticsDays = statisticsOutcome = statisticsQuery = "";
                statisticsFilters.Clear();
                ReloadPage();
            }, icon: UiIcon.Undo);
            search();

            string Filter(string key,string defaultValue="")=>statisticsFilters.TryGetValue(key,out var value)?value:defaultValue;
            int Index(string key,string[] options)=>Math.Max(0,Array.IndexOf(options,Filter(key)));
            TMP_InputField FilterField(string key,string label,int max,string defaultValue="")
            {
                var field=ui.Input(filters,Filter(key,defaultValue),L.Text(label),max);
                field.name="statistics."+key;
                field.onValueChanged.AddListener(value=>statisticsFilters[key]=value);
                return field;
            }

            void Fetch(string filtersQuery, string cursor = null, string snapshot = null)
            {
                int current = ++requestNumber;
                string parameters = filtersQuery;
                if (snapshot != null) parameters += "&asOf=" + Uri.EscapeDataString(snapshot);
                if (cursor != null) parameters += "&cursor=" + Uri.EscapeDataString(cursor);
                RunAccount(status, token, async () => {
                    var data = await Private<StatisticsView>("GET", "me/statistics?" + parameters, null, token);
                    if (token.IsCancellationRequested || current != requestNumber) return;
                    Clear(server);
                    ui.Heading(server, L.Text("online.contractCount", data.Contracts), 19);
                    ui.Label(server, L.Text("online.winRate", data.WinRate?.ToString("P0") ?? L.Text("online.noData")), 16);
                    ui.Label(server, L.Text("online.statsZone", data.Timezone), 14, UiTheme.Muted);
                    ui.Label(server, L.Text("online.medianTicks", data.MedianTicks?.ToString("N0") ?? L.Text("online.noData")), 15);
                    ui.Label(server, L.Text("online.medianDays", data.MedianDays?.ToString("N1") ?? L.Text("online.noData")), 15);
                    long maximum = data.Outcomes.Length == 0 ? 1 : Math.Max(1L, data.Outcomes.Max(row => row.Won + row.Lost + row.Unknown));
                    foreach (var period in data.Outcomes)
                    {
                        var card = ui.Card(server);
                        PlainLabel(card, period.Period, 15, UiTheme.Text);
                        ui.Label(card, L.Text("online.statsWon", period.Won), 14);
                        ui.Progress(card, period.Won / (float)maximum, UiTheme.OutcomeWin);
                        ui.Label(card, L.Text("online.statsLost", period.Lost), 14);
                        ui.Progress(card, period.Lost / (float)maximum, UiTheme.OutcomeLoss);
                        if (period.Unknown > 0) ui.Label(card, L.Text("online.statsUnknown", period.Unknown), 14);
                    }
                    if (data.Delivery?.Length > 0) ui.Heading(server, L.Text("online.deliveries"), 18);
                    foreach (var series in data.Delivery ?? Array.Empty<DeliveryMetric>())
                    {
                        if (!Enum.TryParse<VectorLogistics.Core.Resource>(series.Kind, out var resource) ||
                            !Enum.IsDefined(typeof(VectorLogistics.Core.Resource), resource)) continue;
                        ui.Label(server, L.Text("online.deliverySeries", L.Text("resource." + resource), series.Quantity), 15);
                    }
                    if (data.Finance?.Length > 0) ui.Heading(server, L.Text("online.finances"), 18);
                    foreach (var series in data.Finance ?? Array.Empty<FinanceMetric>())
                    {
                        ui.Label(server, L.Text("online.financeSeries", series.Ruleset,
                            series.AverageCash.HasValue ? L.Money((long)Math.Round(series.AverageCash.Value)) : L.Text("online.noData"),
                            series.DeliveryRevenue.HasValue ? L.Money(series.DeliveryRevenue.Value) : L.Text("online.noData")), 15);
                    }
                    foreach (var row in data.Items ?? Array.Empty<RunRow>())
                        RunCard(server, row.Summary, row.EffectiveLocalDate);
                    if (!string.IsNullOrEmpty(data.NextCursor))
                        ui.Button(server, L.Text("online.next"), () => Fetch(filtersQuery, data.NextCursor, data.AsOf), icon: UiIcon.Down);
                    if (cursor != null)
                        ui.Button(server, L.Text("online.first"), () => Fetch(filtersQuery, snapshot: data.AsOf), icon: UiIcon.Up);
                });
            }
        }

        private string StatisticsZone()
        {
            string zone = TimeZoneInfo.Local.Id;
            return zone.Contains("/") || zone == "UTC" ? zone : "UTC";
        }

        private void RunCard(RectTransform panel, RunSummary summary, string localDate = null)
        {
            var card = ui.Card(panel);
            PlainLabel(card, summary.DisplayName ?? summary.PresetId, 17, UiTheme.Text);
            ui.Label(card, L.Text("online.runRow",
                L.Text(summary.Result == "won" ? "online.won" : summary.Result == "lost" ? "online.lost" : "online.noData"),
                summary.LastTick, summary.Cash.HasValue ? L.Money(summary.Cash.Value) : L.Text("online.noData")), 15);
            string days = summary.DayTicks.GetValueOrDefault() > 0
                ? (summary.LastTick / (double)summary.DayTicks.Value).ToString("N1") : L.Text("online.noData");
            ui.Label(card, L.Text("online.runDays", days), 14, UiTheme.Muted);
            if (DateTime.TryParseExact(localDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                ui.Label(card, L.Text("online.runDate", date.ToString("d", CultureInfo.GetCultureInfo(L.Language))), 14, UiTheme.Muted);
        }
    }
}
