using System;
using System.Linq;
using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;

namespace VectorLogistics.Infrastructure
{
    internal static class OnlineTransport
    {
        private const string StagingHost = "100.98.175.55";
        private static readonly HttpClient Standard = Create(null, null);
        private static readonly HttpClient Tailnet = Create(new Uri("http://" + StagingHost), null);
        private static readonly object Gate = new object();
        private static HttpClient loopback;
        private static string activePin;
        private static Uri activeEndpoint;

        internal static string ConfiguredUrl
        {
            get
            {
                string configured = Environment.GetEnvironmentVariable("VL_ONLINE_URL");
#if VL_TAILNET_STAGING
                return configured ?? "http://" + StagingHost;
#else
                return configured;
#endif
            }
        }

        internal static Uri ParseEndpoint(string value)
        {
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.UserInfo.Length != 0 ||
                uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0)
                return null;
#if UNITY_EDITOR || VL_TAILNET_STAGING
            if (IsTailnet(uri)) return uri;
#endif
            return uri.Scheme == Uri.UriSchemeHttps ? uri : null;
        }

        private static bool IsTailnet(Uri uri) =>
            uri != null && uri.Scheme == Uri.UriSchemeHttp && uri.Host == StagingHost && uri.IsDefaultPort;

        internal static HttpClient For(Uri endpoint)
        {
            if (IsTailnet(endpoint)) return Tailnet;
            string pin = Environment.GetEnvironmentVariable("VL_ONLINE_LOOPBACK_CERT_SHA256");
            if (endpoint?.Host != "localhost" || pin == null || pin.Length != 64 || !pin.All(Uri.IsHexDigit))
                return Standard;
            lock (Gate)
            {
                if (loopback == null || activePin != pin || activeEndpoint != endpoint)
                {
                    loopback = Create(endpoint, pin);
                    activePin = pin;
                    activeEndpoint = endpoint;
                }
                return loopback;
            }
        }

        private static HttpClient Create(Uri endpoint, string pin)
        {
            var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
            if (endpoint == null)
                return new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            handler.UseProxy = false;
            // Standalone Mono may supply a relative URI in the TLS callback.
            // Verify the actual outgoing origin before calling the native handler.
            if (pin != null)
                handler.ServerCertificateCustomValidationCallback = (_, certificate, __, errors) =>
                    IsPinnedCertificate(pin, certificate, errors, DateTime.UtcNow);
            return new HttpClient(new OriginGuard(endpoint, handler)) { Timeout = Timeout.InfiniteTimeSpan };
        }

        private static bool IsPinnedCertificate(string pin, X509Certificate2 certificate,
            SslPolicyErrors errors, DateTime utcNow)
        {
            if (certificate == null ||
                (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) != SslPolicyErrors.None ||
                utcNow < certificate.NotBefore.ToUniversalTime() || utcNow > certificate.NotAfter.ToUniversalTime())
                return false;
            using var sha = SHA256.Create();
            string actualPin = BitConverter.ToString(sha.ComputeHash(certificate.RawData)).Replace("-", "");
            return string.Equals(pin, actualPin, StringComparison.OrdinalIgnoreCase);
        }

        private sealed class OriginGuard : DelegatingHandler
        {
            private readonly Uri endpoint;

            public OriginGuard(Uri endpoint, HttpMessageHandler inner) : base(inner) { this.endpoint = endpoint; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
            {
                var uri = request.RequestUri;
                if (uri?.IsAbsoluteUri != true || uri.Scheme != endpoint.Scheme || uri.Host != endpoint.Host ||
                    uri.Port != endpoint.Port || uri.UserInfo.Length != 0)
                    throw new HttpRequestException("Request does not match the closed staging origin.");

                return base.SendAsync(request, cancellation);
            }
        }
    }
}
