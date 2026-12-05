using System;
using System.Collections.Generic;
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
        internal bool IsOnlineContentPage => page is "assistant" or "profile" or "profileView" or "cloud" or "cloudHistory"
            or "cloudConflict" or "cloudDelete" or "statistics" or "statisticsImport" or "help" or "news" or "onlineArticle" or "onlineExternal"
            or "leaderboard" or "rankedContracts" or "rankedConsent" or "rankedProfile" or "rankedPlayerStatistics";
        private PublicContentClient publicContent;
        private CancellationTokenSource contentOperation;
        private ContentEdition helpEdition;
        private string helpEditionScope;
        private string contentKind, contentKey, contentAnchor, helpQuery, helpCategory;
        private bool pushArticleRoute;
        private Uri externalUri;
        private string newsCategory, newsQuery, newsCursor;
        private float newsPosition = 1;
        private string RulesetForContent => host.Config?.RulesVersion ?? "m4.1";

        private PublicContentClient PublicContent => publicContent ??= new PublicContentClient(
            GameAccountClient.ConfiguredUrl,
            System.IO.Path.Combine(Application.persistentDataPath, "PublicContent"));

        private void StopContentOperation()
        {
            contentOperation?.Cancel();
            contentOperation?.Dispose();
            contentOperation = null;
        }

        private CancellationToken BeginContentOperation()
        {
            StopContentOperation();
            contentOperation = new CancellationTokenSource();
            return contentOperation.Token;
        }

        private void OpenMaterial(string kind, string key, string anchor = null)
        {
            if (page == "news")
                newsPosition = drawerScroll.GetComponent<ScrollRect>().verticalNormalizedPosition;
            contentKind = kind;
            contentKey = key;
            contentAnchor = anchor;
            pushArticleRoute = true;
            try { Show("onlineArticle", true); }
            finally { pushArticleRoute = false; }
        }

        private async void HelpLibrary()
        {
            var panel = Panel(L.Text("ui.help"), true);
            var searchCard = ui.Card(panel, 16);
            if (host.State != null)
                ui.Button(panel, L.Text("tutorial.title"), () => Show("tutorial"), icon: UiIcon.Help);
            ui.Button(panel, L.Text("binding.title"), () => Show("controlsHelp"), icon: UiIcon.Settings);
            ui.Button(panel, L.Text("guide.currency"), () => Show("controlsHelp"), icon: UiIcon.Cash);
            ui.Button(panel, L.Text("guide.blocked"), () => OpenMaterial("help", "road-route", "blocked"), icon: UiIcon.Truck);
            ui.Button(panel, L.Text("online.ask"), () => OpenAssistant(null), icon: UiIcon.Help);
            var input = ui.Input(searchCard, helpQuery ?? "", L.Text("online.search"), 100);
            input.name = "help.search";
            input.onValueChanged.AddListener(value => helpQuery = value);
            var categories=new[]{"","first-contract","transport","industry","settlement","services","controls","help"};
            var status = ui.Label(searchCard, L.Text("online.bundled"), 14, UiTheme.Muted);
            var results = ui.Column(panel, 8, 0);
            var token = BeginContentOperation();
            string locale = L.Language;
            string ruleset = RulesetForContent;
            string build = host.Content.BuildId;
            var client = PublicContent;
            var edition = GetBundledEdition();
            int searchRequest = 0;
            ui.Dropdown(searchCard,categories.Select(value=>value==""?L.Text("online.all"):CategoryName(value)).ToArray(),
                Array.IndexOf(categories,helpCategory??""),i=>{
                    helpCategory=categories[i];
                    searchRequest++;
                    Draw(edition?.Search(input.text)??Enumerable.Empty<PublicArticle>());
                });
            searchCard.SetAsFirstSibling();
            Draw(edition?.Search(input.text) ?? Enumerable.Empty<PublicArticle>());
            Action search = async () => {
                int request = ++searchRequest;
                var searchedEdition = edition;
                string query = input.text.Trim();
                if (query.Length < 2)
                {
                    Draw(edition?.Articles ?? Array.Empty<PublicArticle>());
                    return;
                }
                var matches = edition?.Search(query).ToArray() ?? Array.Empty<PublicArticle>();
                Draw(matches);
                if (!client.Configured)
                    return;
                try
                {
                    var found = await client.SearchHelp(locale, ruleset, build, query, token);
                    if (token.IsCancellationRequested || request != searchRequest ||
                        searchedEdition != edition || input.text.Trim() != query)
                        return;
                    var visible=found.Items.Where(item=>InCategory(item.Category)).ToArray();
                    Clear(results);
                    foreach (var item in visible)
                        MaterialCard(results, item.Kind, item.Key, item.Title, item.Summary, item.Category);
                    if (visible.Length == 0)
                        Draw(matches);
                }
                catch (Exception) when (!token.IsCancellationRequested)
                {
                    if (status != null) status.text = L.Text("online.cached");
                }
                catch (OperationCanceledException) { }
                catch (Exception) when (token.IsCancellationRequested) { }
            };
            ui.Button(searchCard, L.Text("online.search"), search, icon: UiIcon.Help).transform.SetSiblingIndex(input.transform.GetSiblingIndex() + 1);
            input.onSubmit.AddListener(_ => search());

            if (client.Configured)
            {
                try
                {
                    var installed = await Task.Run(() => client.CachedEdition(locale, ruleset, build), token);
                    if (token.IsCancellationRequested) return;
                    if (installed != null)
                    {
                        edition = installed;
                        RememberEdition(installed);
                        status.text = L.Text("online.cached");
                        Draw(edition.Search(input.text));
                        CompleteMenuContent(panel);
                    }

                    var updated = await Task.Run(() => client.UpdateEdition(locale, ruleset, build, token), token);
                    if (token.IsCancellationRequested) return;
                    edition = updated;
                    RememberEdition(updated);
                    ShowConnection(true);
                    status.text = L.Text("online.edition", updated.Version);
                    Draw(edition.Search(input.text));
                    CompleteMenuContent(panel);
                }
                catch (Exception) when (token.IsCancellationRequested) { }
                catch (Exception)
                {
                    ShowConnection(false);
                    if (status != null) status.text = L.Text("online.offline");
                }
            }

            void Draw(IEnumerable<PublicArticle> items)
            {
                if (results == null) return;
                Clear(results);
                bool any = false;
                foreach (var item in items.Where(item=>InCategory(item.Category)))
                {
                    any = true;
                    MaterialCard(results, item.Kind, item.Key, item.Title, item.Summary, item.Category);
                }
                if (!any) ui.Label(results, L.Text("online.empty"), 15, UiTheme.Muted);
            }

            bool InCategory(string category)=>string.IsNullOrEmpty(helpCategory)||helpCategory==category;
        }

        private ContentEdition GetBundledEdition()
        {
            string scope = L.Language + "/" + RulesetForContent;
            if (helpEdition != null && helpEditionScope == scope)
                return helpEdition;
            var asset = Resources.Load<TextAsset>("OnlineHelp/" + L.Language);
            if (asset == null) return null;
            RememberEdition(ContentEdition.Read(asset.text, L.Language));
            return helpEdition;
        }

        private void RememberEdition(ContentEdition edition)
        {
            helpEdition = edition;
            helpEditionScope = L.Language + "/" + RulesetForContent;
        }

        private async void NewsLibrary()
        {
            var panel = Panel(L.Text("online.news"), true);
            string[] filters = { "", "updates", "announcements" };
            ui.Dropdown(panel, new[] { L.Text("online.all"), L.Text("online.updates"), L.Text("online.announcements") },
                Array.IndexOf(filters, newsCategory ?? ""), index => {
                    newsCategory = filters[index];
                    ResetNews();
                });
            var input = ui.Input(panel, newsQuery ?? "", L.Text("online.search"), 100);
            input.name = "news.search";
            Action search = () => {
                string text = input.text.Trim();
                newsQuery = text.Length < 2 ? "" : text;
                ResetNews();
            };
            input.onSubmit.AddListener(_ => search());
            ui.Button(panel, L.Text("online.search"), search, icon: UiIcon.Help);
            var status = ui.Label(panel, L.Text("online.loading"), 15, UiTheme.Muted);
            var token = BeginContentOperation();
            var client = PublicContent;
            string locale = L.Language, ruleset = RulesetForContent, build = host.Content.BuildId;
            ContentList data = null;
            try
            {
                data = await client.News(locale, ruleset, build, newsCategory, newsQuery, newsCursor, token);
                if (!token.IsCancellationRequested) { ShowConnection(true); status.gameObject.SetActive(false); }
            }
            catch (Exception)
            {
                if (token.IsCancellationRequested) return;
                ShowConnection(false);
                data = client.CachedNews(locale, ruleset, build, newsCategory, newsQuery, newsCursor);
                status.text = L.Text(data == null ? "online.offline" : "online.cached");
                if (client.Configured) ui.Button(panel, L.Text("online.retry"), ReloadPage, icon: UiIcon.Undo);
            }
            if (token.IsCancellationRequested || data == null) return;
            if (data.Items.Length == 0)
                ui.Label(panel, L.Text("online.empty"), 15, UiTheme.Muted);
            foreach (var item in data.Items)
            {
                string date = DateTimeOffset.TryParse(item.PublishedAt, out var value) ? L.Calendar(value.ToLocalTime()) : "";
                string updated = PlayerPrefs.GetString(ReadKey(item.Locale, item.Key)) == item.Revision.ToString()
                    ? date : date + " · " + L.Text("online.unread");
                MaterialCard(panel, "news", item.Key, item.Title, item.Summary, item.Category, updated);
            }
            if (!string.IsNullOrEmpty(data.NextCursor))
                ui.Button(panel, L.Text("online.next"), () => {
                    newsCursor = data.NextCursor;
                    newsPosition = 1;
                    ReloadPage();
                }, icon: UiIcon.Down);
            if (newsCursor != null)
                ui.Button(panel, L.Text("online.first"), ResetNews, icon: UiIcon.Up);
            Canvas.ForceUpdateCanvases();
            drawerScroll.GetComponent<ScrollRect>().verticalNormalizedPosition = newsPosition;
            CompleteMenuContent(panel);
        }

        private void ResetNews()
        {
            newsCursor = null;
            newsPosition = 1;
            ReloadPage();
        }

        private static string ReadKey(string locale, string key) => "online.news.read." + locale + "." + key;

        private void MaterialCard(RectTransform parent, string kind, string key, string title,
            string summary, string category, string detail = null)
        {
            var card = ui.Card(parent);
            card.name = "Material " + kind + "/" + key;
            PlainButton(card, title, () => OpenMaterial(kind, key), kind == "help" ? UiIcon.Help : UiIcon.Info).name = "openArticle";
            string label = CategoryName(category);
            string meta = string.IsNullOrEmpty(label) ? detail : (detail == null ? label : label + " · " + detail);
            if (!string.IsNullOrEmpty(meta)) PlainLabel(card, meta, 13, UiTheme.Muted);
            PlainLabel(card, summary, 15, UiTheme.Text);
        }

        private string CategoryName(string category)=>category switch
        {
            "updates"=>L.Text("online.updates"),
            "announcements"=>L.Text("online.announcements"),
            "first-contract"=>L.Text("online.firstContract"),
            "transport"=>L.Text("online.transport"),
            "controls"=>L.Text("binding.title"),
            "industry"=>L.Text("online.industry"),
            "settlement"=>L.Text("online.settlement"),
            "services"=>L.Text("online.services"),
            "help"=>L.Text("ui.help"),
            _=>""
        };

        private async void MaterialDetail()
        {
            string kind = contentKind;
            string key = contentKey;
            string anchor = contentAnchor;
            var panel = Panel(L.Text(kind == "news" ? "online.news" : "ui.help"), true);
            var status = ui.Label(panel, L.Text("online.loading"), 15, UiTheme.Muted);
            var token = BeginContentOperation();
            var client = PublicContent;
            string locale = L.Language, ruleset = RulesetForContent, build = host.Content.BuildId;
            PublicArticle material = kind == "help" ? GetBundledEdition()?.Articles.FirstOrDefault(article => article.Key == key) : null;
            if (material == null || kind == "news")
            {
                try
                {
                    material = await client.Article(kind, key, locale, ruleset, build, token);
                }
                catch (ContentMissingException)
                {
                    if (!token.IsCancellationRequested) status.text = L.Text("online.removed");
                    return;
                }
                catch (Exception)
                {
                    if (token.IsCancellationRequested) return;
                    material = kind == "news" ? client.CachedStory(key, locale, ruleset, build) : null;
                    status.text = L.Text(material == null ? "online.offline" : "online.cached");
                    if (material == null)
                    {
                        if (client.Configured) ui.Button(panel, L.Text("online.retry"), ReloadPage, icon: UiIcon.Undo);
                        return;
                    }
                }
            }
            if (token.IsCancellationRequested) return;
            if (status.text == L.Text("online.loading")) status.gameObject.SetActive(false);
            if (kind == "news")
            {
                PlayerPrefs.SetString(ReadKey(material.Locale, key), material.Revision.ToString());
                PlayerPrefs.Save();
            }
            if (material.Locale != locale) PlainLabel(panel, material.Locale.ToUpperInvariant(), 13, UiTheme.Muted);
            PlainLabel(panel, material.Title, 23, UiTheme.Text);
            if (DateTimeOffset.TryParse(material.PublishedAt, out var published))
                PlainLabel(panel, L.Calendar(published.ToLocalTime()), 13, UiTheme.Muted);
            PlainLabel(panel, material.Summary, 16, UiTheme.Muted);
            if (key == "controls")
                ui.Label(panel, L.Text("controls.full", host.BindingLabel("Drag"), host.BindingLabel("Orbit"),
                    host.BindingLabel("Interact"), host.BindingLabel("Cancel"), host.BindingLabel("FocusEntrance")), 15);

            if (kind == "help") ui.Button(panel, L.Text("online.ask"), () => OpenAssistant(key), icon: UiIcon.Help);
            var contents = ui.Column(panel, 8, 0);
            var anchors = new Dictionary<string, RectTransform>();
            foreach (var block in material.Blocks)
                DrawBlock(panel, block, anchors);
            if (anchors.Count > 1)
            {
                ui.Heading(contents, L.Text("online.contents"), 20);
                foreach (var section in anchors)
                {
                    var target = section.Value;
                    PlainButton(contents, target.GetComponent<TMP_Text>().text, () => GoTo(target), UiIcon.Down);
                }
            }
            if (anchor != null && anchors.TryGetValue(anchor, out var heading))
                GoTo(heading);
            CompleteMenuContent(panel);

            void GoTo(RectTransform target)
            {
                Canvas.ForceUpdateCanvases();
                var scroll = drawerScroll.GetComponent<ScrollRect>();
                float range = panel.rect.height - scroll.viewport.rect.height;
                RestoreMenuScroll(new Vector2(0, range > 0
                    ? 1 - Mathf.Clamp01(-panel.InverseTransformPoint(target.position).y / range) : 1));
            }
        }

        private void DrawBlock(RectTransform panel, ContentBlock block, Dictionary<string, RectTransform> anchors)
        {
            switch (block.Type)
            {
                case "heading":
                    anchors[block.Anchor] = PlainLabel(panel, block.PlainText(), 19, UiTheme.Accent).rectTransform;
                    break;
                case "orderedList":
                case "list":
                    for (int i = 0; i < block.Children.Length; i++)
                    {
                        var item = block.Children[i];
                        PlainLabel(panel, (block.Type == "list" ? "• " : (i + 1) + ". ") + item.PlainText(), 16, UiTheme.Text);
                        DrawLinks(panel, item);
                    }
                    break;
                case "table":
                case "tableSection":
                    foreach (var node in block.Children) DrawBlock(panel, node, anchors);
                    break;
                case "tableRow":
                    PlainLabel(panel, string.Join("  │  ", block.Children.Select(cell => cell.PlainText())), 15, UiTheme.Text);
                    DrawLinks(panel, block);
                    break;
                case "image":
                    ShowArticleImage(panel, block);
                    break;
                default:
                    PlainLabel(panel, block.PlainText(), 16, block.Type == "quote" ? UiTheme.Muted : UiTheme.Text);
                    DrawLinks(panel, block);
                    break;
            }
        }

        private void DrawLinks(RectTransform parent, ContentBlock node)
        {
            if (node.Type == "image")
            {
                ShowArticleImage(parent, node);
                return;
            }
            if (node.Type == "link")
            {
                if (node.ExternalUri() is Uri uri)
                    PlainButton(parent, node.PlainText() + " · " + uri.IdnHost, () => {
                        externalUri = uri;
                        Show("onlineExternal");
                    }, UiIcon.Info);
                else
                    PlainButton(parent, node.PlainText(), () => OpenMaterial(node.Kind, node.Key, node.Anchor), UiIcon.Help);
            }
            foreach (var child in node.Children ?? Array.Empty<ContentBlock>())
                DrawLinks(parent, child);
        }

        private void ConfirmExternalMaterial()
        {
            var panel = Panel(L.Text("online.external"), true);
            var uri = externalUri;
            PlainLabel(panel, uri?.IdnHost ?? "", 16, UiTheme.Text);
            var actions = Footer();
            PreferMenuFocus(ui.Button(actions, L.Text("action.cancel"), Close, icon: UiIcon.Undo));
            ui.Button(actions, L.Text("online.open"), () => {
                if (uri != null) Application.OpenURL(uri.AbsoluteUri);
                ReturnInMenu();
            }, uri != null, icon: UiIcon.Info);
        }

        private TMP_Text PlainLabel(Transform parent, string text, int size, Color color)
        {
            var label = ui.Label(parent, text, size, color);
            label.richText = false;
            return label;
        }

        private Button PlainButton(Transform parent, string text, Action action, UiIcon icon)
        {
            var button = ui.Button(parent, text, action, icon: icon);
            button.GetComponentInChildren<TMP_Text>().richText = false;
            return button;
        }

        private static void Clear(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                var child = parent.GetChild(i).gameObject;
                child.SetActive(false);
                UnityEngine.Object.Destroy(child);
            }
        }
    }
}
