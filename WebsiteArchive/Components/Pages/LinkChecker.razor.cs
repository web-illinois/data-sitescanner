using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;
using System.Text;
using WebsiteArchive.Data.Helper;
using WebsiteArchive.Data.Models;

namespace WebsiteArchive.Components.Pages;

public partial class LinkChecker {
    [Inject]
    public HtmlLinkExtractor HtmlLinkExtractor { get; set; } = default!;

    [Inject]
    public HtmlSpidering HtmlSpidering { get; set; } = default!;

    [Inject]
    public IJSRuntime JSRuntime { get; set; } = default!;

    private ExtractionMode _mode = ExtractionMode.SingleUrl;
    private IBrowserFile? _selectedFile;
    private string _singleUrl = string.Empty;
    private string _errorMessage = string.Empty;
    private bool _isLoading;
    private bool _showInternalPages;
    private bool _showInternalPagesWithStatus;
    private bool _showExternalPages;
    private bool _showEmailAndTelephoneLinks;
    private bool _showDocuments;
    private bool _showImages;
    private bool _showStylesAndScripts;
    private bool _showSpideredPages;
    private string _currentUrl = string.Empty;
    private string _currentCrawlPage = string.Empty;
    private int _processedCount;
    private int _totalCount;
    private int _crawlRemainingCount;
    private readonly HashSet<string> _activeCheckUrls = new(StringComparer.Ordinal);
    private List<string> _failedUrls = [];
    private List<LinkExtractionResult> _results = [];

    private string ModeDescription => _mode switch {
        ExtractionMode.SingleUrl => "Extract links from a single URL without spidering.",
        ExtractionMode.SingleUrlWithSpidering => "Extract links from a single URL and spider internal page/frame links.",
        ExtractionMode.FileUpload => "Extract links from a .txt file (one URL per line) without spidering.",
        _ => string.Empty
    };

    private bool CanSubmit => !_isLoading && (_mode == ExtractionMode.FileUpload ? _selectedFile is not null : !string.IsNullOrWhiteSpace(_singleUrl));

    private bool ShouldDisplayLink(Link link) {
        return link.Type switch {
            LinkTypeEnum.Page => link.IsInternal ? _showInternalPages || _showInternalPagesWithStatus : _showExternalPages,
            LinkTypeEnum.Document => _showDocuments,
            LinkTypeEnum.Image => _showImages,
            LinkTypeEnum.Style or LinkTypeEnum.Script => _showStylesAndScripts,
            LinkTypeEnum.Email or LinkTypeEnum.Telephone => _showEmailAndTelephoneLinks,
            _ => false
        };
    }

    private bool ShouldDisplayStatus(Link link) {
        return link.Type != LinkTypeEnum.Page || !link.IsInternal || _showInternalPagesWithStatus;
    }

    private async Task DownloadLinksAsync() {
        _errorMessage = string.Empty;
        try {
            using var stream = new MemoryStream();
            using (var writer = new StreamWriter(stream, new UTF8Encoding(true), leaveOpen: true)) {
                LinkTsvFormatter.Write(writer, _results.SelectMany(result => result.Links));
            }
            stream.Position = 0;
            using var streamReference = new DotNetStreamReference(stream);
            await using var module = await JSRuntime.InvokeAsync<IJSObjectReference>("import", "./download.js");
            await module.InvokeVoidAsync("downloadFile", $"links-{DateTime.Now:yyyyMMdd}.tsv", streamReference);
        } catch (Exception ex) {
            _errorMessage = $"Could not download links: {ex.Message}";
        }
    }

    private void HandleFileSelected(InputFileChangeEventArgs e) {
        _selectedFile = e.File;
        _errorMessage = string.Empty;
    }

    private void HandleModeChanged(ChangeEventArgs e) {
        if (Enum.TryParse<ExtractionMode>(e.Value?.ToString(), out var mode)) {
            _mode = mode;
        }

        _errorMessage = string.Empty;
    }

