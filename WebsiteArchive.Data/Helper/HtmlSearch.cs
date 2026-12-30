using HtmlAgilityPack;
using WebsiteArchive.Data.Models;

namespace WebsiteArchive.Data.Helper {
    public sealed class HtmlSearch {
        public sealed record SearchMatch(string PageUrl, string Before, string Match, string After);
        public sealed record SearchProgress(string CurrentPage, int Processed, int Queued);
        public sealed record SearchResult(IReadOnlyList<SearchMatch> Matches, IReadOnlyList<string> Failures, int PagesSearched);

        private static readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(30) };

        public async Task<SearchResult> SearchAsync(IEnumerable<string> sourceUrls, string searchText, bool spider, Action<SearchProgress>? progress = null, CancellationToken cancellationToken = default) {
            ArgumentException.ThrowIfNullOrEmpty(searchText);
            ArgumentNullException.ThrowIfNull(sourceUrls);
            var queue = new Queue<Uri>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var matches = new List<SearchMatch>();
            var failures = new List<string>();
            var processed = 0;
            var searched = 0;

            void Enqueue(Uri uri) {
                if (!IsHttp(uri)) return;
                var withoutFragment = new UriBuilder(uri) { Fragment = string.Empty }.Uri;
                if (seen.Add(UrlComparison.GetKey(withoutFragment.AbsoluteUri))) queue.Enqueue(withoutFragment);
            }

            foreach (var source in sourceUrls) {
                if (Uri.TryCreate(source, UriKind.Absolute, out var uri) && IsHttp(uri)) Enqueue(uri);
                else failures.Add($"{source}: Invalid HTTP or HTTPS URL.");
            }

            while (queue.TryDequeue(out var page)) {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Invoke(new SearchProgress(page.AbsoluteUri, processed, queue.Count));
                try {
                    using var response = await _httpClient.GetAsync(page, cancellationToken);
                    response.EnsureSuccessStatusCode();
                    var html = await response.Content.ReadAsStringAsync(cancellationToken);
                    var effectiveUri = response.RequestMessage?.RequestUri ?? page;
                    searched++;
                    var position = 0;
                    while (position <= html.Length - searchText.Length) {
                        var index = html.IndexOf(searchText, position, StringComparison.OrdinalIgnoreCase);
                        if (index < 0) break;
                        var start = Math.Max(0, index - 100);
                        var end = (int)Math.Min(html.Length, (long)index + searchText.Length + 100);
                        matches.Add(new SearchMatch(page.AbsoluteUri, html[start..index], html.Substring(index, searchText.Length), html[(index + searchText.Length)..end]));
                        position = index + 1;
                    }
                    if (spider && string.Equals(effectiveUri.Host, page.Host, StringComparison.OrdinalIgnoreCase)) {
                        var document = new HtmlDocument();
                        document.LoadHtml(html);
                        var nodes = document.DocumentNode.SelectNodes("//a[@href] | //iframe[@src]");
                        if (nodes is not null) {
                            foreach (var node in nodes) {
                                var attribute = node.Name.Equals("a", StringComparison.OrdinalIgnoreCase) ? "href" : "src";
                                var raw = HtmlEntity.DeEntitize(node.GetAttributeValue(attribute, string.Empty)).Trim();
                                if (raw.Length == 0 || raw.StartsWith('#') || !Uri.TryCreate(effectiveUri, raw, out var target) || !IsHttp(target)
                                    || !string.Equals(target.Host, page.Host, StringComparison.OrdinalIgnoreCase)) continue;
                                var type = HtmlLinkExtractor.GetLinkType(node.Name, target);
                                if (type is LinkTypeEnum.Page or LinkTypeEnum.Frame) Enqueue(target);
                            }
                        }
                    }
                } catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
                    throw;
                } catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException or InvalidOperationException) {
                    failures.Add($"{page.AbsoluteUri}: {ex.Message}");
                } finally {
                    processed++;
                }
            }

            return new SearchResult(matches, failures, searched);
        }

        private static bool IsHttp(Uri uri) => uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;
    }
}
