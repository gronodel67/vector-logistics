using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Tests
{
    public sealed class OnlineEditionTests
    {
        [TestCase("ru")]
        [TestCase("en")]
        public void RejectedManifestAndArticleLeaveInstalledEditionReadable(string locale)
        {
            string directory = Path.Combine(Path.GetTempPath(), "vl-edition-" + Guid.NewGuid().ToString("N"));
            using var provider = new ContentResponses(locale);
            using var http = new HttpClient(provider);
            var client = new PublicContentClient("https://content.example.test", directory, http);
            try
            {
                ContentEdition Update() => client.UpdateEdition(locale, "m4.1", "test", CancellationToken.None).GetAwaiter().GetResult();
                var installed = Update();
                Assert.That(installed.Version, Is.EqualTo(12));
                Assert.That(installed.Articles[0].Blocks[0].Anchor, Is.EqualTo("stops"));
                Assert.That(installed.Articles[0].Blocks[1].Alt, Is.EqualTo("Truck beside the stop"));

                provider.BadManifest = true;
                Assert.Throws<InvalidDataException>(() => Update());
                Assert.That(client.CachedEdition(locale, "m4.1", "test").Version, Is.EqualTo(12));

                provider.BadManifest = false;
                provider.Version = 13;
                provider.BadArticle = true;
                Assert.Throws<InvalidDataException>(() => Update());
                var prior = client.CachedEdition(locale, "m4.1", "test");
                Assert.That(prior.Version, Is.EqualTo(12));
                Assert.That(prior.Articles[0].Title, Is.EqualTo("Road route"));

                provider.BadArticle = false;
                var updated = Update();
                Assert.That(updated.Version, Is.EqualTo(13));
                Assert.That(client.CachedEdition(locale, "m4.1", "test").Version, Is.EqualTo(13));
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        private sealed class ContentResponses : HttpMessageHandler
        {
            private readonly string locale;
            public bool BadManifest, BadArticle;
            public int Version = 12;

            public ContentResponses(string language) { locale = language; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Assert.That(request.RequestUri.Query, Does.Contain("ruleset=m4.1"));
                Assert.That(request.Headers.AcceptLanguage.ToString(), Is.EqualTo(locale));
                string article = "{\"kind\":\"help\",\"key\":\"road-route\",\"locale\":\"" + locale
                    + "\",\"title\":\"Road route\",\"summary\":\"Plan a route\",\"category\":\"transport\",\"revision\":1,"
                    + "\"publishedAt\":\"2026-12-02T00:00:00Z\","
                    + "\"blocks\":[{\"type\":\"heading\",\"level\":2,\"anchor\":\"stops\",\"children\":[{\"type\":\"text\",\"text\":\"Stops\"}]},"
                    + "{\"type\":\"image\",\"mediaId\":\"34820a4a-9c5d-4c8b-8450-d08edf738f80\",\"alt\":\"Truck beside the stop\"}]}";
                using var sha = SHA256.Create();
                string digest = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(article))).Replace("-", "").ToLowerInvariant();
                string manifest = "{\"schema\":" + (BadManifest ? 99 : 1) + ",\"version\":" + Version + ",\"locale\":\"" + locale
                    + "\",\"articles\":[{\"kind\":\"help\",\"key\":\"road-route\",\"locale\":\"" + locale
                    + "\",\"title\":\"Road route\",\"summary\":\"Plan a route\",\"category\":\"transport\",\"revision\":1,"
                    + "\"publishedAt\":\"2026-12-02T00:00:00Z\",\"sha256\":\"" + digest + "\"}]}";
                string body = request.RequestUri.AbsolutePath.EndsWith("/manifest", StringComparison.Ordinal)
                    ? manifest : BadArticle ? article.Replace("Plan a route", "Corrupt") : article;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                });
            }
        }
    }
}
