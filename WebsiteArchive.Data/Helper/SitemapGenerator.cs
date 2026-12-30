using System.Text;
using System.Xml;
using System.Xml.Linq;
using WebsiteArchive.Data.Models;

namespace WebsiteArchive.Data.Helper {
    public static class SitemapGenerator {
        private static readonly XNamespace _namespace = "http://www.sitemaps.org/schemas/sitemap/0.9";

        public static byte[] Generate(IEnumerable<Link> links) {
            ArgumentNullException.ThrowIfNull(links);
            using var stream = new MemoryStream();
            using (var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true })) {
                writer.WriteStartDocument();
                writer.WriteStartElement("urlset", _namespace.NamespaceName);
                foreach (var url in links
                    .Where(link => link.IsInternal && link.Type == LinkTypeEnum.Page)
                    .Select(link => link.Url)
                    .Where(url => Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(url => url, StringComparer.OrdinalIgnoreCase)) {
                    writer.WriteStartElement("url", _namespace.NamespaceName);
                    writer.WriteElementString("loc", _namespace.NamespaceName, url);
                    writer.WriteElementString("priority", _namespace.NamespaceName, "1");
                    writer.WriteEndElement();
                }
                writer.WriteEndElement();
                writer.WriteEndDocument();
            }
            return stream.ToArray();
        }
    }
}
