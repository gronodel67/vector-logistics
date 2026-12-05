using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
#if VL_LEADERBOARD_BUILD || UNITY_EDITOR
        private const bool RankedBuild = true;
#else
        private const bool RankedBuild = false;
#endif
        private static readonly string[] RankedLevels = { "Easy", "Normal", "Hard" };
        private static readonly string[] RankedProducts = { "MachineParts", "Furniture", "IndustrialChemicals" };
        private string rankedView = "top", rankedSection = "ranked", rankedCursor, rankedLoginReturn;
        private string rankedFocus;
        private int rankedLevel = 1;
        private LeaderboardPlayer rankedPlayer;
        private bool rankedBusy;
        private bool RankedNavigation => RankedBuild && Accounts.Configured;
        private string RankedDifficulty => RankedLevels[rankedLevel].ToLowerInvariant();
        internal string RankedOwner => RankedNavigation && Accounts.SignedIn && account?.Verified == true &&
            Guid.TryParseExact(account.Profile?.Id, "D", out var profile)
            ? Accounts.Scope + "-" + profile.ToString("N") : null;

        private async Task<bool> OpenLeaderboardAccess(RectTransform panel, TMP_Text status, CancellationToken token)
        {
            if (!RankedNavigation) { status.text = L.Text("leaderboard.disabled"); return false; }
            var capabilities = await Accounts.Public<RankedCapabilities>("GET", "capabilities", null, L.Language, token);
            if (token.IsCancellationRequested) return false;
            if (capabilities?.Features == null || !capabilities.Features.TryGetValue("leaderboard", out var active) || !active)
            {
                status.text = L.Text("leaderboard.disabled");
                return false;
            }
            if (RankedOwner != null) return true;
            status.text = account?.Verified == false ? L.Text("online.verifyNotice") : L.Text("online.signInAgain");
            ui.Button(panel, L.Text(account?.Verified == false ? "online.verifyNotice" : "online.login"), () =>
            {
                rankedLoginReturn = page;
                Show("profile");
            }, icon: UiIcon.Worker);
            return false;
        }

        private Button RankedFilters(RectTransform panel, bool tabs)
        {
            Button active = null;
            if (tabs)
            {
                var row = ui.Row(panel);
                foreach (string view in new[] { "top", "friends", "global" })
                {
                    var tab = ui.Button(row, L.Text("leaderboard." + view), () =>
                    {
                        rankedView = view;
                        rankedSection = "ranked";
                        rankedCursor = null;
                        ReloadPage();
                    }, accent: rankedView == view, icon: UiIcon.Ledger);
                    if (rankedView == view) active = tab;
                }
            }
            ui.Label(panel, L.Text("industry.difficulty"), 14, UiTheme.Muted);
            ui.Dropdown(panel, RankedLevels.Select(level => L.Text("industry.difficulty." + level)).ToArray(), rankedLevel,
                value => { rankedLevel = value; rankedCursor = null; ReloadPage(); });
            return active;
        }

        private async void LeaderboardPanel()
        {
            var panel = Panel(L.Text("leaderboard.title"), true);
            var tab = RankedFilters(panel, true);
            if (rankedView == "friends")
            {
                var sections = ui.Row(panel);
                foreach (string section in new[] { "ranked", "unranked" })
                    ui.Button(sections, L.Text(section == "ranked" ? "leaderboard.section_ranked" : "leaderboard.section_unranked"), () =>
                    {
                        rankedSection = section;
                        rankedCursor = null;
                        ReloadPage();
                    }, accent: rankedSection == section);
            }
            var token = BeginContentOperation();
            var status = ui.Label(panel, L.Text("online.loading"), 15, UiTheme.Muted);
            try
            {
                if (!await OpenLeaderboardAccess(panel, status, token)) return;
                string path = "leaderboard?difficulty=" + RankedDifficulty + "&view=" + rankedView + "&section=" + rankedSection;
                LeaderboardPage result;
                try
                {
                    result = await Private<LeaderboardPage>("GET", path + (rankedCursor == null ? "" : "&cursor=" + Uri.EscapeDataString(rankedCursor)), null, token);
                    if (!token.IsCancellationRequested) status.text = "";
                }
                catch (OnlineApiException error) when (error.Code == "cursor_stale")
                {
                    if (token.IsCancellationRequested) return;
                    rankedCursor = null;
                    result = await Private<LeaderboardPage>("GET", path, null, token);
                    if (!token.IsCancellationRequested) status.text = L.Text("leaderboard.updated");
                }
                if (token.IsCancellationRequested) return;
                if (result?.Rows == null || result.Me == null || result.DayTicks <= 0) throw new InvalidOperationException("Bad leaderboard reply.");
                var card = ui.Card(panel);
                ui.Heading(card, L.Text("leaderboard.mine"), 20);
                if (result.Me.GlobalRank.HasValue)
                {
                    ui.Label(card, L.Text("leaderboard.position", Number(result.Me.GlobalRank), Number(result.TotalRanked)));
                    if (rankedView != "global") ui.Button(card, L.Text("leaderboard.findMe"), () =>
                    {
                        rankedView = "global";
                        rankedCursor = null;
                        rankedFocus = account.Profile.Id;
                        ReloadPage();
                    }, icon: UiIcon.Worker);
                }
                else
                {
                    ui.Label(card, L.Text(RankedStateKey(result.Me.State)));
                    if (result.Me.State == "visibility_restricted") ui.Button(card, L.Text("leaderboard.visibility"), () =>
                    {
                        profileTab = "profileSettings";
                        Show("profile");
                    }, icon: UiIcon.Settings);
                    if (rankedView == "global") ui.Button(card, L.Text("leaderboard.top"), () =>
                    {
                        rankedView = "top"; rankedCursor = null; ReloadPage();
                    }, icon: UiIcon.Ledger);
                }
                if (result.Me.Metrics != null) ui.Label(card, RankedSummary(result.Me.Metrics, result.DayTicks), 14);
                if (result.Rows.Length == 0) ui.Label(panel, L.Text("leaderboard.empty"), 16);
                else if (!CompactMenu) RankedHeader(panel);
                Button requested = null;
                foreach (var row in result.Rows)
                {
                    var control = RankedRow(panel, row, result.DayTicks, token);
                    if (row.ProfileId == rankedFocus) requested = control;
                }
                var paging = ui.Row(panel);
                if (result.PreviousCursor != null) ui.Button(paging, L.Text("leaderboard.previous"), () =>
                { rankedCursor = result.PreviousCursor; ReloadPage(); }, icon: UiIcon.Up);
                if (result.NextCursor != null) ui.Button(paging, L.Text("leaderboard.next"), () =>
                { rankedCursor = result.NextCursor; ReloadPage(); }, icon: UiIcon.Down);
                if (rankedView == "friends") ui.Button(panel, L.Text("leaderboard.findFriends"), () =>
                {
                    profileTab = "friends";
                    Show("profile");
                }, icon: UiIcon.Worker);
                ui.Button(panel, L.Text("leaderboard.challenges"), () => Show("rankedContracts"), icon: UiIcon.Contract);
                ui.Button(panel, L.Text("leaderboard.participation"), () => Show("rankedConsent"), icon: UiIcon.Info);
                ui.Help(panel, L.Text("leaderboard.rules"));
                CompleteMenuContent(panel);
                if (rankedFocus != null) (requested ?? tab)?.Select();
                rankedFocus = null;
            }
            catch (Exception error) { RankedError(panel, status, token, error); }
        }

        private Button RankedRow(RectTransform panel, LeaderboardPlayer row, int dayTicks, CancellationToken token)
        {
            var card = ui.Card(panel, 6);
            var line = ui.Row(card);
            var rank = rankedView == "friends" ? row.FriendsRank : row.GlobalRank;
            RankedCell(line, Number(rank), 70, true);
            var player = ui.Button(line, row.DisplayName + (row.IsMe ? " · " + L.Text("leaderboard.you") : ""), () =>
            {
                rankedPlayer = row;
                rankedFocus = row.ProfileId;
                Show("rankedProfile");
            }, accent: row.IsMe, icon: RankedAvatarIcon(row.Avatar));
            player.GetComponentInChildren<TMP_Text>().richText = false;
            player.GetComponent<ScrollFocus>().SemanticId = "ranked.player." + row.ProfileId;
            if (row.AvatarKey != null) LoadRankedAvatar(player.GetComponentsInChildren<Image>().Last(), row, token, 32);
            if (CompactMenu)
                ui.Label(card, RankedSummary(row.Metrics, dayTicks), 14, UiTheme.Muted);
            else
            {
                RankedCell(line, Number(row.Metrics?.Wins), 100, true);
                RankedCell(line, Number(row.Metrics?.DeliveredUnits), 130, true);
                var time = RankedCell(line, RankedDays(row.Metrics?.BestTicks, dayTicks), 148, true);
                if (row.Metrics != null) ui.Tip(time, L.Text("leaderboard.ticks", Number(row.Metrics.BestTicks)));
            }
            return player;
        }

        private void RankedHeader(RectTransform panel)
        {
            var row = ui.Row(panel);
            RankedCell(row, L.Text(rankedView == "friends" ? "leaderboard.friendRank" : "leaderboard.rank"), 70);
            ui.Label(row, L.Text("leaderboard.player"), 14).GetComponent<LayoutElement>().flexibleWidth = 1;
            RankedCell(row, L.Text("leaderboard.wins"), 100, true);
            ui.Tip(RankedCell(row, L.Text("leaderboard.delivered"), 130, true), L.Text("leaderboard.units"));
            RankedCell(row, L.Text("leaderboard.best"), 148, true);
        }

        private TMP_Text RankedCell(Transform parent, string value, float width, bool right = false)
        {
            var label = ui.Label(parent, value, 14);
            label.GetComponent<LayoutElement>().preferredWidth = width;
            label.alignment = right ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
            return label;
        }

        private async void RankedProfilePanel()
        {
            var panel = Panel(L.Text("leaderboard.stats"), true);
            var status = ui.Label(panel, L.Text("online.loading"), 15, UiTheme.Muted);
            var token = BeginContentOperation();
            try
            {
                if (rankedPlayer == null || !await OpenLeaderboardAccess(panel, status, token)) return;
                var profile = await Private<LeaderboardProfile>("GET", "leaderboard/players/" + rankedPlayer.ProfileId + "?difficulty=" + RankedDifficulty, null, token);
                if (token.IsCancellationRequested) return;
                status.text = "";
                var player = profile.Player;
                var header = ui.Row(ui.Card(panel));
                var avatar = ui.Icon(header, RankedAvatarIcon(player.Avatar), 64, UiTheme.Accent);
                if (player.AvatarKey != null) LoadRankedAvatar(avatar, player, token, 64);
                var identity = ui.Column(header, 3, 0);
                identity.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                PlainLabel(identity, player.DisplayName, 26, UiTheme.Text);
                PlainLabel(identity, "@" + player.Handle + " · " + L.Text("industry.difficulty." + RankedLevels[rankedLevel]), 16, UiTheme.Muted);
                if (profile.Metrics == null) ui.Label(panel, L.Text("leaderboard.section_unranked"));
                else
                {
                    var metrics = profile.Metrics;
                    var card = ui.Card(panel);
                    ui.Label(card, L.Text("leaderboard.rank") + "  " + Number(player.GlobalRank));
                    ui.Label(card, RankedSummary(metrics, profile.DayTicks));
                    foreach (string product in RankedProducts)
                        ui.Label(card, L.Text("resource." + product) + "  " + Number(metrics.DeliveriesByProduct[product]));
                    ui.Label(card, L.Text("leaderboard.revenue") + "  " + L.Wage(metrics.DeliveryRevenue));
                }
                ui.Button(panel, L.Text("online.profile"), () => { viewHandle = player.Handle; Show("profileView"); }, icon: UiIcon.Worker);
                if (profile.CanSeeStatistics) ui.Button(panel, L.Text("leaderboard.regularStats"), () => Show("rankedPlayerStatistics"), icon: UiIcon.Ledger);
                CompleteMenuContent(panel);
            }
            catch (Exception error) { RankedError(panel, status, token, error); }
        }

        private async void RankedConsentPanel()
        {
            var panel = Panel(L.Text("leaderboard.participation"), true);
            var token = BeginContentOperation();
            var status = ui.Label(panel, L.Text("online.loading"), 15, UiTheme.Muted);
            try
            {
                if (!await OpenLeaderboardAccess(panel, status, token)) return;
                var consent = await Private<LeaderboardParticipation>("GET", "me/leaderboard/participation", null, token);
                if (token.IsCancellationRequested) return;
                status.text = L.Text(RankedStateKey(consent.State));
                ui.Label(panel, L.Text("leaderboard.consent"), 16);
                if (consent.State == "banned" && !consent.Enabled) return;
                ui.Button(panel, L.Text(consent.Enabled ? "leaderboard.leave" : "leaderboard.join"), () => RankedAction(panel, status, token, async () =>
                {
                    string owner = RankedOwner;
                    await Private<LeaderboardParticipation>("PUT", "me/leaderboard/participation",
                        new { enabled = !consent.Enabled, consentVersion = consent.ConsentVersion }, token);
                    if (!token.IsCancellationRequested)
                    {
                        if (consent.Enabled) host.RevokeRankedConsent(owner);
                        rankedCursor = null;
                        Close();
                    }
                }), icon: UiIcon.Check);
            }
            catch (Exception error) { RankedError(panel, status, token, error); }
        }

        private async void RankedContractsPanel()
        {
            var panel = Panel(L.Text("leaderboard.contract"), true);
            RankedFilters(panel, false);
            var token = BeginContentOperation();
            var status = ui.Label(panel, L.Text("online.loading"), 15, UiTheme.Muted);
            try
            {
                if (!await OpenLeaderboardAccess(panel, status, token)) return;
                var data = await Private<LeaderboardCatalog>("GET", "leaderboard/challenges?difficulty=" + RankedDifficulty, null, token);
                if (token.IsCancellationRequested) return;
                if (data.Participation.State == "banned")
                {
                    status.text = L.Text("leaderboard.banned");
                    return;
                }
                status.text = "";
                if (!data.Participation.Enabled)
                    ui.Button(panel, L.Text("leaderboard.join"), () => Show("rankedConsent"), icon: UiIcon.Check);
                var offers = data.Challenges.GroupBy(item => item.Product)
                    .SelectMany(group => group.Select((item, index) => (item, number: index + 1)));
                foreach (var (item, number) in offers)
                {
                    var card = ui.Card(panel);
                    ui.Heading(card, L.Text("leaderboard.challenge", L.Text("resource." + item.Product), number));
                    ui.Label(card, L.Text("leaderboard.challengeDetails", Number(item.Quantity), RankedDays(item.DeadlineTicks, data.DayTicks),
                        RankedDays(item.BestTicks, data.DayTicks)), 15);
                    if (item.BestTicks.HasValue) ui.Label(card, L.Text("leaderboard.completed"), 14, UiTheme.Muted);
                    if (!data.Participation.Enabled) continue;
                    ui.Button(card, L.Text("leaderboard.start"), () =>
                    {
                        if (rankedBusy) return;
                        if (data.IssuedAttemptId == null && (host.Simulation == null || host.State.Outcome != Core.Outcome.Running))
                        {
                            Issue(item.ChallengeId);
                            return;
                        }
                        var confirmation = ui.Card(card);
                        ui.Label(confirmation, L.Text("leaderboard.replace"), 15);
                        ui.Button(confirmation, L.Text("action.cancel"), () => UnityEngine.Object.Destroy(confirmation.gameObject));
                        ui.Button(confirmation, L.Text("leaderboard.start"), () => Issue(item.ChallengeId), icon: UiIcon.Check);
                    }, icon: UiIcon.Play).name = item.ChallengeId;
                }
                foreach (string pending in host.PendingRankedAttempts(RankedOwner))
                    RankedSubmissionButton(panel, status, token, pending);
                CompleteMenuContent(panel);

                void Issue(string challengeId) => RankedAction(panel, status, token, async () =>
                {
                    string owner = RankedOwner;
                    var permit = await Private<LeaderboardAttempt>("POST", "me/leaderboard/attempts", new {
                        challengeId, replaceAttemptId = data.IssuedAttemptId
                    }, token);
                    if (!token.IsCancellationRequested && owner == RankedOwner) host.StartRankedContract(permit, owner);
                });
            }
            catch (Exception error) { RankedError(panel, status, token, error); }
        }

        private void RankedOutcome(Transform parent)
        {
            if (!RankedBuild || !host.HasRankedResult || RankedOwner == null) return;
            var panel = ui.Card(parent);
            var token = BeginContentOperation();
            ui.Heading(panel, L.Text("leaderboard.contract"), 18);
            var status = ui.Label(panel, L.Text("leaderboard.localResult"), 14, UiTheme.Muted);
            RankedSubmissionButton(panel, status, token);
        }

        private void RankedSubmissionButton(RectTransform panel, TMP_Text status, CancellationToken token, string attemptId = null)
        {
            Button button = null;
            button = ui.Button(panel, L.Text(attemptId == null ? "leaderboard.send" : "leaderboard.pending"), () =>
                RankedAction(panel, status, token, async () =>
            {
                status.text = L.Text("leaderboard.sending");
                var attempt = await host.SendRankedResult(Accounts, RankedOwner, attemptId, token);
                if (token.IsCancellationRequested) return;
                status.text = L.Text("leaderboard.attempt." + attempt.State);
                attemptId = attempt.AttemptId;
                button.interactable = attempt.State == "queued" || attempt.State == "verifying" || attempt.State == "retryable";
                if (button.interactable)
                {
                    string check = L.Text("online.check");
                    button.GetComponentInChildren<TMP_Text>().text = check;
                    button.GetComponent<UiTip>().Text = check;
                }
            }), icon: attemptId == null ? UiIcon.Check : UiIcon.Undo);
        }

        private async void RankedAction(RectTransform panel, TMP_Text status, CancellationToken token, Func<Task> action)
        {
            if (rankedBusy || token.IsCancellationRequested || RankedOwner == null) return;
            rankedBusy = true;
            try { await action(); }
            catch (Exception error) { RankedError(panel, status, token, error); }
            finally { rankedBusy = false; }
        }

        private async void RankedError(RectTransform panel, TMP_Text status, CancellationToken token, Exception error)
        {
            if (token.IsCancellationRequested || status == null) return;
            string key = error is OnlineApiException api ? api.Code switch {
                "feature_unavailable" => "leaderboard.disabled", "worker_unavailable" => "leaderboard.attempt.retryable",
                "verification_required" => "online.verifyNotice", "sign_in_required" => "online.signInAgain",
                "not_found" => "leaderboard.profileUnavailable", "rate_limited" => "online.rateLimited",
                "attempt_expired" => "leaderboard.attempt.expired", "consent_required" => "leaderboard.opted_out",
                "leaderboard_banned" => "leaderboard.banned",
                "attempt_conflict" => "leaderboard.updated", "replay_conflict" => "leaderboard.attempt.rejected",
                _ => "leaderboard.network"
            } : "leaderboard.network";
            if (!Accounts.SignedIn)
            {
                account = null;
                rankedPlayer = null;
                rankedFocus = null;
                host.ClearRankedContract();
            }
            status.text = L.Text(key);
            if (error is OnlineApiException limited && limited.Status == 429)
            {
                var retry = limited.RetryAfter ?? TimeSpan.FromMinutes(1);
                if (retry > TimeSpan.Zero)
                {
                    if (retry > TimeSpan.FromHours(1)) return;
                    try { await Task.Delay(retry, token); }
                    catch (OperationCanceledException) { return; }
                }
                if (token.IsCancellationRequested || panel == null || page == "outcome") return;
                ui.Button(panel, L.Text("online.check"), ReloadPage, icon: UiIcon.Undo);
                return;
            }
            if (page != "outcome") ui.Button(panel, L.Text("online.check"), ReloadPage, icon: UiIcon.Undo);
        }

        private async void LoadRankedAvatar(Image target, LeaderboardPlayer row, CancellationToken token, float size)
        {
            try
            {
                var data = await Accounts.LeaderboardAvatar(row.ProfileId, row.AvatarKey, L.Language, token);
                if (token.IsCancellationRequested || target == null) return;
                target.gameObject.AddComponent<LeaderboardAvatarTexture>().Apply(target, data, size);
            }
            catch (Exception error) when (error is System.IO.IOException || error is System.Net.Http.HttpRequestException || error is OperationCanceledException) { }
        }

        private static UiIcon RankedAvatarIcon(int avatar)
        {
            UiIcon[] icons = { UiIcon.Worker, UiIcon.Truck, UiIcon.Steel, UiIcon.Warehouse, UiIcon.Gate, UiIcon.Coal, UiIcon.Boards, UiIcon.Contract };
            return icons[Mathf.Clamp(avatar, 0, icons.Length - 1)];
        }

        private string Number(long? value) => value.HasValue ? value.Value.ToString("N0", RankedCulture) : "—";
        private CultureInfo RankedCulture => CultureInfo.GetCultureInfo(L.Language == "ru" ? "ru-RU" : "en-US");
        private string RankedDays(long? ticks, int dayTicks) => ticks.HasValue && dayTicks > 0
            ? L.Text("leaderboard.days", Math.Round((decimal)ticks.Value / dayTicks, 1, MidpointRounding.AwayFromZero).ToString("N1", RankedCulture)) : "—";
        private string RankedSummary(LeaderboardMetrics metrics, int days) => L.Text("leaderboard.line",
            Number(metrics?.Wins), Number(metrics?.DeliveredUnits), RankedDays(metrics?.BestTicks, days));
        private static string RankedStateKey(string state) => state switch {
            "opted_out" => "leaderboard.opted_out", "visibility_restricted" => "leaderboard.visibility_restricted",
            "banned" => "leaderboard.banned",
            "ranked" => "leaderboard.section_ranked", _ => "leaderboard.unranked"
        };
        private sealed class RankedCapabilities { public Dictionary<string, bool> Features; }
    }

    internal sealed class LeaderboardAvatarTexture : MonoBehaviour
    {
        private Texture2D texture;
        private Sprite sprite;

        public void Apply(Image target, byte[] bytes, float size)
        {
            texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!texture.LoadImage(bytes, true)) return;
            sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f));
            target.sprite = sprite;
            target.color = Color.white;
            if (target.GetComponent<LayoutElement>().ignoreLayout) target.rectTransform.sizeDelta = new Vector2(size, size);
        }

        private void OnDestroy()
        {
            if (sprite != null) Destroy(sprite);
            if (texture != null) Destroy(texture);
        }
    }
}
