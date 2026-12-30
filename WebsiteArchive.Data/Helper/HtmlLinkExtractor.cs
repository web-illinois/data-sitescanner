using HtmlAgilityPack;
using WebsiteArchive.Data.Models;

namespace WebsiteArchive.Data.Helper {
    public class HtmlLinkExtractor {
        private static readonly HttpClient _httpClient = new();
        private readonly LinkChecker _linkChecker = new();

        private static readonly Dictionary<string, string> _attributeNames = new(StringComparer.OrdinalIgnoreCase) {
            { "a", "href" },
            { "img", "src" },
            { "iframe", "src" },
            { "link", "href" },
            { "script", "src" },
            { "il-card", "src" },
            { "il-clickable-card", "src" },
            { "il-image-feature", "src" }
        };

        private static readonly Dictionary<string, LinkTypeEnum> _documentTypes = new(StringComparer.OrdinalIgnoreCase) {
            { "a", LinkTypeEnum.Page },
            { "img", LinkTypeEnum.Image },
            { "iframe", LinkTypeEnum.Frame },
            { "link", LinkTypeEnum.Style },
            { "script", LinkTypeEnum.Script },
            { "il-card", LinkTypeEnum.Image },
            { "il-clickable-card", LinkTypeEnum.Image },
            { "il-image-feature", LinkTypeEnum.Image }
        };

        public async Task<List<Link>> ExtractLinksAsync(string url, CancellationToken cancellationToken = default, Func<string, bool, Task>? checkProgress = null, bool checkLinks = false) {
            ArgumentException.ThrowIfNullOrWhiteSpace(url);

            if (!Uri.TryCreate(url, UriKind.Absolute, out var baseUri)) {
                throw new ArgumentException("The URL must be an absolute URL.", nameof(url));
            }

            var html = await _httpClient.GetStringAsync(baseUri, cancellationToken);

            var htmlDocument = new HtmlDocument();
            htmlDocument.LoadHtml(html);

            var links = new List<Link>();
            var seenLinks = new HashSet<(string Url, LinkTypeEnum Type, LinkLocationEnum Location)>();
            var nodes = htmlDocument.DocumentNode.SelectNodes("//a[@href] | //img[@src] | //iframe[@src] | //link[@href] | //script[@src] | //il-card[@src] | //il-clickable-card[@src] | //il-image-feature[@src]");

            if (nodes is null) {
                return links;
            }

            var parentLink = new Link { Url = baseUri.ToString(), IsInternal = true, Type = LinkTypeEnum.Page };
            foreach (var node in nodes) {
                if (!_attributeNames.TryGetValue(node.Name, out var attributeName)) {
                    continue;
                }
                var rawLink = node.GetAttributeValue(attributeName, string.Empty).Trim();

                if (string.IsNullOrWhiteSpace(rawLink)
                    || rawLink.StartsWith("#", StringComparison.Ordinal)
                    || rawLink.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }

                if (!Uri.TryCreate(baseUri, rawLink, out var resolvedUri)) {
                    continue;
                }

                var resolvedUriHost = HostForWebAndPublish.GetHostForWebAndPublish(resolvedUri.ToString());
                var baseUriHost = HostForWebAndPublish.GetHostForWebAndPublish(baseUri.ToString());

                var isInternal = (resolvedUri.Scheme == Uri.UriSchemeHttp || resolvedUri.Scheme == Uri.UriSchemeHttps)
                    && string.Equals(resolvedUriHost, baseUriHost, StringComparison.OrdinalIgnoreCase);
                var linkUrl = resolvedUri.ToString();
                var linkType = GetLinkType(node.Name, resolvedUri);
                var location = GetLinkLocation(node);
                if (!seenLinks.Add((UrlComparison.GetKey(linkUrl), linkType, location))) {
                    continue;
                }

                links.Add(new Link {
                    Url = linkUrl,
                    IsInternal = isInternal,
                    IsHref = attributeName == "href",
                    Type = linkType,
                    Location = location,
                    ParentLink = parentLink
                });
            }

            if (!checkLinks) {
                return links;
            }

            await Parallel.ForEachAsync(links, new ParallelOptions {
                MaxDegreeOfParallelism = 8,
                CancellationToken = cancellationToken
            }, async (link, token) => {
                if (!Uri.TryCreate(link.Url, UriKind.Absolute, out var linkUri)
                    || (linkUri.Scheme != Uri.UriSchemeHttp && linkUri.Scheme != Uri.UriSchemeHttps)) {
                    link.CheckMessage = "Not checked: non-HTTP URL.";
                    return;
                }

                try {
                    await _linkChecker.CheckLinkAsync(link, token, checkProgress);
                } catch (HttpRequestException ex) {
                    link.CheckMessage = $"Check failed: {ex.Message}";
                } catch (IOException ex) {
                    link.CheckMessage = $"Check failed: {ex.Message}";
                } catch (OperationCanceledException) when (!token.IsCancellationRequested) {
                    link.CheckMessage = "Check failed: request timed out.";
                }
            });

            return links;
        }

        private static LinkLocationEnum GetLinkLocation(HtmlNode node) {
            for (var ancestor = node.ParentNode; ancestor is not null; ancestor = ancestor.ParentNode) {
                switch (ancestor.Name.ToLowerInvariant()) {
                    case "header":
                    case "ilw-header":
                        return LinkLocationEnum.Header;
                    case "footer":
                    case "ilw-footer":
                        return LinkLocationEnum.Footer;
                    case "main":
                        return LinkLocationEnum.Main;
                    case "body":
                        return LinkLocationEnum.Body;
                    case "head":
                        return LinkLocationEnum.Head;
                }
            }

            return LinkLocationEnum.Other;
        }

        internal static LinkTypeEnum GetLinkType(string nodeName, Uri resolvedUri) {
            if (nodeName.Equals("a", StringComparison.OrdinalIgnoreCase)) {
                if (resolvedUri.Scheme.Equals(Uri.UriSchemeMailto, StringComparison.OrdinalIgnoreCase)) {
                    return LinkTypeEnum.Email;
                }

                if (resolvedUri.Scheme.Equals("tel", StringComparison.OrdinalIgnoreCase)) {
                    return LinkTypeEnum.Telephone;
                }

                if (IsDocumentLink(resolvedUri)) {
                    return LinkTypeEnum.Document;
                }
            }

            return _documentTypes.TryGetValue(nodeName.ToLowerInvariant(), out var documentType) ? documentType : LinkTypeEnum.Other;
        }

        private static bool IsDocumentLink(Uri resolvedUri) {
            var path = resolvedUri.AbsolutePath;
            var extension = Path.GetExtension(path);

            if (string.IsNullOrWhiteSpace(extension)) {
                return false;
            }

            return extension.ToLowerInvariant() switch {
                ".pdf" or ".doc" or ".docx" or ".xls" or ".xlsx" or ".ppt" or ".pptx"
                    or ".txt" or ".rtf" or ".csv" or ".zip" or ".rar" or ".7z" => true,
                _ => false
            };
        }

    }
}
