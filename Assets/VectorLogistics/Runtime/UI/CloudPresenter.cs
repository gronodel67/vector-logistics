using System;
using System.IO;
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
        private CloudJournal cloud;
        private long cloudOwner;
        private string cloudLocal = "quick";
        private CloudConflictException cloudConflict;
        private string changingSlot;
        private CloudVersion[] history;
        private CloudVersion historyHead;
        private CloudVersion cloudDeleteTarget;

        private CloudJournal AccountCloud()
        {
            if (cloud == null || cloudOwner != account.Id || cloud.Session.IsCancellationRequested)
            {
                cloudOwner = account.Id;
                cloud = new CloudJournal(Accounts, Path.Combine(Application.persistentDataPath, "CloudQueue", Accounts.Scope,
                    cloudOwner.ToString(System.Globalization.CultureInfo.InvariantCulture)), host.LocalSaveDirectory, host.LocalSaveStore);
                cloudConflict = null;
                history = null;
            }
            return cloud;
        }

        private async void CloudPanel()
        {
            var panel = Panel(L.Text("online.cloud"), true);
            if (!Accounts.SignedIn)
            {
                ui.Label(panel, L.Text("online.signInAgain"), 15, UiTheme.Muted);
                ui.Button(panel, L.Text("online.profile"), () => Show("profile"), icon: UiIcon.Worker);
                return;
            }
            var token = BeginContentOperation();
            var status = ui.Label(panel, L.Text("online.loading"), 15, UiTheme.Muted);
            try
            {
                var current = await Private<AccountView>("GET", "me", null, token);
                if (token.IsCancellationRequested) return;
                account = current;
                if (!account.Verified) { status.text = L.Text("online.verifyNotice"); return; }
                var journal = AccountCloud();
                var slots = await Private<OnlinePage<CloudVersion>>("GET", "cloud/slots", null, token);
                if (token.IsCancellationRequested) return;
                status.text = "";
                bool showingHistory=page=="cloudHistory"&&history!=null;
                if (cloudConflict?.Current != null)
                {
                    Show("cloudConflict");
                    return;
                }

                ui.Label(panel, L.Text("online.localSlot"), 17);
                var local = host.SaveSlots();
                if (local.Length > 0)
                {
                    if (!local.Contains(cloudLocal, StringComparer.Ordinal)) cloudLocal = local[0];
                    ui.Dropdown(panel, local, Array.IndexOf(local, cloudLocal), i => { cloudLocal = local[i]; ReloadPage(); });
                    var link = journal.Link(cloudLocal);
                    ui.Button(panel, L.Text(link == null ? "online.cloudCopy" : "online.cloudUpload"),
                        () => CloudAction(status, token, () => Push(journal, cloudLocal, token)), icon: UiIcon.Save);
                    if (link != null)
                        ui.Button(panel, L.Text(link.Automatic ? "online.autoOff" : "online.autoOn"),
                            () => CloudAction(status, token, async () => {
                                string slot = cloudLocal;
                                await Task.Run(() => journal.SetAutomatic(slot, !link.Automatic), token);
                                if (!token.IsCancellationRequested) ReloadPage();
                            }), icon: UiIcon.Auto);
                }
                else ui.Label(panel, L.Text("ui.noSaves"), 15, UiTheme.Muted);
                ui.Label(panel, L.Text("online.cloudSlots"), 17);
                foreach (var remote in showingHistory?history:slots.Items)
                {
                    var item = ui.Card(panel);
                    CloudDescription(item, remote);
                    if (remote.Deleted && !showingHistory)
                    {
                        ui.Button(item, L.Text("online.history"), () => CloudAction(status, token,
                            () => OpenCloudHistory(remote, token)), icon: UiIcon.Clock);
                        continue;
                    }
                    if (remote.Deleted) continue;
                    ui.Button(item, L.Text("online.downloadCopy"), () => CloudAction(status, token, async () => {
                        string slot = "cloud_" + Guid.NewGuid().ToString("N").Substring(0, 16);
                        await journal.Take(slot, remote, L.Language, false, false, token);
                        await host.RememberCloudRun(slot, remote);
                        if (!token.IsCancellationRequested) { history = null; ReloadPage(); }
                    }), icon: UiIcon.Load);
                    if (!showingHistory)
                    {
                        ui.Button(item, L.Text("online.history"), () => CloudAction(status, token,
                            () => OpenCloudHistory(remote, token)), icon: UiIcon.Clock);
                        ui.Button(item, L.Text("online.remove"), () => {
                            if(accountBusy)return;
                            cloudDeleteTarget=remote;
                            Show("cloudDelete");
                        }, icon: UiIcon.Delete);
                    }
                    else if (historyHead != null && historyHead.Etag != remote.Etag)
                    {
                        ui.Button(item, L.Text("online.restoreVersion"), () => CloudAction(status, token,
                            () => ChangeCloudVersion("POST", historyHead, remote.Revision, token)), icon: UiIcon.Undo);
                    }
                }
                if (showingHistory)
                    ui.Button(panel, L.Text("online.cloudSlots"), Close, icon: UiIcon.Undo);
                else if (slots.Items.Length == 0) ui.Label(panel, L.Text("online.emptyCloud"), 15, UiTheme.Muted);
                CompleteMenuContent(panel);
            }
            catch (Exception error) { AccountError(status, token, error); }
        }

        private async Task OpenCloudHistory(CloudVersion version, CancellationToken token)
        {
            var list = await Private<OnlinePage<CloudVersion>>("GET", "cloud/slots/" + version.CloudSlotId + "/versions", null, token);
            if (token.IsCancellationRequested) return;
            history = list.Items;
            historyHead = history.FirstOrDefault();
            Show("cloudHistory");
        }

        private async Task ChangeCloudVersion(string verb, CloudVersion current, long? revision, CancellationToken token)
        {
            await Accounts.MutateCloudVersion(verb, current, revision, L.Language, token);
            if (token.IsCancellationRequested) return;
            history = null;
            historyHead = null;
            if(page=="cloudDelete"||page=="cloudHistory")ReturnInMenu();
            else ReloadPage();
        }

        private void CloudDeletePanel()
        {
            var panel=Panel(L.Text("online.remove"));
            var version=cloudDeleteTarget;
            var status=ui.Label(panel,L.Text("online.confirmCloudDelete"),16,UiTheme.Muted);
            if(version!=null)CloudDescription(panel,version);
            var token=BeginContentOperation();
            var actions=Footer();
            PreferMenuFocus(ui.Button(actions,L.Text("action.cancel"),Close,icon:UiIcon.Undo));
            MenuDanger(ui.Button(actions,L.Text("online.remove"),()=>CloudAction(status,token,
                ()=>ChangeCloudVersion("DELETE",version,null,token)),version!=null&&Accounts.SignedIn,icon:UiIcon.Delete));
        }

        private void CloudConflictPanel()
        {
            var panel = Panel(L.Text("online.cloudConflict"), true);
            var status = ui.Label(panel, "", 15, UiTheme.Muted);
            var conflict = cloudConflict;
            var remote = conflict?.Current;
            string slot = changingSlot;
            var token = BeginContentOperation();
            var actions = Footer();
            PreferMenuFocus(ui.Button(actions, L.Text("action.cancel"), Close, icon: UiIcon.Undo));
            if (remote == null || !Accounts.SignedIn || account?.Verified != true)
            {
                ui.Label(panel, L.Text("online.signInAgain"), 15, UiTheme.Muted);
                return;
            }
            var journal = AccountCloud();
            var columns = MenuColumns(panel);
            var localCard = ui.Card(columns, 16);
            var remoteCard = ui.Card(columns, 16);
            ShareMenuWidth(localCard, remoteCard);
            ui.Heading(localCard, L.Text("online.localSide"), 21);
            PlainLabel(localCard, L.Text("online.localVersion", slot, conflict.Local?.Metadata?.LastTick.ToString() ?? L.Text("online.noData")), 16, UiTheme.Text);
            ui.Heading(remoteCard, L.Text("online.cloudSide"), 21);
            CloudDescription(remoteCard, remote);
            if (!remote.Deleted)
            {
                MenuDanger(ui.Button(localCard, L.Text("online.keepLocal"), () => CloudAction(status, token,
                    () => Push(journal, slot, token, remote.Etag)), icon: UiIcon.Save));
                MenuDanger(ui.Button(remoteCard, L.Text("online.takeCloud"), () => CloudAction(status, token, async () => {
                    await journal.Take(slot, remote, L.Language, true, true, token);
                    await host.RememberCloudRun(slot, remote);
                    if (!token.IsCancellationRequested) FinishCloudConflict();
                }), icon: UiIcon.Load));
            }
            ui.Button(actions, L.Text("online.saveBoth"), () => CloudAction(status, token, async () => {
                var latest = await Private<OnlinePage<CloudVersion>>("GET", "cloud/slots/" + remote.CloudSlotId + "/versions", null, token);
                if (latest?.Items?.FirstOrDefault()?.Etag != remote.Etag)
                    throw new CloudConflictException(latest?.Items?.FirstOrDefault(), conflict.Local);
                await Push(journal, slot, token, remote.Etag, fork: true);
            }), icon: UiIcon.Add);
        }

        private void FinishCloudConflict()
        {
            cloudConflict = null;
            if (page == "cloudConflict") ReturnInMenu();
            else ReloadPage();
        }

        private void CloudDescription(RectTransform parent, CloudVersion version)
        {
            string tick = version.Metadata?.LastTick.ToString() ?? L.Text("online.noData");
            PlainLabel(parent, L.Text("online.cloudVersion", version.Metadata?.DisplayName ?? "",
                version.Revision, version.Format?.ToString() ?? L.Text("online.noData"), tick), 16, UiTheme.Text);
            if (DateTimeOffset.TryParse(version.CreatedAt, out var date))
                PlainLabel(parent, L.Calendar(date.ToLocalTime()), 14, UiTheme.Muted);
            if (version.Deleted) ui.Label(parent, L.Text("online.deletedCloud"), 14, UiTheme.Muted);
        }

        private async Task Push(CloudJournal journal, string slot, CancellationToken token, string etag = null, bool fork = false)
        {
            changingSlot = slot;
            await journal.Upload(slot, host.Content.BuildId, host.LocalRunId(slot), L.Language, token, etag, fork);
            if (!token.IsCancellationRequested) FinishCloudConflict();
        }

        private void CloudAction(TMP_Text status, CancellationToken token, Func<Task> action) =>
            RunAccount(status, token, async () => {
                try { await action(); }
                catch (CloudConflictException conflict)
                {
                    if (token.IsCancellationRequested) return;
                    cloudConflict = new CloudConflictException(conflict.Current, conflict.Local ?? cloudConflict?.Local);
                    if (conflict.Current == null) status.text = L.Text("online.cloudConflict");
                    else if (page == "cloudConflict") ReloadPage();
                    else Show("cloudConflict");
                }
            });

        internal async void ScheduleCloudAfterSave(string slot)
        {
            if (accounts?.SignedIn != true || account?.Verified != true) return;
            CloudJournal journal = null;
            try
            {
                journal = AccountCloud();
                if (journal.Link(slot)?.Automatic != true) return;
                await journal.Upload(slot, host.Content.BuildId, host.LocalRunId(slot), L.Language, CancellationToken.None);
            }
            catch (CloudConflictException error)
            {
                if (!ReferenceEquals(journal, cloud) || journal?.Session.IsCancellationRequested != false) return;
                changingSlot = slot;
                cloudConflict = error;
            }
            catch (Exception error) when (error is IOException || error is OperationCanceledException ||
                error is UnauthorizedAccessException || error is System.Net.Http.HttpRequestException) { }
        }
    }
}
