namespace WebsiteArchive.Data.Helper {
    public static class UrlComparison {
        public static string GetKey(string url, bool ignoreFragment = false) {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)) {
                return $"other|{url}";
            }

            var port = uri.IsDefaultPort ? "default" : uri.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var builder = new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 };
            if (ignoreFragment) {
                builder.Fragment = string.Empty;
            }

            return $"http|{port}|{builder.Uri.AbsoluteUri}";
        }
    }
}