    private async Task ExtractLinksAsync() {
        _errorMessage = string.Empty;
        _failedUrls = [];
        _results = [];
        _activeCheckUrls.Clear();
        _currentUrl = string.Empty;
        _currentCrawlPage = string.Empty;
        _processedCount = 0;
        _totalCount = 0;
        _crawlRemainingCount = 0;
        var checkLinks = _showInternalPagesWithStatus || _showExternalPages;

        try {
            _isLoading = true;

            if (_mode == ExtractionMode.FileUpload) {
                await ProcessFileWithoutSpideringAsync(checkLinks);
                return;
            }

            var sourceUrl = NormalizeUrl(_singleUrl);
            _totalCount = 1;

            if (sourceUrl is null) {
                _errorMessage = "Please enter a valid URL.";
                return;
            }

            _currentUrl = sourceUrl;
            await InvokeAsync(StateHasChanged);

            List<string>? spideredPages = _mode == ExtractionMode.SingleUrlWithSpidering ? [] : null;
            var links = spideredPages is not null
                ? await ExtractWithSpideringAsync(sourceUrl, checkLinks, spideredPages)
                : await HtmlLinkExtractor.ExtractLinksAsync(sourceUrl, checkProgress: UpdateActiveCheckAsync, checkLinks: checkLinks);

            _results.Add(new LinkExtractionResult(sourceUrl, links, spideredPages));
            _processedCount = 1;
            await InvokeAsync(StateHasChanged);
        } catch (Exception ex) {
            _errorMessage = ex.Message;
        } finally {
            _activeCheckUrls.Clear();
            _currentUrl = string.Empty;
            _currentCrawlPage = string.Empty;
            _isLoading = false;
        }
    }

    private async Task ProcessFileWithoutSpideringAsync(bool checkLinks) {
        if (_selectedFile is null) {
            _errorMessage = "Please select a .txt file.";
            return;
        }

        using var stream = _selectedFile.OpenReadStream(10 * 1024 * 1024);
        using var reader = new StreamReader(stream);

        var content = await reader.ReadToEndAsync();
        var sourceUrls = content.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var reportedSources = new HashSet<string>(StringComparer.Ordinal);
        _totalCount = sourceUrls.Length;
        await InvokeAsync(StateHasChanged);

        foreach (var sourceUrlEntry in sourceUrls) {
            _currentUrl = sourceUrlEntry;
            await InvokeAsync(StateHasChanged);

            var sourceUrl = NormalizeUrl(sourceUrlEntry);
            if (sourceUrl is null) {
                _failedUrls.Add(sourceUrlEntry);
                _processedCount++;
                await InvokeAsync(StateHasChanged);
                continue;
            }

            try {
                var sourceKey = UrlComparison.GetKey(sourceUrl);
                if (!reportedSources.Contains(sourceKey)) {
                    var links = await HtmlLinkExtractor.ExtractLinksAsync(sourceUrl, checkProgress: UpdateActiveCheckAsync, checkLinks: checkLinks);
                    Console.WriteLine($"URL: {sourceUrlEntry}");
                    _results.Add(new LinkExtractionResult(sourceUrl, links));
                    reportedSources.Add(sourceKey);
                }
            } catch {
                _failedUrls.Add(sourceUrl);
            } finally {
                _processedCount++;
                await InvokeAsync(StateHasChanged);
            }
        }
    }

    private async Task<List<Link>> ExtractWithSpideringAsync(string sourceUrl, bool checkLinks, List<string> spideredPages) {
        _currentCrawlPage = sourceUrl;
        _crawlRemainingCount = 0;
        await InvokeAsync(StateHasChanged);

        return await HtmlSpidering.CrawlInternalLinksAsync(sourceUrl, progress => {
            _ = InvokeAsync(() => {
                _currentCrawlPage = progress.CurrentPage;
                _crawlRemainingCount = progress.RemainingCount;
                StateHasChanged();
            });
        }, checkProgress: UpdateActiveCheckAsync, checkLinks: checkLinks, pageVisited: spideredPages.Add);
    }

    private Task UpdateActiveCheckAsync(string url, bool isChecking) {
        return InvokeAsync(() => {
            if (isChecking) {
                _activeCheckUrls.Add(url);
            } else {
                _activeCheckUrls.Remove(url);
            }
            StateHasChanged();
        });
    }

    private static string? NormalizeUrl(string sourceUrl) {
        var absoluteUrl = "";
        if (Uri.TryCreate(sourceUrl, UriKind.Absolute, out var absoluteUri)) {
            absoluteUrl = absoluteUri.ToString();
        } else if (Uri.TryCreate($"https://{sourceUrl}", UriKind.Absolute, out var httpsUri)) {
            absoluteUrl = httpsUri.ToString();
        }
        if (!string.IsNullOrWhiteSpace(absoluteUrl)) {
            if (absoluteUrl.Contains("publish.illinois.edu") || absoluteUrl.Contains("web.illinois.edu")) {
                return sourceUrl;
            }
            return absoluteUrl;
        }

        return null;
    }

    private enum ExtractionMode {
        SingleUrl,
        SingleUrlWithSpidering,
        FileUpload
    }

    private sealed record LinkExtractionResult(string SourceUrl, List<Link> Links, List<string>? SpideredPages = null);
}
