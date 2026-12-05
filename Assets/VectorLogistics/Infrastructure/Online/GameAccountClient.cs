using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace VectorLogistics.Infrastructure
{
    public sealed partial class GameAccountClient
    {
        private readonly Uri endpoint;
        private readonly object gate = new object();
        private string token;
        private CancellationTokenSource session;
        private readonly HttpClient http;

        public GameAccountClient(string baseUrl)
        {
            endpoint = OnlineTransport.ParseEndpoint(baseUrl);
            http = OnlineTransport.For(endpoint);
        }

        public bool Configured => endpoint != null;
        public static string ConfiguredUrl => OnlineTransport.ConfiguredUrl;
        public Uri SecurityPage(string locale) => endpoint == null ? null : new Uri(endpoint, "account/security?lang=" + (locale == "ru" ? "ru" : "en"));
        public string Scope
        {
            get
            {
                using var sha = System.Security.Cryptography.SHA256.Create();
                return Digest(sha.ComputeHash(Encoding.UTF8.GetBytes(endpoint.AbsoluteUri)));
            }
        }
        public CancellationToken SessionToken { get { lock (gate) return session?.Token ?? new CancellationToken(true); } }
        public bool SignedIn { get { lock (gate) return token != null; } }

        public async Task<AccountView> SignIn(string email, string password, string device, string locale, CancellationToken cancellation)
        {
            var result = await Send<SignInResult>("POST", "auth/login", new { email, password, device },
                locale, null, cancellation).ConfigureAwait(false);
            if (result?.Account == null || string.IsNullOrEmpty(result.Token) || result.Token.Length > 256)
                throw new InvalidDataException("Invalid sign-in response.");

            lock (gate)
            {
                cancellation.ThrowIfCancellationRequested();
                ClearSession();
                token = result.Token;
                session = new CancellationTokenSource();
            }
            return result.Account;
        }

        public Task<T> Public<T>(string method, string route, object body, string locale, CancellationToken cancellation) =>
            Send<T>(method, route, body, locale, null, cancellation);

        public Task<T> Authenticated<T>(string method, string route, object body, string locale, CancellationToken cancellation) =>
            WithSession((bearer, cancel) => Send<T>(method, route, body, locale, bearer, cancel), cancellation);

        private async Task<T> WithSession<T>(Func<string, CancellationToken, Task<T>> send, CancellationToken cancellation)
        {
            string snapshot;
            CancellationTokenSource linked;
            lock (gate)
            {
                snapshot = token;
                if (snapshot == null) throw new OnlineApiException(401, "sign_in_required");
                linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, session.Token);
            }

            using (linked)
            {
                try
                {
                    var value = await send(snapshot, linked.Token).ConfigureAwait(false);
                    linked.Token.ThrowIfCancellationRequested();
                    return value;
                }
                catch (OnlineApiException error) when (error.Status == 401)
                {
                    lock (gate) if (snapshot == token) ClearSession();
                    throw;
                }
            }
        }

        public async Task<bool> SignOut(string locale)
        {
            string previous;
            lock (gate)
            {
                previous = token;
                ClearSession();
            }
            if (previous == null) return true;
            try
            {
                await Send<object>("POST", "auth/logout", null, locale, previous, CancellationToken.None).ConfigureAwait(false);
                return true;
            }
            catch (Exception error) when (error is HttpRequestException || error is IOException || error is OperationCanceledException)
            {
                return error is OnlineApiException api && api.Status == 401;
            }
        }

        private void ClearSession()
        {
            token = null;
            session?.Cancel();
            session?.Dispose();
            session = null;
        }

        private async Task<T> Send<T>(string verb, string route, object body, string locale, string bearer, CancellationToken cancellation)
        {
            if (endpoint == null)
                throw new HttpRequestException("Online endpoint unavailable.");
            var url = new Uri(endpoint, "api/v1/" + route);
            if (!endpoint.IsBaseOf(url) || !url.AbsolutePath.StartsWith("/api/v1/", StringComparison.Ordinal))
                throw new InvalidDataException("Invalid API path.");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(TimeSpan.FromSeconds(body is CloudRequest ? 110 : body is LeaderboardUpload ? 30 : 8));
            using var request = new HttpRequestMessage(new HttpMethod(verb), url);
            request.Headers.AcceptLanguage.ParseAdd(locale);
            request.Headers.Accept.ParseAdd("application/json");
            if (bearer != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            if (body is CloudRequest transfer) PrepareUpload(request, transfer);
            else if (body is LeaderboardUpload submission)
            {
                request.Headers.Add("Idempotency-Key", submission.Key);
                using var sha = System.Security.Cryptography.SHA256.Create();
                request.Headers.Add("X-Content-SHA256", Digest(sha.ComputeHash(submission.Replay)));
                request.Content = new ByteArrayContent(submission.Replay);
                request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            }
            else if (body is CloudMutation mutation)
            {
                request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(mutation.ETag));
                if (mutation.Revision.HasValue)
                    request.Content = new StringContent(JsonConvert.SerializeObject(new { revision = mutation.Revision.Value }), Encoding.UTF8, "application/json");
            }
            else if (body != null) request.Content = new StringContent(JsonConvert.SerializeObject(body), Encoding.UTF8, "application/json");
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NoContent)
                return default;
            string json = await ReadJson(response.Content, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var error = JsonConvert.DeserializeObject<ErrorEnvelope>(json, PublicContentClient.Json)?.Error;
                var retry = response.Headers.RetryAfter;
                var retryDelay = retry?.Delta ?? (retry?.Date is DateTimeOffset until ? until - DateTimeOffset.UtcNow : (TimeSpan?)null);
                throw new OnlineApiException((int)response.StatusCode, error?.Code ?? "request_failed", error?.Details?.Current, retryDelay);
            }
            return JsonConvert.DeserializeObject<T>(json, PublicContentClient.Json);
        }

        private static async Task<string> ReadJson(HttpContent content, CancellationToken cancellation)
        {
            const int limit = 8 * 1024 * 1024;
            if (content.Headers.ContentLength > limit || content.Headers.ContentType?.MediaType != "application/json")
                throw new InvalidDataException("Invalid API response.");
            using var source = await content.ReadAsStreamAsync().ConfigureAwait(false);
            using var data = new MemoryStream();
            var buffer = new byte[16384];
            int count;
            while ((count = await source.ReadAsync(buffer, 0, buffer.Length, cancellation).ConfigureAwait(false)) > 0)
            {
                if (data.Length + count > limit) throw new InvalidDataException("API response is too large.");
                data.Write(buffer, 0, count);
            }
            return new UTF8Encoding(false, true).GetString(data.ToArray());
        }

        private sealed class SignInResult
        {
            public string Token { get; set; }
            public AccountView Account { get; set; }
        }

        private sealed class ErrorEnvelope
        {
            public ErrorDetails Error { get; set; }
        }

        private sealed class ErrorDetails
        {
            public string Code { get; set; }
            public ApiDetails Details { get; set; }
        }
    }

    public sealed class ApiDetails { public CloudVersion Current { get; set; } }

    public sealed class OnlineApiException : IOException
    {
        public readonly int Status;
        public readonly string Code;
        public readonly CloudVersion CloudCurrent;
        public readonly TimeSpan? RetryAfter;
        public OnlineApiException(int status, string code, CloudVersion current = null, TimeSpan? retryAfter = null) : base("Online request failed.")
        { Status = status; Code = code; CloudCurrent = current; RetryAfter = retryAfter; }
    }

    public sealed class AccountView
    {
        public long Id;
        public string Email;
        public bool Verified;
        public PlayerProfile Profile;
    }

    public sealed class PlayerProfile
    {
        public string Id, Handle, DisplayName, Bio, ProfileVisibility, StatisticsVisibility, CommentAccess;
        public int Avatar;
        public bool Searchable, CanWrite, CanSeeStatistics;
    }

    public sealed class DeviceSession
    {
        public long Id;
        public string Device, IssuedAt, LastUsedAt;
        public bool Current;
    }

    public sealed class FriendEntry
    {
        public long Id;
        public string State;
        public PlayerProfile Player;
    }

    public sealed class WallComment
    {
        public long Id;
        public PlayerProfile Author;
        public string Body, CreatedAt;
        public bool CanEdit, CanHide;
    }

    public sealed class OnlinePage<T>
    {
        public T[] Items;
        public string NextCursor;
    }
}
