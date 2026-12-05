using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
        private string assistantArticle;
        private readonly List<AssistantTurn> assistantTurns = new List<AssistantTurn>();

        private sealed class AssistantTurn
        {
            public string role, text;
        }

        private sealed class AssistantReply
        {
            public string Id, State, Answer;
            public AssistantSource[] Sources;
        }

        private sealed class AssistantSource
        {
            public string Key, Anchor, Title;
        }

        private void OpenAssistant(string key)
        {
            assistantArticle = key;
            assistantTurns.Clear();
            Show("assistant");
        }

        private void AssistantPanel()
        {
            var panel = Panel(L.Text("online.assistant"), true);
            if (!Accounts.SignedIn)
            {
                ui.Label(panel, L.Text("online.signInAgain"), 15, UiTheme.Muted);
                ui.Button(panel, L.Text("online.profile"), () => Show("profile"), icon: UiIcon.Worker);
                return;
            }
            ui.Label(panel, L.Text("online.assistantConsent"), 15, UiTheme.Muted);
            var prompt = ui.Input(panel, "", L.Text("online.question"), 1000);
            prompt.lineType = TMP_InputField.LineType.MultiLineNewline;
            var status = ui.Label(panel, "", 15, UiTheme.Muted);
            var body = ui.Column(panel, 8, 0);
            var leaving = BeginContentOperation();
            CancellationTokenSource active = null;
            var assistantSession = Accounts.SessionToken;
            ui.Button(panel, L.Text("online.ask"), async () => {
                if (active != null || leaving.IsCancellationRequested) return;
                string question = prompt.text.Trim();
                if (question.Length < 2)
                {
                    status.text = L.Text("online.invalidData");
                    return;
                }
                if (Regex.IsMatch(question, @"[\w.%+-]+@[\w.-]+\.[a-z]{2,}|(?:\d+\|[A-Za-z0-9]{20,}|sk-[A-Za-z0-9_-]{16,}|Bearer\s+[A-Za-z0-9_.-]{16,})",
                    RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(50)))
                {
                    status.text = L.Text("online.privateQuestion");
                    return;
                }
                active = CancellationTokenSource.CreateLinkedTokenSource(leaving, Accounts.SessionToken);
                active.CancelAfter(TimeSpan.FromSeconds(25));
                Clear(body);
                status.text = L.Text("online.loading");
                string id = null;
                string locale = L.Language;
                try
                {
                    var requested = await Private<AssistantReply>("POST", "assistant/requests", new {
                        clientRequestId = Guid.NewGuid().ToString("D"),
                        consentVersion = 1, question, ruleset = RulesetForContent,
                        clientBuild = host.Content.BuildId, articleKey = assistantArticle,
                        turns = assistantTurns.ToArray()
                    }, active.Token);
                    if (!Guid.TryParseExact(requested?.Id, "D", out _))
                        throw new System.IO.InvalidDataException("Invalid assistant request.");
                    id = requested.Id;
                    while (true)
                    {
                        var answer = await Private<AssistantReply>("GET", "assistant/requests/" + id, null, active.Token);
                        active.Token.ThrowIfCancellationRequested();
                        if (answer.State != "queued" && answer.State != "running")
                        {
                            id = null;
                            status.text = L.Text(answer.State == "answered" ? "online.sources" : "online.searchOnly");
                            if (answer.State == "answered" && !string.IsNullOrWhiteSpace(answer.Answer))
                            {
                                PlainLabel(body, answer.Answer, 16, UiTheme.Text);
                                KeepTurn("user", question);
                                KeepTurn("assistant", answer.Answer);
                            }
                            foreach (var source in answer.Sources ?? Array.Empty<AssistantSource>())
                                if (ContentBlock.IsKey(source.Key) && (source.Anchor == null || ContentBlock.IsKey(source.Anchor)))
                                    PlainButton(body, source.Title, () => OpenMaterial("help", source.Key, source.Anchor), UiIcon.Help);
                            break;
                        }
                        await Task.Delay(TimeSpan.FromSeconds(1.5), active.Token);
                    }
                }
                catch (Exception error)
                {
                    if (!leaving.IsCancellationRequested)
                    {
                        AccountError(status, leaving, error);
                        var fallback = GetBundledEdition();
                        foreach (var article in fallback?.Search(question).Take(4) ?? Enumerable.Empty<PublicArticle>())
                            PlainButton(body, article.Title, () => OpenMaterial("help", article.Key), UiIcon.Help);
                    }
                }
                finally
                {
                    // Cancel only for the same authenticated session that submitted the question.
                    if (id != null && Accounts.SignedIn && !assistantSession.IsCancellationRequested)
                    {
                        try { await Accounts.Authenticated<object>("DELETE", "assistant/requests/" + id, null, locale, assistantSession); }
                        catch (Exception) { }
                    }
                    active.Dispose();
                    active = null;
                }
            }, icon: UiIcon.Help);
            ui.Button(panel, L.Text("action.cancel"), () => {
                active?.Cancel();
                assistantTurns.Clear();
                if (!leaving.IsCancellationRequested) status.text = L.Text("online.cancelled");
            }, icon: UiIcon.Close);
        }

        private void KeepTurn(string role, string text)
        {
            assistantTurns.Add(new AssistantTurn { role = role, text = text.Substring(0, Math.Min(text.Length, 400)) });
            if (assistantTurns.Count > 4) assistantTurns.RemoveAt(0);
        }
    }
}
