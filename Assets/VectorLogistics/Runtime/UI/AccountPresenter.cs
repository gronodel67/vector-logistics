using System;
using System.IO;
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
        private GameAccountClient accounts;
        private AccountView account;
        private string accountForm = "login";
        private string profileTab = "wall";
        private string viewHandle;
        private string friendState = "accepted", friendQuery = "";
        private bool accountBusy;

        private GameAccountClient Accounts => accounts ??= new GameAccountClient(GameAccountClient.ConfiguredUrl);

        private async void ProfilePanel()
        {
            var panel = Panel(L.Text("online.profile"), true);
            var token = BeginContentOperation();
            ui.Button(panel, L.Text("online.statistics"), () => Show("statistics"), icon: UiIcon.Ledger);
            if (RankedNavigation) ui.Button(panel, L.Text("leaderboard.title"), () => Show("leaderboard"), icon: UiIcon.Contract);
            var status = ui.Label(panel, "", 15, UiTheme.Muted);
            if (!Accounts.Configured)
            {
                status.text = L.Text("online.offline");
                ShowConnection(false);
                return;
            }
            if (!Accounts.SignedIn)
            {
                account = null;
                AccountForm(panel, status, token);
                return;
            }

            status.text=L.Text("online.loading");
            try
            {
                var current = await Private<AccountView>("GET", "me", null, token);
                if (token.IsCancellationRequested) return;
                account = current;
                ShowConnection(true);
                status.text="";
                if (!account.Verified)
                {
                    status.text = L.Text("online.verifyNotice");
                    ui.Button(panel, L.Text("online.check"), ReloadPage, icon: UiIcon.Check);
                    ui.Button(panel, L.Text("online.resend"), () => RunAccount(status, token, async () => {
                        await Private<object>("POST", "auth/verification/resend", null, token);
                        if (!token.IsCancellationRequested) status.text = L.Text("online.mailSent");
                    }), icon: UiIcon.Undo);
                    SignOutButton(panel);
                    return;
                }

                if (page=="profileView" && viewHandle != null)
                {
                    var other = await Private<PlayerProfile>("GET", "profiles/" + Uri.EscapeDataString(viewHandle), null, token);
                    if (token.IsCancellationRequested) return;
                    DrawPlayer(panel, other);
                    DrawWall(panel, status, token, other, other.CanWrite);
                    CompleteMenuContent(panel);
                    return;
                }

                var profile = account.Profile;
                if (profile == null) { SignOutButton(panel); return; }
                DrawPlayer(panel, profile);
                var tabs = MenuTabStrip(panel);
                foreach (string tab in new[] { "wall", "friends", "profileSettings" })
                {
                    string selected = tab;
                    var button=ui.Button(tabs,L.Text("online."+tab),()=>{
                        if(profileTab==selected)return;
                        profileTab=selected;ReloadPage();
                    });
                    FixWidth(button,148);
                    SetMenuAccent(button,selected==profileTab);
                }

                switch (profileTab)
                {
                    case "friends": DrawFriends(panel, status, token); break;
                    case "profileSettings": DrawProfileSettings(panel, status, token, profile); break;
                    default: DrawWall(panel, status, token, profile, true); break;
                }
                CompleteMenuContent(panel);
            }
            catch(Exception error){AccountError(status,token,error);}
        }

        private void AccountForm(RectTransform panel, TMP_Text status, CancellationToken token)
        {
            panel=ui.Card(panel,24);
            ui.Heading(panel,L.Text("online."+accountForm),24);
            var email = ui.Input(panel, "", L.Text("online.email"), 254);
            TMP_InputField password = null, handle = null, display = null, invite = null;
            if (accountForm != "forgot")
                password = PasswordInput(panel, accountForm == "login" ? "online.passwordOrGameCode" : "online.password");
            if (accountForm == "register")
            {
                handle = ui.Input(panel, "", L.Text("online.handle"), 24);
                display = ui.Input(panel, "", L.Text("online.displayName"), 32);
                invite = ui.Input(panel, "", L.Text("online.invite"), 160);
            }
            string form = accountForm;
            ui.Button(panel, L.Text("online." + form), () => RunAccount(status, token, async () => {
                switch (form)
                {
                    case "login":
                        string phrase = password.text;
                        password.text = "";
                        AccountView signedIn;
                        try
                        {
                            signedIn = await Accounts.SignIn(email.text.Trim(), phrase, Application.platform.ToString(), L.Language, token);
                        }
                        catch (OnlineApiException error) when (error.Code == "game_code_required")
                        {
                            if (!token.IsCancellationRequested)
                            {
                                if (password.placeholder is TMP_Text label) label.text = L.Text("online.gameCode");
                                status.text = L.Text("online.gameCodeRequired");
                                ShowConnection(true);
                                password.Select();
                            }
                            return;
                        }
                        catch (OnlineApiException error) when (error.Code == "invalid_credentials" && phrase.StartsWith("vl-game-", StringComparison.Ordinal))
                        {
                            if (!token.IsCancellationRequested) status.text = L.Text("online.gameCodeInvalid");
                            return;
                        }
                        if (!token.IsCancellationRequested)
                        {
                            account = signedIn;
                            ShowConnection(true);
                            if (rankedLoginReturn != null && account.Verified)
                            {
                                rankedLoginReturn = null;
                                Close();
                            }
                            else ReloadPage();
                        }
                        break;
                    case "register":
                        await Accounts.Public<object>("POST", "auth/register", new {
                            email = email.text.Trim(), password = password.text, handle = handle.text.Trim(),
                            displayName = display.text.Trim(), invite = invite.text.Trim()
                        }, L.Language, token);
                        if (!token.IsCancellationRequested)
                        {
                            password.text = "";
                            status.text = L.Text("online.mailSent");
                        }
                        break;
                    default:
                        await Accounts.Public<object>("POST", "auth/password/forgot", new { email = email.text.Trim() }, L.Language, token);
                        if (!token.IsCancellationRequested) status.text = L.Text("online.mailSent");
                        break;
                }
            }), icon: UiIcon.Check);
            if (form == "login" && Accounts.SecurityPage(L.Language) is Uri security)
                ui.Button(panel, L.Text("online.gameCodeLink"), () => Application.OpenURL(security.AbsoluteUri), icon: UiIcon.Worker);
            foreach (string option in new[] { "login", "register", "forgot" })
            {
                if (option == form) continue;
                string selected = option;
                ui.Button(panel, L.Text("online." + selected), () => { accountForm = selected; ReloadPage(); }, icon: UiIcon.Info);
            }
            ui.Button(panel,L.Text("online.playOffline"),()=>{if(host.Simulation==null)OpenMainTab("menu",true);else Close();},
                icon:UiIcon.Play);
        }

        private TMP_InputField PasswordInput(Transform panel, string key = "online.password")
        {
            var password = ui.Input(panel, "", L.Text(key), 128);
            password.contentType = TMP_InputField.ContentType.Password;
            return password;
        }

        private void SignOutButton(Transform panel)
        {
            ui.Button(panel, L.Text("online.logout"), async () => {
                assistantTurns.Clear(); history = null; cloudConflict = null;
                host.ClearRankedContract(); rankedPlayer = null; rankedCursor = rankedLoginReturn = rankedFocus = null;
                account = null; viewHandle = null; profileTab = "wall"; friendState = "accepted"; friendQuery=""; accountForm = "login";
                var logout = Accounts.SignOut(L.Language);
                ReloadPage();
                var scope = contentOperation?.Token;
                if (!await logout && scope.HasValue && !scope.Value.IsCancellationRequested)
                    Toast(L.Text("online.localLogout"));
            }, icon: UiIcon.Close);
        }

        private void DrawPlayer(RectTransform panel, PlayerProfile profile)
        {
            var card=ui.Card(panel,16);
            var row = ui.Row(card);
            UiIcon[] avatars = { UiIcon.Worker, UiIcon.Truck, UiIcon.Steel, UiIcon.Warehouse, UiIcon.Gate, UiIcon.Coal, UiIcon.Boards, UiIcon.Contract };
            ui.Icon(row, avatars[Mathf.Clamp(profile.Avatar, 0, avatars.Length - 1)], 36, UiTheme.Accent);
            PlainLabel(row, profile.DisplayName + "  @" + profile.Handle, 20, UiTheme.Text);
            if (!string.IsNullOrEmpty(profile.Bio)) PlainLabel(card, profile.Bio, 15, UiTheme.Muted);
        }

        private async void DrawWall(RectTransform panel, TMP_Text status, CancellationToken token, PlayerProfile profile, bool canPost)
        {
            string path = "profiles/" + profile.Id + "/comments";
            if (canPost)
            {
                var draft = ui.Input(panel, "", L.Text("online.comment"), 500);
                draft.lineType = TMP_InputField.LineType.MultiLineNewline;
                ui.Button(panel, L.Text("online.postComment"), () => RunAccount(status, token, async () => {
                    await Private<object>("POST", path, new { body = draft.text }, token);
                    if (!token.IsCancellationRequested) ReloadPage();
                }), icon: UiIcon.Add);
            }
            try
            {
                var list = await Private<OnlinePage<WallComment>>("GET", path, null, token);
                if (token.IsCancellationRequested) return;
                if (list.Items.Length == 0) ui.Label(panel, L.Text("online.noComments"), 15, UiTheme.Muted);
                foreach (var comment in list.Items)
                {
                    var item = ui.Card(panel);
                    PlainLabel(item, comment.Author.DisplayName + "  @" + comment.Author.Handle, 14, UiTheme.Muted);
                    PlainLabel(item, comment.Body, 16, UiTheme.Text);
                    string target = "comments/" + comment.Id;
                    if (comment.CanEdit)
                    {
                        var field = ui.Input(item, comment.Body, L.Text("online.comment"), 500);
                        ui.Button(item, L.Text("save.save"), () => RunAccount(status, token,
                            () => ChangeAndRefresh("PATCH", target, new { body = field.text }, token)), icon: UiIcon.Save);
                        ui.Button(item, L.Text("online.remove"), () => RunAccount(status, token,
                            () => ChangeAndRefresh("DELETE", target, null, token)), icon: UiIcon.Delete);
                    }
                    else
                    {
                        if (comment.CanHide) ui.Button(item, L.Text("online.hide"), () => RunAccount(status, token,
                            () => ChangeAndRefresh("PATCH", target, new { hidden = true }, token)), icon: UiIcon.Close);
                        ui.Button(item, L.Text("online.report"), () => RunAccount(status, token, async () => {
                            await Private<object>("POST", target + "/reports", new { reason = "other" }, token);
                            if (!token.IsCancellationRequested) status.text = L.Text("online.reportSent");
                        }), icon: UiIcon.Info);
                    }
                }
            }
            catch (Exception error) { AccountError(status, token, error); }
        }

        private async void DrawFriends(RectTransform panel, TMP_Text status, CancellationToken token)
        {
            var row = ui.Row(panel);
            foreach (string state in new[] { "accepted", "inbound", "outbound" })
            {
                string selected = state;
                ui.Button(row, L.Text("online." + state), () => { friendState = selected; ReloadPage(); }, accent: selected == friendState);
            }
            var input = ui.Input(panel, friendQuery, L.Text("online.search"), 32);
            input.name="friends.search";
            input.onValueChanged.AddListener(value=>friendQuery=value);
            var results = ui.Column(panel, 8, 0);
            ui.Button(panel, L.Text("online.search"), () => RunAccount(status, token, async () => {
                var data = await Private<OnlinePage<PlayerProfile>>("GET", "players?q=" + Uri.EscapeDataString(input.text.Trim()), null, token);
                if (token.IsCancellationRequested) return;
                Clear(results);
                if (data.Items.Length == 0) ui.Label(results, L.Text("online.noPlayers"), 15, UiTheme.Muted);
                foreach (var profile in data.Items)
                {
                    var card = ui.Card(results);
                    DrawPlayer(card, profile);
                    ui.Button(card, L.Text("online.addFriend"), () => RunAccount(status, token,
                        () => ChangeAndRefresh("POST", "me/friend-requests", new { handle = profile.Handle }, token)), icon: UiIcon.Add);
                    ui.Button(card, L.Text("online.block"), () => RunAccount(status, token,
                        () => ChangeAndRefresh("POST", "me/blocks", new { handle = profile.Handle }, token)), icon: UiIcon.Close);
                }
            }), icon: UiIcon.Help);
            try
            {
                var friends = await Private<OnlinePage<FriendEntry>>("GET", "me/friends?state=" + friendState, null, token);
                if (token.IsCancellationRequested) return;
                if (friends.Items.Length == 0) ui.Label(panel, L.Text("online.noPlayers"), 15, UiTheme.Muted);
                foreach (var friend in friends.Items)
                {
                    var card = ui.Card(panel);
                    DrawPlayer(card, friend.Player);
                    string target = "me/friend-requests/" + friend.Id + "/";
                    if (friend.State == "accepted")
                    {
                        ui.Button(card, L.Text("online.profile"), () => { viewHandle = friend.Player.Handle; Show("profileView"); }, icon: UiIcon.Worker);
                        ui.Button(card, L.Text("online.remove"), () => RunAccount(status, token,
                            () => ChangeAndRefresh("DELETE", "me/friends/" + friend.Id, null, token)), icon: UiIcon.Delete);
                    }
                    else if (friend.State == "inbound")
                    {
                        FriendAction(card, status, token, target, "accept");
                        FriendAction(card, status, token, target, "decline");
                    }
                    else FriendAction(card, status, token, target, "cancel");
                }
                CompleteMenuContent(panel);
            }
            catch (Exception error) { AccountError(status, token, error); }
        }

        private void FriendAction(RectTransform panel, TMP_Text status, CancellationToken token, string target, string action) =>
            ui.Button(panel, L.Text("online." + action), () => RunAccount(status, token,
                () => ChangeAndRefresh("POST", target + action, null, token)), icon: action == "accept" ? UiIcon.Check : UiIcon.Close);

        private async void DrawProfileSettings(RectTransform panel, TMP_Text status, CancellationToken token, PlayerProfile profile)
        {
            var display = ui.Input(panel, profile.DisplayName, L.Text("online.displayName"), 32);
            var bio = ui.Input(panel, profile.Bio, L.Text("online.bio"), 160);
            var visibility = new[] { "private", "friends", "players" };
            var labels = new[] { L.Text("online.private"), L.Text("online.friends"), L.Text("online.players") };
            int profileIndex = Array.IndexOf(visibility, profile.ProfileVisibility);
            int statisticsIndex = Array.IndexOf(visibility, profile.StatisticsVisibility);
            bool searchable = profile.Searchable;
            bool comments = profile.CommentAccess == "friends";
            ui.Label(panel, L.Text("online.profileVisibility"), 15);
            ui.Dropdown(panel, labels, Mathf.Max(0, profileIndex), value => profileIndex = value);
            ui.Label(panel, L.Text("online.statisticsVisibility"), 15);
            ui.Dropdown(panel, labels, Mathf.Max(0, statisticsIndex), value => statisticsIndex = value);
            var flags = new[] { L.Text("online.disabled"), L.Text("online.enabled") };
            ui.Label(panel, L.Text("online.searchable"), 15);
            ui.Dropdown(panel, flags, searchable ? 1 : 0, value => searchable = value == 1);
            ui.Label(panel, L.Text("online.commentsFriends"), 15);
            ui.Dropdown(panel, flags, comments ? 1 : 0, value => comments = value == 1);
            ui.Button(panel, L.Text("save.save"), () => RunAccount(status, token, () => ChangeAndRefresh("PATCH", "me/profile", new {
                displayName = display.text, bio = bio.text, searchable,
                profileVisibility = visibility[Mathf.Max(0, profileIndex)], statisticsVisibility = visibility[Mathf.Max(0, statisticsIndex)],
                commentAccess = comments ? "friends" : "owner"
            }, token)), icon: UiIcon.Save);

            SignOutButton(panel);
            ui.Button(panel, L.Text("online.export"), () => RunAccount(status, token, async () => {
                var data = await Private<object>("POST", "me/export", null, token);
                if (token.IsCancellationRequested) return;
                string path = Path.Combine(Application.persistentDataPath, "account-" + Guid.NewGuid().ToString("N") + ".json");
                File.WriteAllText(path, data.ToString());
                status.text = L.Text("online.exported", path);
            }), icon: UiIcon.Save);
            ui.Button(panel,L.Text("online.deleteAccount"),()=>{if(!accountBusy)Show("deleteAccount");},icon:UiIcon.Delete);

            try
            {
                var sessions = await Private<OnlinePage<DeviceSession>>("GET", "me/sessions", null, token);
                if (token.IsCancellationRequested) return;
                ui.Label(panel, L.Text("online.sessions"), 17);
                foreach (var item in sessions.Items)
                {
                    PlainLabel(panel, item.Device + (item.Current ? " · " + L.Text("online.current") : ""), 15, UiTheme.Text);
                    if (!item.Current) ui.Button(panel, L.Text("online.revoke"), () => RunAccount(status, token,
                        () => ChangeAndRefresh("DELETE", "me/sessions/" + item.Id, null, token)), icon: UiIcon.Close);
                }
                var blocks = await Private<OnlinePage<PlayerProfile>>("GET", "me/blocks", null, token);
                if (token.IsCancellationRequested) return;
                foreach (var item in blocks.Items)
                {
                    DrawPlayer(panel, item);
                    ui.Button(panel, L.Text("online.unblock"), () => RunAccount(status, token,
                        () => ChangeAndRefresh("DELETE", "me/blocks/" + item.Id, null, token)), icon: UiIcon.Undo);
                }
            }
            catch (Exception error) { AccountError(status, token, error); }
        }

        private void DeleteAccountPanel()
        {
            var panel=Panel(L.Text("online.deleteAccount"));
            var token=BeginContentOperation();
            var status=ui.Label(panel,L.Text("online.deleteQuestion"),16,UiTheme.Muted);
            var password=PasswordInput(panel);
            var actions=Footer();
            PreferMenuFocus(ui.Button(actions,L.Text("action.cancel"),Close,icon:UiIcon.Undo));
            var confirm=ui.Button(actions,L.Text("online.deleteAccount"),()=>RunAccount(status,token,async()=>{
                string phrase=password.text;
                password.text="";
                await Private<object>("DELETE","me",new{password=phrase},token);
                if(token.IsCancellationRequested)return;
                var logout=Accounts.SignOut(L.Language);
                account=null;
                viewHandle=null;
                assistantTurns.Clear();
                history=null;
                cloudConflict=null;
                ReturnInMenu();
                await logout;
            }),false,icon:UiIcon.Delete);
            MenuDanger(confirm);
            password.onValueChanged.AddListener(value=>confirm.interactable=value.Length>0&&Accounts.SignedIn);
        }

        private async Task ChangeAndRefresh(string method, string path, object data, CancellationToken token)
        {
            await Private<object>(method, path, data, token);
            if (!token.IsCancellationRequested) ReloadPage();
        }

        private Task<T> Private<T>(string method, string path, object data, CancellationToken token) =>
            Accounts.Authenticated<T>(method, path, data, L.Language, token);

        private async void RunAccount(TMP_Text status, CancellationToken token, Func<Task> action)
        {
            if (accountBusy) return;
            accountBusy = true;
            status.text = L.Text("online.loading");
            try
            {
                await action();
                if (!token.IsCancellationRequested && status != null && status.text == L.Text("online.loading")) status.text = "";
            }
            catch (Exception error) { AccountError(status, token, error); }
            finally
            {
                accountBusy = false;
            }
        }

        private void AccountError(TMP_Text status, CancellationToken token, Exception error)
        {
            if (token.IsCancellationRequested || status == null) return;
            string key = error is OnlineApiException api ? api.Code switch {
                "invalid_credentials" => "online.invalidCredentials",
                "verification_required" => "online.verifyNotice",
                "invite_required" => "online.inviteRequired",
                "sign_in_required" => "online.signInAgain",
                "rate_limited" => "online.rateLimited",
                "friend_request_inbound" => "online.inboundExists",
                "invalid_data" => "online.invalidData",
                "cloud_quota" => "online.quota",
                "cloud_revision_conflict" => "online.cloudConflict",
                "cloud_storage_unavailable" => "online.storageUnavailable",
                "not_found" => "online.removed",
                _ => "online.offline"
            } : "online.offline";
            status.text = L.Text(key);
            if (!Accounts.SignedIn && account != null)
            {
                account = null;
                viewHandle = null;
                ui.Button(status.transform.parent, L.Text("online.login"), ReloadPage, icon: UiIcon.Worker);
            }
        }
    }
}
