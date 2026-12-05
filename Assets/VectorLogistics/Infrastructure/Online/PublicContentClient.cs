using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace VectorLogistics.Infrastructure
{
    public sealed partial class PublicContentClient
    {
        private const int PageBytes = 2 * 1024 * 1024;
        private const int EditionBytes = 32 * 1024 * 1024;
        private readonly Uri endpoint;
        private readonly string root;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly HttpClient http;

        internal static readonly JsonSerializerSettings Json = new JsonSerializerSettings
        {
            MaxDepth = 40,
            DateParseHandling = DateParseHandling.None
        };

        public bool Configured => endpoint != null;

        public PublicContentClient(string baseUrl, string cacheRoot) : this(baseUrl, cacheRoot, null) { }

        internal PublicContentClient(string baseUrl, string cacheRoot, HttpClient http)
        {
            endpoint = OnlineTransport.ParseEndpoint(baseUrl);
            this.http = http ?? OnlineTransport.For(endpoint);

            root = Path.Combine(cacheRoot, Digest(Utf8.GetBytes(endpoint?.AbsoluteUri ?? "offline")));
        }

        public async Task<PublicArticle> Article(string kind, string key, string locale, string ruleset, string build, CancellationToken token)
        {
            if (!ContentBlock.IsKey(key) || (kind != "help" && kind != "news"))
                throw new ArgumentException("Invalid article key.");
            string route = kind == "help" ? "help/articles/" : "news/";
            var body = await Request(route + key, locale, Compatibility(ruleset, build), token).ConfigureAwait(false);
            return ParseArticle(body, kind, key);
        }

        public async Task<ContentList> News(string locale, string ruleset, string build, string category,
            string query, string cursor, CancellationToken token)
        {
            var body = await Request("news", locale, Compatibility(ruleset, build) + Param("category", category) +
                Param("q", query) + Param("cursor", cursor), token).ConfigureAwait(false);
            return ParseList(body, "news");
        }

        public async Task<ContentList> SearchHelp(string locale, string ruleset, string build, string query, CancellationToken token)
        {
            var body = await Request("help/search", locale, Compatibility(ruleset, build) + Param("q", query), token).ConfigureAwait(false);
            return ParseList(body, "help");
        }

        private static ContentList ParseList(byte[] body, string kind)
        {
            var result = JsonConvert.DeserializeObject<ContentList>(Utf8.GetString(body), Json);
            if (result?.Items == null || result.Items.Length > 50 || result.Items.Any(item => item == null || !item.IsValid(kind)) ||
                (result.NextCursor != null && result.NextCursor.Length > 512))
                throw new InvalidDataException("Invalid content list.");
            return result;
        }

        private static PublicArticle ParseArticle(byte[] body, string kind, string key)
        {
            var article = JsonConvert.DeserializeObject<PublicArticle>(Utf8.GetString(body), Json);
            if (article == null || !article.IsValid(kind, key))
                throw new InvalidDataException("Invalid content article.");
            return article;
        }

        public ContentEdition CachedEdition(string locale, string ruleset, string build)
        {
            if (!Configured)
                return null;

            string path = CachePath("edition", locale, Compatibility(ruleset, build));
            return ReadEdition(path, locale) ?? ReadEdition(path + ".bak", locale);
        }

        public async Task<ContentEdition> UpdateEdition(string locale, string ruleset, string build, CancellationToken token)
        {
            string query = Compatibility(ruleset, build);
            var body = await Request("help/manifest", locale, query, token).ConfigureAwait(false);
            var manifest = JsonConvert.DeserializeObject<Manifest>(Utf8.GetString(body), Json);
            if (manifest == null || manifest.Schema != 1 || manifest.Version < 1 || manifest.Locale != locale ||
                manifest.Articles == null || manifest.Articles.Length == 0 || manifest.Articles.Length > 1000 ||
                manifest.Articles.Any(item => item == null || !item.IsValid("help") || item.Locale != locale || !IsDigest(item.Sha256)) ||
                manifest.Articles.Select(item => item.Key).Distinct().Count() != manifest.Articles.Length)
                throw new InvalidDataException("Invalid content manifest.");

            var local = CachedEdition(locale, ruleset, build);
            if (local?.Version == manifest.Version)
                return local;

            var articles = new List<PublicArticle>(manifest.Articles.Length);
            long bytes = 0;
            foreach (var item in manifest.Articles)
            {
                token.ThrowIfCancellationRequested();
                var document = await Request("help/articles/" + item.Key, locale, query, token).ConfigureAwait(false);
                bytes += document.Length;
                if (bytes > EditionBytes || Digest(document) != item.Sha256)
                    throw new InvalidDataException("Content checksum mismatch.");
                var article = ParseArticle(document, "help", item.Key);
                if (article.Revision != item.Revision || article.Locale != locale)
                    throw new InvalidDataException("Content changed during download.");
                articles.Add(article);
            }

            foreach (var media in manifest.Media ?? Array.Empty<ManifestMedia>())
            {
                if (media == null || !IsDigest(media.Sha256)) throw new InvalidDataException("Invalid media manifest.");
                await ImageBytes(media.Id, token, media.Sha256).ConfigureAwait(false);
            }
            var edition = new ContentEdition { Schema = 1, Version = manifest.Version, Locale = locale, Articles = articles.ToArray() };
            string path = CachePath("edition", locale, query);
            token.ThrowIfCancellationRequested();
            Directory.CreateDirectory(root);
            AtomicFileWriter.WriteStream(path, path + ".bak",
                stream => {
                    using var writer = new StreamWriter(stream, Utf8, 4096, true);
                    writer.Write(JsonConvert.SerializeObject(edition, Json));
                },
                file => RequireEdition(file, locale), null, file => RequireEdition(file, locale));
            return edition;
        }

        private static void RequireEdition(string path, string locale)
        {
            if (ReadEdition(path, locale) == null)
                throw new InvalidDataException("Invalid cached edition.");
        }

        private static ContentEdition ReadEdition(string path, string locale)
        {
            try
            {
                if (!File.Exists(path) || new FileInfo(path).Length > EditionBytes)
                    return null;
                return ContentEdition.Read(File.ReadAllText(path, Utf8), locale);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException ||
                error is JsonException || error is DecoderFallbackException)
            {
                return null;
            }
        }

        private async Task<byte[]> Request(string route, string locale, string query, CancellationToken token)
        {
            if (!Configured)
                throw new HttpRequestException("Online endpoint unavailable.");
            string path = CachePath(route, locale, query);
            var cached = ReadHttpCache(path);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(7));
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint, "api/v1/" + route + query));
            request.Headers.AcceptLanguage.ParseAdd(locale);
            request.Headers.Accept.ParseAdd("application/json");
            if (cached != null && EntityTagHeaderValue.TryParse(cached.ETag, out var tag))
                request.Headers.IfNoneMatch.Add(tag);

            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotModified && cached != null)
                return cached.Body;
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                TryDelete(path);
                throw new ContentMissingException();
            }
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentType?.MediaType != "application/json" ||
                response.Content.Headers.ContentLength > PageBytes)
                throw new InvalidDataException("Invalid content response.");
            using var source = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            using var destination = new MemoryStream();
            var buffer = new byte[16384];
            int count;
            while ((count = await source.ReadAsync(buffer, 0, buffer.Length, timeout.Token).ConfigureAwait(false)) != 0)
            {
                if (destination.Length + count > PageBytes)
                    throw new InvalidDataException("Content response is too large.");
                destination.Write(buffer, 0, count);
            }

            var body = destination.ToArray();
            if (response.Headers.ETag != null)
                TryWriteHttpCache(path, new CachedResponse { ETag = response.Headers.ETag.ToString(), Body = body });
            return body;
        }

        public ContentList CachedNews(string locale, string ruleset, string build, string category, string query, string cursor)
        {
            var cached = ReadHttpCache(CachePath("news", locale, Compatibility(ruleset, build) +
                Param("category", category) + Param("q", query) + Param("cursor", cursor)));
            try { return cached == null ? null : ParseList(cached.Body, "news"); }
            catch (Exception error) when (error is IOException || error is JsonException || error is DecoderFallbackException) { return null; }
        }

        public PublicArticle CachedStory(string key, string locale, string ruleset, string build)
        {
            var cached = ReadHttpCache(CachePath("news/" + key, locale, Compatibility(ruleset, build)));
            try { return cached == null ? null : ParseArticle(cached.Body, "news", key); }
            catch (Exception error) when (error is IOException || error is JsonException || error is DecoderFallbackException) { return null; }
        }

        private static bool IsDigest(string value) => value?.Length == 64 && value.All(c => char.IsDigit(c) || (c >= 'a' && c <= 'f'));

        private static string Digest(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        private string CachePath(string route, string locale, string query) =>
            Path.Combine(root, Digest(Utf8.GetBytes(route + "\n" + locale + "\n" + query)) + ".json");

        private static string Compatibility(string ruleset, string build) =>
            "?ruleset=" + Uri.EscapeDataString(ruleset ?? "") + Param("clientBuild", build);

        private static string Param(string key, string value) =>
            string.IsNullOrWhiteSpace(value) ? "" : "&" + key + "=" + Uri.EscapeDataString(value);

        private static CachedResponse ReadHttpCache(string path, int maximum = PageBytes)
        {
            try
            {
                if (!File.Exists(path) || new FileInfo(path).Length > 3L * maximum)
                    return null;
                var entry = JsonConvert.DeserializeObject<CachedResponse>(File.ReadAllText(path, Utf8), Json);
                return entry?.Body?.Length > 0 && entry.Body.Length <= maximum &&
                    entry.ETag == "\"" + Digest(entry.Body) + "\"" ? entry : null;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException ||
                error is JsonException || error is DecoderFallbackException)
            {
                return null;
            }
        }

        private void TryWriteHttpCache(string path, CachedResponse entry)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(root);
                File.WriteAllText(temp, JsonConvert.SerializeObject(entry, Json), Utf8);
                if (File.Exists(path))
                    File.Replace(temp, path, null);
                else
                    File.Move(temp, path);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            finally { TryDelete(temp); }
        }

        private static void TryDelete(string path)
        {
            try { File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private sealed class Manifest
        {
            public int Schema { get; set; }
            public long Version { get; set; }
            public string Locale { get; set; }
            public ManifestItem[] Articles { get; set; }
            public ManifestMedia[] Media { get; set; }
        }

        private sealed class ManifestMedia
        {
            public string Id { get; set; }
            public string Sha256 { get; set; }
        }

        private sealed class ManifestItem : ContentSummary
        {
            public string Sha256 { get; set; }
        }

        private sealed class CachedResponse
        {
            public string ETag { get; set; }
            public byte[] Body { get; set; }
        }
    }

    public sealed class ContentMissingException : IOException { }
}
