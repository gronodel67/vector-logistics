using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace VectorLogistics.Infrastructure
{
    public sealed partial class PublicContentClient
    {
        private const int ImageLimit = 8 * 1024 * 1024;

        public async Task<byte[]> ImageBytes(string id, CancellationToken token, string expected = null)
        {
            if (!Guid.TryParseExact(id, "D", out var guid)) throw new InvalidDataException("Invalid media ID.");
            string route = "media/" + guid.ToString("D");
            string path = CachePath(route, "", "");
            var cached = ReadHttpCache(path, ImageLimit);
            if (cached != null && (expected == null || Digest(cached.Body) == expected))
            {
                ValidatePng(cached.Body);
                return cached.Body;
            }
            if (!Configured) throw new HttpRequestException("Online endpoint unavailable.");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(7));
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint, route));
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound) throw new ContentMissingException();
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > ImageLimit || response.Content.Headers.ContentType?.MediaType != "image/png")
                throw new InvalidDataException("Invalid media response.");
            using var source = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            using var sink = new MemoryStream();
            var buffer = new byte[16384];
            int count;
            while ((count = await source.ReadAsync(buffer, 0, buffer.Length, timeout.Token).ConfigureAwait(false)) > 0)
            {
                if (sink.Length + count > ImageLimit) throw new InvalidDataException("Illustration is too large.");
                sink.Write(buffer, 0, count);
            }
            byte[] data = sink.ToArray();
            ValidatePng(data);
            string hash = Digest(data);
            if (expected != null && hash != expected) throw new InvalidDataException("Illustration hash mismatch.");
            TryWriteHttpCache(path, new CachedResponse { ETag = "\"" + hash + "\"", Body = data });
            return data;
        }

        private static void ValidatePng(byte[] bytes)
        {
            if (bytes.Length < 33 || bytes[0] != 137 || bytes[1] != 80 || bytes[2] != 78 || bytes[3] != 71 ||
                bytes[12] != 'I' || bytes[13] != 'H' || bytes[14] != 'D' || bytes[15] != 'R')
                throw new InvalidDataException("Invalid PNG header.");
            int Read(int offset) => (bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3];
            int width = Read(16), height = Read(20);
            if (width <= 0 || height <= 0 || width > 2560 || height > 2560 || width * height > 5000000)
                throw new InvalidDataException("Illustration is too large.");
        }
    }
}
