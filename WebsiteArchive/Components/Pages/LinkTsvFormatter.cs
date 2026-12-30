using WebsiteArchive.Data.Models;

namespace WebsiteArchive.Components.Pages;

internal static class LinkTsvFormatter {
    public static void Write(TextWriter writer, IEnumerable<Link> links) {
        writer.WriteLine("Type\tIs internal\tParent link\tURL\tURL without querystring\tStatus\tRedirect URL\tLocation");

        foreach (var link in links) {
            var status = link.HttpStatusCode is { } code
                ? $"{(int)code} {code}"
                : string.IsNullOrEmpty(link.CheckMessage) ? "Not checked" : link.CheckMessage;
            var fields = new[] {
                link.Type.ToString(),
                link.IsInternal ? "Yes" : "No",
                link.ParentLink?.Url ?? string.Empty,
                link.Url,
                WithoutQueryString(link.Url),
                status,
                link.RedirectUrl,
                link.Location.ToString()
            };
            writer.WriteLine(string.Join('\t', fields.Select(Escape)));
        }
    }

    private static string WithoutQueryString(string url) {
        var queryStart = url.IndexOf('?');
        var fragmentStart = url.IndexOf('#');
        if (queryStart < 0 || (fragmentStart >= 0 && fragmentStart < queryStart)) {
            return url;
        }

        return fragmentStart < 0 ? url[..queryStart] : url[..queryStart] + url[fragmentStart..];
    }

    private static string Escape(string value) {
        return value.IndexOfAny(['\t', '\r', '\n', '"']) >= 0
            ? $"\"{value.Replace("\"", "\"\"")}\""
            : value;
    }
}
