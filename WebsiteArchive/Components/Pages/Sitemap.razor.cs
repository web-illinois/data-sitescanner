using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using WebsiteArchive.Data.Helper;
using WebsiteArchive.Data.Models;

namespace WebsiteArchive.Components.Pages;

public partial class Sitemap {
    [Inject]
    public HtmlSpidering HtmlSpidering { get; set; } = default!;

    [Inject]
    public IJSRuntime JSRuntime { get; set; } = default!;

    private string _startUrl = string.Empty;
    private string _errorMessage = string.Empty;
    private string _currentPage = string.Empty;
    private bool _isLoading;
    private int _queueCount;
    private List<Link> _links = [];
    private byte[]? _sitemap;

    private bool CanSubmit => !_isLoading && !string.IsNullOrWhiteSpace(_startUrl);

    private async Task GenerateSitemapAsync() {
        _errorMessage = string.Empty;
        _sitemap = null;
        _links = [];
        _currentPage = string.Empty;
        _queueCount = 0;
        if (!TryNormalizeUrl(_startUrl, out var sourceUrl)) {
            _errorMessage = "Enter a valid HTTP or HTTPS URL.";
            return;
        }

        _isLoading = true;
        try {
            _links = await HtmlSpidering.CrawlInternalLinksAsync(sourceUrl, progress => {
                _ = InvokeAsync(() => {
                    _currentPage = progress.CurrentPage;
                    _queueCount = progress.QueueCount;
                    StateHasChanged();
                });
            });
            _links.Add(new Link { Url = sourceUrl, IsInternal = true, Type = LinkTypeEnum.Page });
            _sitemap = SitemapGenerator.Generate(_links);
        } catch (Exception ex) {
            _errorMessage = ex.Message;
        } finally {
            _isLoading = false;
            _currentPage = string.Empty;
        }
    }

    private async Task DownloadSitemapAsync() {
        if (_sitemap is null) return;
        _errorMessage = string.Empty;
        try {
            using var stream = new MemoryStream(_sitemap, writable: false);
            using var streamReference = new DotNetStreamReference(stream);
            await using var module = await JSRuntime.InvokeAsync<IJSObjectReference>("import", "./download.js");
            await module.InvokeVoidAsync("downloadFile", "sitemap.xml", streamReference, "application/xml;charset=utf-8");
        } catch (Exception ex) {
            _errorMessage = $"Could not download sitemap: {ex.Message}";
        }
    }

    private static bool TryNormalizeUrl(string value, out string url) {
        value = value.Trim();
        if (!value.Contains("://", StringComparison.Ordinal)) value = $"https://{value}";
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)) {
            url = uri.AbsoluteUri;
            if (!string.IsNullOrWhiteSpace(url)) {
                if (url.Contains("publish.illinois.edu") || url.Contains("web.illinois.edu")) {
                    url = value;
                }
            }
            return true;
        }
        url = string.Empty;
        return false;
    }
}
