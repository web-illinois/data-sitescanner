using IllinoisSiteScannerWeb.Data;
using Microsoft.AspNetCore.Components;

namespace WebsiteArchive.Components.Pages;

public partial class WebsiteInfo {
    private string _url = string.Empty;
    private string _errorMessage = string.Empty;
    private bool _isLoading;
    private WebsiteInformation? _information;

    private bool CanSubmit => !_isLoading && !string.IsNullOrWhiteSpace(_url);

    private async Task LoadInformationAsync() {
        _errorMessage = string.Empty;
        _information = null;
        var value = _url.Trim();
        if (!value.Contains("://", StringComparison.Ordinal)) value = $"https://{value}";
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)) {
            _errorMessage = "Enter a valid HTTP or HTTPS URL.";
            return;
        }

        _isLoading = true;
        try {
            _information = await WebsiteManager.Load(uri.AbsoluteUri);
        } catch (Exception ex) {
            _errorMessage = ex.Message;
        } finally {
            _isLoading = false;
        }
    }
}
