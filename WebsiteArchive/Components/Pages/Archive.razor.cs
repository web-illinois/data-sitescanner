using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;
using WebsiteArchive.Data.Helper;
using WebsiteArchive.Data.Models;

namespace WebsiteArchive.Components.Pages;

public partial class Archive {
    [Inject]
    public WebsiteArchiveBuilder ArchiveBuilder { get; set; } = default!;

    [Inject]
    public IJSRuntime JSRuntime { get; set; } = default!;

    private ArchiveMode _mode = ArchiveMode.SingleUrl;
    private bool _displayArchiveMessage = true;

    private bool _setNoCrawl = false;
    private string _archiveMessage = string.Empty;
    private IBrowserFile? _selectedFile;
    private string _singleUrl = string.Empty;
    private string _errorMessage = string.Empty;
    private bool _isLoading;
    private string _currentUrl = string.Empty;
    private int _completed;
    private int _queued;
    private byte[]? _archive;
    private int _fileCount;
    private List<string> _failures = [];

    private string ModeDescription => _mode switch {
        ArchiveMode.SingleUrl => "Archive one page and its same-host assets.",
        ArchiveMode.SingleUrlWithSpidering => "Archive internal pages and their same-host assets.",
        ArchiveMode.FileUpload => "Archive each URL in a .txt file and its same-host assets, without spidering.",
        _ => string.Empty
    };

    private bool CanSubmit => !_isLoading && (_mode == ArchiveMode.FileUpload ? _selectedFile is not null : !string.IsNullOrWhiteSpace(_singleUrl));

    private void HandleFileSelected(InputFileChangeEventArgs e) {
        _selectedFile = e.File;
        _errorMessage = string.Empty;
    }

    private void HandleModeChanged(ChangeEventArgs e) {
        if (Enum.TryParse<ArchiveMode>(e.Value?.ToString(), out var mode)) _mode = mode;
        _errorMessage = string.Empty;
    }

    private async Task CreateArchiveAsync() {
        _errorMessage = string.Empty;
        _archive = null;
        _fileCount = 0;
        _failures = [];
        _completed = 0;
        _queued = 0;
        _currentUrl = string.Empty;
        _isLoading = true;
        var archiveParameters = new ArchiveParameters {
            SetNoCrawl = _setNoCrawl,
            SetArchiveMessage = _displayArchiveMessage,
            ArchiveMessage = _archiveMessage
        };
        try {
            string[] entries;
            if (_mode == ArchiveMode.FileUpload) {
                if (_selectedFile is null) throw new InvalidOperationException("Please select a .txt file.");
                using var stream = _selectedFile.OpenReadStream(10 * 1024 * 1024);
                using var reader = new StreamReader(stream);
                entries = (await reader.ReadToEndAsync()).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            } else {
                entries = [_singleUrl];
            }

            var sources = new List<string>();
            foreach (var entry in entries) {
                if (TryNormalizeUrl(entry, out var url)) sources.Add(url);
                else _failures.Add($"{entry}: Invalid HTTP or HTTPS URL.");
            }
            if (sources.Count == 0) {
                _errorMessage = "Please provide at least one valid HTTP or HTTPS URL.";
                return;
            }

            var result = await ArchiveBuilder.CreateAsync(sources, _mode == ArchiveMode.SingleUrlWithSpidering, archiveParameters, progress => {
                _ = InvokeAsync(() => {
                    _currentUrl = progress.Url;
                    _completed = progress.Completed;
                    _queued = progress.Queued;
                    StateHasChanged();
                });
            });
            _archive = result.Content;
            _fileCount = result.FileCount;
            _failures.AddRange(result.Failures);
        } catch (Exception ex) {
            _errorMessage = ex.Message;
        } finally {
            _isLoading = false;
            _currentUrl = string.Empty;
        }
    }

    private async Task DownloadArchiveAsync() {
        if (_archive is null) return;
        _errorMessage = string.Empty;
        try {
            using var stream = new MemoryStream(_archive, writable: false);
            using var reference = new DotNetStreamReference(stream);
            await using var module = await JSRuntime.InvokeAsync<IJSObjectReference>("import", "./download.js");
            await module.InvokeVoidAsync("downloadFile", $"website-archive-{DateTime.Now:yyyyMMdd}.zip", reference, "application/zip");
        } catch (Exception ex) {
            _errorMessage = $"Could not download archive: {ex.Message}";
        }
    }

    private static bool TryNormalizeUrl(string value, out string url) {
        value = value.Trim();
        if (!value.Contains("://", StringComparison.Ordinal)) value = $"https://{value}";
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)) {
            url = uri.AbsoluteUri;
            return true;
        }
        url = string.Empty;
        return false;
    }

    private enum ArchiveMode { SingleUrl, SingleUrlWithSpidering, FileUpload }
}
