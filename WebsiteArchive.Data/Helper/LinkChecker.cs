using System.Collections.Concurrent;
using System.Net;
using System.Runtime.ExceptionServices;
using WebsiteArchive.Data.Models;

namespace WebsiteArchive.Data.Helper {
    public class LinkChecker {
        private static readonly HttpClient _httpClient = new(new HttpClientHandler { AllowAutoRedirect = false }) {
            Timeout = TimeSpan.FromSeconds(5)
        };
        private readonly ConcurrentDictionary<string, CacheEntry> _cache = new(StringComparer.Ordinal);

        public async Task CheckLinkAsync(Link link, CancellationToken cancellationToken = default, Func<string, bool, Task>? checkProgress = null) {
            ArgumentNullException.ThrowIfNull(link);

            link.HttpStatusCode = null;
            link.RedirectUrl = "";
            link.CheckMessage = "";

            if (!Uri.TryCreate(link.Url, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)) {
                throw new ArgumentException("The link must have an absolute HTTP or HTTPS URL.", nameof(link));
            }

            var requestUri = new UriBuilder(uri) { Fragment = "" }.Uri;
            var entry = _cache.GetOrAdd(UrlComparison.GetKey(requestUri.AbsoluteUri), _ => new CacheEntry());
            await entry.Gate.WaitAsync(cancellationToken);

            try {
                entry.Failure?.Throw();

                if (entry.Result is null) {
                    if (checkProgress is not null) {
                        await checkProgress(requestUri.AbsoluteUri, true);
                    }

                    try {
                        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
                        using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

                        var redirectUrl = "";
                        if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location) {
                            redirectUrl = new Uri(requestUri, location).ToString();
                        }

                        entry.Result = new CheckResult(response.StatusCode, redirectUrl);
                    } catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested) {
                        entry.Failure = ExceptionDispatchInfo.Capture(ex);
                        throw;
                    } finally {
                        if (checkProgress is not null) {
                            await checkProgress(requestUri.AbsoluteUri, false);
                        }
                    }
                }

                link.HttpStatusCode = entry.Result.StatusCode;
                link.RedirectUrl = entry.Result.RedirectUrl;
            } finally {
                entry.Gate.Release();
            }
        }

        private sealed class CacheEntry {
            public SemaphoreSlim Gate { get; } = new(1, 1);
            public CheckResult? Result { get; set; }
            public ExceptionDispatchInfo? Failure { get; set; }
        }

        private sealed record CheckResult(HttpStatusCode StatusCode, string RedirectUrl);
    }
}
