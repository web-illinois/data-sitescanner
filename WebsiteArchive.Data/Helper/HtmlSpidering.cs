using WebsiteArchive.Data.Models;

namespace WebsiteArchive.Data.Helper {
    public class HtmlSpidering {
        public sealed record CrawlProgress(string CurrentPage, int QueueCount, int RemainingCount, int VisitedCount);

        private readonly HtmlLinkExtractor _extractor;

        public HtmlSpidering(HtmlLinkExtractor extractor) {
            _extractor = extractor;
        }

        public Task<List<Link>> CrawlInternalLinksAsync(string url, CancellationToken cancellationToken = default) {
            return CrawlInternalLinksAsync(url, null, cancellationToken);
        }

        public async Task<List<Link>> CrawlInternalLinksAsync(string url, Action<CrawlProgress>? progressCallback, CancellationToken cancellationToken = default, bool internalHrefsOnly = false, Func<string, bool, Task>? checkProgress = null, bool checkLinks = false, Action<string>? pageVisited = null) {
            ArgumentException.ThrowIfNullOrWhiteSpace(url);

            if (!Uri.TryCreate(url, UriKind.Absolute, out var startUri)) {
                throw new ArgumentException("The URL must be an absolute URL.", nameof(url));
            }

            var pagesToVisit = new Queue<string>();
            var visitedPages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var queuedPages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var discoveredLinks = new List<Link>();
            var seenLinks = new HashSet<(string Url, LinkTypeEnum Type, string ParentUrl, LinkLocationEnum Location)>();

            var startPage = startUri.ToString();
            pagesToVisit.Enqueue(startPage);
            queuedPages.Add(UrlComparison.GetKey(startPage));
            progressCallback?.Invoke(new CrawlProgress(startPage, pagesToVisit.Count, pagesToVisit.Count, visitedPages.Count));

            while (pagesToVisit.Count > 0) {
                cancellationToken.ThrowIfCancellationRequested();

                var currentPage = pagesToVisit.Dequeue();
                var currentPageKey = UrlComparison.GetKey(currentPage);
                queuedPages.Remove(currentPageKey);
                progressCallback?.Invoke(new CrawlProgress(currentPage, pagesToVisit.Count, pagesToVisit.Count, visitedPages.Count));

                if (!visitedPages.Add(currentPageKey)) {
                    continue;
                }

                List<Link> pageLinks;
                try {
                    pageLinks = await _extractor.ExtractLinksAsync(currentPage, cancellationToken, checkProgress, checkLinks);
                } catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
                    throw;
                } catch {
                    continue;
                }

                pageVisited?.Invoke(currentPage);

                foreach (var link in pageLinks) {
                    Console.WriteLine(link.ToString());
                    if ((!internalHrefsOnly || (link.IsInternal && link.IsHref))
                        && seenLinks.Add((UrlComparison.GetKey(link.Url), link.Type, currentPageKey, link.Location))) {
                        discoveredLinks.Add(link);
                    }

                    if (!link.IsInternal || !ShouldSpider(link.Type)) {
                        continue;
                    }

                    if (!Uri.TryCreate(link.Url, UriKind.Absolute, out var nextPageUri)) {
                        continue;
                    }

                    if (!nextPageUri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                        && !nextPageUri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) {
                        continue;
                    }

                    var nextPage = nextPageUri.ToString();
                    var nextPageKey = UrlComparison.GetKey(nextPage);
                    if (visitedPages.Contains(nextPageKey) || queuedPages.Contains(nextPageKey)) {
                        continue;
                    }

                    pagesToVisit.Enqueue(nextPage);
                    queuedPages.Add(nextPageKey);
                    progressCallback?.Invoke(new CrawlProgress(currentPage, pagesToVisit.Count, pagesToVisit.Count, visitedPages.Count));
                }
            }

            return discoveredLinks;
        }

        private static bool ShouldSpider(LinkTypeEnum linkType) {
            return linkType is LinkTypeEnum.Page or LinkTypeEnum.Frame;
        }
    }
}
