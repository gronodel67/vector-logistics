using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace VectorLogistics.Infrastructure
{
    public sealed partial class GameAccountClient
    {
        private const long MaximumSaveBytes = 131L * 1024 * 1024;

        public Task<CloudVersion> UploadCloud(CloudRequest transfer, string locale, CancellationToken token) =>
            WithSession((bearer, cancel) => Send<CloudVersion>("PUT", "cloud/slots/" + Slot(transfer.SlotId),
                transfer, locale, bearer, cancel), token);

        private sealed class CloudMutation { public string ETag; public long? Revision; }

        public Task<CloudVersion> MutateCloudVersion(string verb, CloudVersion version, long? restore, string locale, CancellationToken token)
        {
            string route = "cloud/slots/" + Slot(version.CloudSlotId) + (restore.HasValue ? "/restore" : "");
            return Authenticated<CloudVersion>(verb, route, new CloudMutation { ETag = version.Etag, Revision = restore }, locale, token);
        }

        public Task DownloadCloud(CloudVersion version, string destination, string locale, CancellationToken token) =>
            WithSession(async (bearer, cancel) => {
                if (version.Deleted || version.Bytes < SaveValidator.HeaderLength || version.Bytes > MaximumSaveBytes ||
                    version.Sha256?.Length != 64 || version.Revision < 1)
                    throw new InvalidDataException("Invalid cloud metadata.");
                var route = "cloud/slots/" + Slot(version.CloudSlotId) + "/versions/" + version.Revision + "/content";
                using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint, "api/v1/" + route));
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
                request.Headers.AcceptLanguage.ParseAdd(locale);
                request.Headers.Accept.ParseAdd("application/octet-stream");
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                timeout.CancelAfter(TimeSpan.FromSeconds(110));
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                    throw new OnlineApiException((int)response.StatusCode, "cloud_download_failed");
                if (response.Content.Headers.ContentLength != version.Bytes || response.Headers.ETag?.ToString() != version.Etag ||
                    response.Content.Headers.ContentType?.MediaType != "application/octet-stream")
                    throw new InvalidDataException("Invalid cloud response.");
                using var source = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                using var file = new FileStream(destination, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536, true);
                using var sha = SHA256.Create();
                byte[] buffer = new byte[65536];
                long total = 0;
                int count;
                while ((count = await source.ReadAsync(buffer, 0, buffer.Length, timeout.Token).ConfigureAwait(false)) != 0)
                {
                    total += count;
                    if (total > version.Bytes) throw new InvalidDataException("Cloud data is too large.");
                    sha.TransformBlock(buffer, 0, count, buffer, 0);
                    await file.WriteAsync(buffer, 0, count, timeout.Token).ConfigureAwait(false);
                }
                sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                if (total != version.Bytes || Digest(sha.Hash) != version.Sha256)
                    throw new InvalidDataException("Cloud checksum mismatch.");
                file.Flush(true);
                return true;
            }, token);

        private static void PrepareUpload(HttpRequestMessage request, CloudRequest transfer)
        {
            var stream = new FileStream(transfer.Snapshot, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true);
            request.Content = new StreamContent(stream, 65536);
            request.Content.Headers.ContentLength = stream.Length;
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            request.Headers.Add("Idempotency-Key", transfer.IdempotencyKey);
            request.Headers.Add("X-Content-SHA256", transfer.Sha256);
            var raw = JsonConvert.SerializeObject(transfer.Metadata, new JsonSerializerSettings {
                ContractResolver = new CamelCasePropertyNamesContractResolver(),
                NullValueHandling = NullValueHandling.Ignore
            });
            request.Headers.Add("X-VL-Slot-Metadata",
                Convert.ToBase64String(Encoding.UTF8.GetBytes(raw)).TrimEnd('=').Replace('+', '-').Replace('/', '_'));
            if (transfer.Etag == null)
                request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Any);
            else
                request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(transfer.Etag));
        }

        private static string Slot(string id) => Guid.TryParseExact(id, "D", out var guid)
            ? guid.ToString("D") : throw new InvalidDataException("Invalid cloud slot.");

        internal static string Digest(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
    }
}
