namespace WebsiteArchive.Data.Helper {
    internal static class HostForWebAndPublish {
        public static string GetHostForWebAndPublish(string url) {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) {
                return url;
            }
            var host = uri.Host.ToLowerInvariant();
            if ((host.Contains("web.illinois.edu") || host.Contains("publish.illinois.edu")) && uri.Segments.Length > 1) {
                return host + uri.Segments[0] + uri.Segments[1].TrimEnd('/');
            }
            return host;
        }

        public static string GetHostForWebAndPublish(Uri uri) {
            if (uri == null) {
                return string.Empty;
            }
            var host = uri.Host.ToLowerInvariant();
            if ((host.Contains("web.illinois.edu") || host.Contains("publish.illinois.edu")) && uri.Segments.Length > 1) {
                return host + uri.Segments[0] + uri.Segments[1].TrimEnd('/');
            }
            return host;
        }
    }
}
