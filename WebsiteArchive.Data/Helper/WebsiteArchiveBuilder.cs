using HtmlAgilityPack;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text;
using WebsiteArchive.Data.Models;

namespace WebsiteArchive.Data.Helper {
    public sealed class WebsiteArchiveBuilder {
        public sealed record ArchiveProgress(string Url, int Completed, int Queued);
        public sealed record ArchiveResult(byte[] Content, int FileCount, IReadOnlyList<string> Failures);

        private const int MaxFiles = 1000;
        private const long MaxFileBytes = 20 * 1024 * 1024;
        private const long MaxTotalBytes = 100 * 1024 * 1024;
        private static readonly HttpClient _client = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };
        private static readonly HashSet<string> _documentExtensions = new(StringComparer.OrdinalIgnoreCase) {
            ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".rtf", ".csv", ".zip", ".rar", ".7z"
        };

        public async Task<ArchiveResult> CreateAsync(IEnumerable<string> sourceUrls, bool spider, ArchiveParameters archiveParameters, Action<ArchiveProgress>? progress = null, CancellationToken cancellationToken = default) {
            var archiveDate = DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            var sources = sourceUrls.Select(url => new Uri(url, UriKind.Absolute)).ToList();
            if (sources.Count == 0 || sources.Any(uri => !IsHttp(uri))) {
                throw new ArgumentException("At least one absolute HTTP or HTTPS URL is required.", nameof(sourceUrls));
            }
            if (sources.Select(uri => uri.IdnHost).Distinct(StringComparer.OrdinalIgnoreCase).Skip(1).Any()) {
                throw new ArgumentException("All source URLs must have the same host.", nameof(sourceUrls));
            }

            var queue = new Queue<Item>();
            var items = new Dictionary<string, Item>(StringComparer.Ordinal);
            var pagePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var failures = new List<string>();
            long totalBytes = 0;
            var completed = 0;

            void Enqueue(Uri uri, ResourceKind kind, string allowedHost) {
                var realUriHost = HostForWebAndPublish.GetHostForWebAndPublish(uri.ToString());
                var realAllowedHost = HostForWebAndPublish.GetHostForWebAndPublish(allowedHost);
                if (kind == ResourceKind.Reference || !IsHttp(uri) || !string.Equals(realUriHost, realAllowedHost, StringComparison.OrdinalIgnoreCase)) return;
                var key = Key(uri);
                if (items.ContainsKey(key)) return;
                if (items.Count >= MaxFiles) {
                    if (!failures.Contains("Resource limit reached (1,000 URLs).")) failures.Add("Resource limit reached (1,000 URLs).");
                    return;
                }
                var item = new Item(new Uri(key), kind, items.Count + 1);
                items.Add(key, item);
                queue.Enqueue(item);
            }

            foreach (var source in sources) Enqueue(source, ResourceKind.Page, HostForWebAndPublish.GetHostForWebAndPublish(source));

            while (queue.TryDequeue(out var item)) {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Invoke(new ArchiveProgress(item.Url.AbsoluteUri, completed, queue.Count));
                try {
                    var (content, mediaType, encoding, finalUri) = await DownloadAsync(item.Url, Math.Min(MaxFileBytes, MaxTotalBytes - totalBytes), cancellationToken);
                    totalBytes += content.Length;
                    item.FinalUri = finalUri;
                    item.Content = content;
                    item.Encoding = encoding;
                    item.MediaType = mediaType;
                    item.Kind = item.Kind == ResourceKind.Page ? ResourceKind.Page : IsCss(mediaType, finalUri) ? ResourceKind.Css : ResourceKind.Asset;
                    item.Path = item.Kind == ResourceKind.Page
                        ? GetPagePath(finalUri)
                        : $"assets/{item.Number:D6}{Extension(item.Kind, finalUri, mediaType)}";
                    if (item.Kind == ResourceKind.Page && pagePaths.Any(path =>
                        string.Equals(path, item.Path, StringComparison.OrdinalIgnoreCase)
                        || path.StartsWith(item.Path + "/", StringComparison.OrdinalIgnoreCase)
                        || item.Path.StartsWith(path + "/", StringComparison.OrdinalIgnoreCase))) {
                        throw new InvalidOperationException($"Archive path '{item.Path}' is already used by another page.");
                    }

                    if (item.Kind == ResourceKind.Page) {
                        var document = ParseHtml(item);
                        ProcessHtml(document, item.FinalUri, (url, kind) => { if (kind != ResourceKind.Page || spider) Enqueue(url, kind, HostForWebAndPublish.GetHostForWebAndPublish(item.FinalUri)); return null; }, false);
                        pagePaths.Add(item.Path);
                    } else if (item.Kind == ResourceKind.Css) {
                        CssReferences.Rewrite(ReadText(item), value => { if (TryResolve(item.FinalUri, value, out var uri)) Enqueue(uri, ResourceKind.Asset, HostForWebAndPublish.GetHostForWebAndPublish(item.FinalUri)); return null; });
                    }
                    if (!items.ContainsKey(Key(finalUri))) items.Add(Key(finalUri), item);
                } catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
                    throw;
                } catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException or InvalidOperationException or ArgumentException or TimeoutException) {
                    item.Content = null;
                    item.Path = null;
                    failures.Add($"{item.Url}: {ex.Message}");
                } finally {
                    completed++;
                }
            }

            var pages = items.Values.Distinct().Where(item => item.Kind == ResourceKind.Page && item.Path is not null).ToList();
            var occupiedPaths = new HashSet<string>(pages.Select(item => item.Path!), StringComparer.OrdinalIgnoreCase);
            var pageCopies = new Dictionary<Item, Dictionary<Item, string>>();
            var copyCount = 0;
            long copiedBytes = 0;
            foreach (var page in pages) {
                var copies = new Dictionary<Item, string>();
                pageCopies.Add(page, copies);
                var processed = new HashSet<Item>();
                var pending = new Queue<Item>();
                var pagePath = page.Path!;
                var pageDirectory = pagePath[..(pagePath.LastIndexOf('/') + 1)];

                void Include(Uri uri, ResourceKind kind) {
                    if (kind is ResourceKind.Page or ResourceKind.Reference || !items.TryGetValue(Key(uri), out var target)
                        || target.Path is null || target.Content is null || target.Kind == ResourceKind.Page || !processed.Add(target)) return;
                    try {
                        var filename = GetResourceFileName(target);
                        var path = pageDirectory + filename;
                        if (path.Length > 240 || occupiedPaths.Any(existing =>
                            string.Equals(existing, path, StringComparison.OrdinalIgnoreCase)
                            || existing.StartsWith(path + "/", StringComparison.OrdinalIgnoreCase)
                            || path.StartsWith(existing + "/", StringComparison.OrdinalIgnoreCase))) {
                            throw new InvalidOperationException($"Archive path '{path}' is already used or too long.");
                        }
                        if (copyCount >= MaxFiles || copiedBytes + target.Content.Length > MaxTotalBytes) {
                            throw new InvalidOperationException("Archive copy limit reached (1,000 files or 100 MB).");
                        }
                        occupiedPaths.Add(path);
                        copies.Add(target, path);
                        copyCount++;
                        copiedBytes += target.Content.Length;
                        if (target.Kind == ResourceKind.Css) pending.Enqueue(target);
                    } catch (InvalidOperationException ex) {
                        failures.Add($"{target.Url} (referenced by {page.Url}): {ex.Message}");
                    }
                }

                ProcessHtml(ParseHtml(page), page.FinalUri!, (uri, kind) => { Include(uri, kind); return null; }, false);
                while (pending.TryDequeue(out var css)) {
                    CssReferences.Rewrite(ReadText(css), value => {
                        if (TryResolve(css.FinalUri!, value, out var uri)) Include(uri, ResourceKind.Asset);
                        return null;
                    });
                }
            }

            using var output = new MemoryStream();
            using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true)) {
                foreach (var page in pages) {
                    cancellationToken.ThrowIfCancellationRequested();
                    var copies = pageCopies[page];
                    string Resolve(Uri uri, string currentPath) {
                        if (!items.TryGetValue(Key(uri), out var target) || target.Path is null) return uri.AbsoluteUri;
                        var destination = target.Kind == ResourceKind.Page ? target.Path : copies.GetValueOrDefault(target);
                        return destination is null ? uri.AbsoluteUri : RelativeUrl(currentPath, destination) + uri.Fragment;
                    }
                    using (var entryStream = zip.CreateEntry(page.Path!, CompressionLevel.Optimal).Open()) {
                        var document = ParseHtml(page);
                        ProcessHtml(document, page.FinalUri!, (url, _) => Resolve(url, page.Path!), true);
                        if (archiveParameters.SetNoCrawl) {
                            ArchiveNotice.AddNoIndex(document);
                        }
                        if (archiveParameters.SetArchiveMessage) {
                            ArchiveNotice.Add(document, archiveDate, archiveParameters.ArchiveMessage);
                        }
                        using var writer = new StreamWriter(entryStream, new UTF8Encoding(false));
                        document.Save(writer);
                    }
                    foreach (var (item, path) in copies) {
                        cancellationToken.ThrowIfCancellationRequested();
                        using var entryStream = zip.CreateEntry(path, CompressionLevel.Optimal).Open();
                        if (item.Kind == ResourceKind.Css) {
                            var css = CssReferences.Rewrite(ReadText(item), value => TryResolve(item.FinalUri!, value, out var uri) ? Resolve(uri, path) : null);
                            using var writer = new StreamWriter(entryStream, new UTF8Encoding(false));
                            writer.Write(css);
                        } else {
                            entryStream.Write(item.Content!);
                        }
                    }
                }
            }

            return new ArchiveResult(output.ToArray(), pages.Count + copyCount, failures);
        }

        private static async Task<(byte[] Content, string? MediaType, Encoding Encoding, Uri FinalUri)> DownloadAsync(Uri url, long limit, CancellationToken token) {
            if (limit <= 0) throw new InvalidOperationException("Archive size limit reached (100 MB).");
            var current = url;
            for (var redirects = 0; redirects <= 10; redirects++) {
                using var response = await _client.GetAsync(current, HttpCompletionOption.ResponseHeadersRead, token);
                if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location) {
                    var next = new Uri(current, location);
                    if (!IsHttp(next) || !string.Equals(next.Host, url.Host, StringComparison.OrdinalIgnoreCase)) throw new HttpRequestException("Redirect to a different host was not downloaded.");
                    current = next;
                    continue;
                }
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength > limit) throw new InvalidOperationException("Resource exceeds the archive size limit.");
                using var input = await response.Content.ReadAsStreamAsync(token);
                using var buffer = new MemoryStream();
                var chunk = new byte[81920];
                int read;
                while ((read = await input.ReadAsync(chunk, token)) > 0) {
                    if (buffer.Length + read > limit) throw new InvalidOperationException("Resource exceeds the archive size limit.");
                    buffer.Write(chunk, 0, read);
                }
                return (buffer.ToArray(), response.Content.Headers.ContentType?.MediaType, GetEncoding(response.Content.Headers.ContentType), current);
            }
            throw new HttpRequestException("Too many redirects.");
        }

        private static Encoding GetEncoding(MediaTypeHeaderValue? type) {
            try { return type?.CharSet is { Length: > 0 } charset ? Encoding.GetEncoding(charset.Trim('"')) : Encoding.UTF8; } catch (ArgumentException) { return Encoding.UTF8; }
        }

        private static string ReadText(Item item) {
            using var stream = new MemoryStream(item.Content!);
            using var reader = new StreamReader(stream, item.Encoding, true);
            return reader.ReadToEnd();
        }

        private static HtmlDocument ParseHtml(Item item) {
            var document = new HtmlDocument();
            document.LoadHtml(ReadText(item));
            return document;
        }

        private static void ProcessHtml(HtmlDocument document, Uri pageUri, Func<Uri, ResourceKind, string?> process, bool rewrite) {
            var baseNode = document.DocumentNode.SelectSingleNode("//base[@href]");
            var baseUri = baseNode is not null && TryResolve(pageUri, baseNode.GetAttributeValue("href", ""), out var resolvedBase) ? resolvedBase : pageUri;
            if (rewrite && document.DocumentNode.SelectSingleNode("//head") is { } head) {
                head.PrependChild(HtmlNode.CreateNode("<meta charset=\"utf-8\">"));
            }
            foreach (var node in document.DocumentNode.Descendants().Where(node => node.NodeType == HtmlNodeType.Element).ToList()) {
                var name = node.Name.ToLowerInvariant();
                if (name == "base") {
                    if (rewrite) node.Remove();
                    continue;
                }
                if (rewrite && name == "meta") {
                    if (node.Attributes["charset"] is not null) node.SetAttributeValue("charset", "utf-8");
                    if (node.GetAttributeValue("http-equiv", "").Equals("content-type", StringComparison.OrdinalIgnoreCase)) node.SetAttributeValue("content", "text/html; charset=utf-8");
                }
                foreach (var attribute in node.Attributes.ToList()) {
                    var attr = attribute.Name.ToLowerInvariant();
                    var attributeValue = attribute.Value ?? string.Empty;
                    if (attr == "style") {
                        var css = CssReferences.Rewrite(attributeValue, value => TryResolve(baseUri, value, out var uri) ? process(uri, ResourceKind.Asset) : null);
                        if (rewrite) attribute.Value = css;
                    } else if (attr is "href" or "src" or "poster" or "action" or "formaction") {
                        var raw = HtmlEntity.DeEntitize(attributeValue);
                        if (!TryResolve(baseUri, raw, out var uri)) continue;
                        var kind = Classify(name, attr, uri);
                        var replacement = process(uri, kind);
                        if (rewrite) attribute.Value = replacement ?? uri.AbsoluteUri;
                    } else if (attr == "srcset") {
                        var rewritten = RewriteSrcSet(attributeValue, baseUri, process);
                        if (rewrite) attribute.Value = rewritten;
                    }
                }
                if (name == "style") {
                    var css = CssReferences.Rewrite(node.InnerHtml, value => TryResolve(baseUri, value, out var uri) ? process(uri, ResourceKind.Asset) : null);
                    if (rewrite) node.InnerHtml = css;
                }
            }
        }

        private static string RewriteSrcSet(string value, Uri baseUri, Func<Uri, ResourceKind, string?> process) {
            if (value.Contains("data:", StringComparison.OrdinalIgnoreCase)) return value;
            return string.Join(", ", value.Split(',').Select(candidate => {
                var parts = candidate.Trim().Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 0 || !TryResolve(baseUri, parts[0], out var uri)) return candidate.Trim();
                return (process(uri, ResourceKind.Asset) ?? uri.AbsoluteUri) + (parts.Length > 1 ? " " + parts[1] : "");
            }));
        }

        private static ResourceKind Classify(string tag, string attribute, Uri uri) {
            if (attribute is "action" or "formaction") return ResourceKind.Reference;
            if (tag == "a" || tag == "area") return _documentExtensions.Contains(Path.GetExtension(uri.AbsolutePath)) ? ResourceKind.Asset : ResourceKind.Page;
            if (tag is "iframe" or "frame") return ResourceKind.Page;
            return ResourceKind.Asset;
        }

        private static bool TryResolve(Uri baseUri, string value, out Uri uri) {
            uri = null!;
            value = value.Trim();
            if (value.Length == 0 || value.StartsWith('#') || !Uri.TryCreate(baseUri, value, out var resolved) || !IsHttp(resolved)) return false;
            uri = resolved;
            return true;
        }

        private static string RelativeUrl(string currentPath, string targetPath) {
            var root = new Uri("https://archive.invalid/");
            return new Uri(root, currentPath).MakeRelativeUri(new Uri(root, targetPath)).ToString();
        }

        private static string GetResourceFileName(Item item) {
            var uri = item.Url;
            var segment = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
            return segment is null ? $"resource-{item.Number:D6}{Extension(item.Kind, uri, item.MediaType)}" : EncodePathSegment(Uri.UnescapeDataString(segment));
        }

        private static bool IsHttp(Uri uri) => uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;
        private static string Key(Uri uri) => new UriBuilder(uri) { Fragment = "" }.Uri.AbsoluteUri;
        private static bool IsCss(string? mediaType, Uri uri) => string.Equals(mediaType, "text/css", StringComparison.OrdinalIgnoreCase) || Path.GetExtension(uri.AbsolutePath).Equals(".css", StringComparison.OrdinalIgnoreCase);

        private static string GetPagePath(Uri uri) {
            var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
            if (segments.Count > 0 && segments[^1].Equals("index.html", StringComparison.OrdinalIgnoreCase)) {
                segments.RemoveAt(segments.Count - 1);
            }

            var path = string.Join('/', segments.Select(EncodePathSegment).Append("index.html"));
            if (path.Length > 240) throw new InvalidOperationException("URL path is too long to save safely.");
            return path;
        }

        private static string EncodePathSegment(string segment) {
            var encoded = new StringBuilder();
            foreach (var value in Encoding.UTF8.GetBytes(segment)) {
                if ((value >= (byte)'a' && value <= (byte)'z') || (value >= (byte)'A' && value <= (byte)'Z')
                    || (value >= (byte)'0' && value <= (byte)'9') || value == (byte)'-' || value == (byte)'_'
                    || (value == (byte)'.' && segment[^1] != '.')) {
                    encoded.Append((char)value);
                } else {
                    encoded.Append('~').Append(value.ToString("X2", System.Globalization.CultureInfo.InvariantCulture));
                }
            }
            var result = encoded.ToString();
            var name = segment.Split('.')[0];
            if (name.Equals("CON", StringComparison.OrdinalIgnoreCase) || name.Equals("PRN", StringComparison.OrdinalIgnoreCase)
                || name.Equals("AUX", StringComparison.OrdinalIgnoreCase) || name.Equals("NUL", StringComparison.OrdinalIgnoreCase)
                || (name.Length == 4 && (name.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || name.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) && name[3] is >= '1' and <= '9')) {
                result = "~" + result;
            }
            if (result.Length > 180) throw new InvalidOperationException("URL path segment is too long to save safely.");
            return result;
        }

        private static string Extension(ResourceKind kind, Uri uri, string? mediaType) {
            if (kind == ResourceKind.Page) return ".html";
            if (kind == ResourceKind.Css) return ".css";
            var ext = Path.GetExtension(uri.AbsolutePath);
            if (ext.Length is > 1 and <= 12 && ext[1..].All(char.IsAsciiLetterOrDigit)) return ext.ToLowerInvariant();
            return mediaType?.ToLowerInvariant() switch {
                "image/png" => ".png",
                "image/jpeg" => ".jpg",
                "image/gif" => ".gif",
                "image/svg+xml" => ".svg",
                "image/webp" => ".webp",
                "application/javascript" or "text/javascript" => ".js",
                "application/pdf" => ".pdf",
                "font/woff" => ".woff",
                "font/woff2" => ".woff2",
                _ => ".bin"
            };
        }

        private enum ResourceKind { Page, Css, Asset, Reference }
        private sealed class Item(Uri url, ResourceKind kind, int number) {
            public Uri Url { get; } = url;
            public ResourceKind Kind { get; set; } = kind;
            public int Number { get; } = number;
            public Uri? FinalUri { get; set; }
            public byte[]? Content { get; set; }
            public string? MediaType { get; set; }
            public Encoding Encoding { get; set; } = Encoding.UTF8;
            public string? Path { get; set; }
        }
    }
}
