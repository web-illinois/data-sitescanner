using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using WebsiteArchive.Data.Helper;

namespace WebsiteArchive.Components.Pages;

public partial class Search {
    [Inject]
    public HtmlSearch HtmlSearch { get; set; } = default!;

    private SearchMode _mode = SearchMode.SingleUrl;
    private IBrowserFile? _selectedFile;
    private string _singleUrl = string.Empty;
    private string _searchText = string.Empty;
    private string _errorMessage = string.Empty;
    private bool _isLoading;
    private bool _hasSearched;
    private string _currentUrl = string.Empty;
    private int _processed;
    private int _queued;
    private int _pagesSearched;
    private List<HtmlSearch.SearchMatch> _matches = [];
    private List<string> _failures = [];

    private bool CanSubmit => !_isLoading && !string.IsNullOrEmpty(_searchText)
        && (_mode == SearchMode.FileUpload ? _selectedFile is not null : !string.IsNullOrWhiteSpace(_singleUrl));

    private void HandleModeChanged(ChangeEventArgs e) {
        if (Enum.TryParse<SearchMode>(e.Value?.ToString(), out var mode)) _mode = mode;
        _errorMessage = string.Empty;
    }

    private void HandleFileSelected(InputFileChangeEventArgs e) {
        _selectedFile = e.File;
        _errorMessage = string.Empty;
    }

    private async Task SearchAsync() {
        _isLoading = true;
        _hasSearched = false;
        _errorMessage = string.Empty;
        _currentUrl = string.Empty;
        _processed = 0;
        _queued = 0;
        _pagesSearched = 0;
        _matches = [];
        _failures = [];
        try {
            if (string.IsNullOrEmpty(_searchText)) {
                _errorMessage = "Enter text to search for.";
                return;
            }

            string[] entries;
            if (_mode == SearchMode.FileUpload) {
                if (_selectedFile is null) {
                    _errorMessage = "Select a .txt file.";
                    return;
                }
                using var stream = _selectedFile.OpenReadStream(10 * 1024 * 1024);
                using var reader = new StreamReader(stream);
                entries = (await reader.ReadToEndAsync()).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            } else {
                entries = [_singleUrl];
            }

            var urls = new List<string>();
            foreach (var entry in entries) {
                var value = entry.Trim();
                if (!value.Contains("://", StringComparison.Ordinal)) value = $"https://{value}";
                if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)) {
                    urls.Add(uri.AbsoluteUri);
                } else {
                    _failures.Add($"{entry}: Invalid HTTP or HTTPS URL.");
                }
            }
            if (urls.Count == 0) {
                _errorMessage = "Provide at least one valid HTTP or HTTPS URL.";
                return;
            }

            var result = await HtmlSearch.SearchAsync(urls, _searchText, _mode == SearchMode.SingleUrlWithSpidering, progress => {
                _ = InvokeAsync(() => {
                    _currentUrl = progress.CurrentPage;
                    _processed = progress.Processed;
                    _queued = progress.Queued;
                    StateHasChanged();
                });
            });
            _matches = result.Matches.ToList();
            _failures.AddRange(result.Failures);
            _pagesSearched = result.PagesSearched;
            _hasSearched = true;
        } catch (Exception ex) {
            _errorMessage = ex.Message;
        } finally {
            _isLoading = false;
            _currentUrl = string.Empty;
        }
    }

    private enum SearchMode { SingleUrl, SingleUrlWithSpidering, FileUpload }
}
