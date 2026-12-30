using HtmlAgilityPack;

namespace WebsiteArchive.Data.Helper {
    public static class ArchiveNotice {
        public static void Add(HtmlDocument document, string archiveDate, string archiveMessage) {
            var head = document.DocumentNode.SelectSingleNode("//head");
            if (head is null) {
                head = document.CreateElement("head");
                var html = document.DocumentNode.SelectSingleNode("//html");
                if (html is null) {
                    html = document.CreateElement("html");
                    var existingNodes = document.DocumentNode.ChildNodes.ToList();
                    document.DocumentNode.AppendChild(html);
                    foreach (var node in existingNodes.Where(node => !node.Name.Equals("!doctype", StringComparison.OrdinalIgnoreCase))) {
                        html.AppendChild(node);
                    }
                }
                html.PrependChild(head);
            }
            var style = document.CreateElement("style");
            style.InnerHtml = "#archive-notice { background: var(--il-altgeld, black); padding: 30px; color: white; font-size: 1.5rem; font-weight: 600; font-family: var(--il-font-sans); text-align: center; } #archive-notice a { color: white; text-decoration: underline; } #archive-notice a:hover, #archive-notice a:focus { color: var(--il-storm-95, #f4f4f4); text-decoration: none; outline: thin solid white; }";
            head.AppendChild(style);

            var body = document.DocumentNode.SelectSingleNode("//body");
            if (body is null) {
                var html = document.DocumentNode.SelectSingleNode("//html");
                if (html is null) {
                    html = document.CreateElement("html");
                    var existingNodes = document.DocumentNode.ChildNodes.ToList();
                    document.DocumentNode.AppendChild(html);
                    foreach (var node in existingNodes.Where(node => !node.Name.Equals("!doctype", StringComparison.OrdinalIgnoreCase))) {
                        html.AppendChild(node);
                    }
                }
                body = document.CreateElement("body");
                var content = html.ChildNodes.Where(node => !node.Name.Equals("head", StringComparison.OrdinalIgnoreCase)).ToList();
                html.AppendChild(body);
                foreach (var node in content) body.AppendChild(node);
            }

            var aside = document.CreateElement("aside");
            aside.InnerHtml = string.IsNullOrWhiteSpace(archiveMessage) ? $"This website has been preserved for historical reference as of {archiveDate} and is no longer being updated. Some information may be outdated, and certain content may not meet current accessibility standards. We are committed to making information accessible to everyone. If you experience difficulty accessing content on this website, please <a href=\"https://ovcdei-illinois-advocate.symplicity.com/collections/ada_coordinator/96b8eb9c95d61cbbfc702c361b3c0a74\">request an accessible alternative</a>." : archiveMessage;
            aside.Id = "archive-notice";
            aside.SetAttributeValue("style", "");
            body.PrependChild(aside);
        }

        public static void AddNoIndex(HtmlDocument document) {
            var head = document.DocumentNode.SelectSingleNode("//head");
            if (head is null) {
                head = document.CreateElement("head");
                var html = document.DocumentNode.SelectSingleNode("//html");
                if (html is null) {
                    html = document.CreateElement("html");
                    var existingNodes = document.DocumentNode.ChildNodes.ToList();
                    document.DocumentNode.AppendChild(html);
                    foreach (var node in existingNodes.Where(node => !node.Name.Equals("!doctype", StringComparison.OrdinalIgnoreCase))) {
                        html.AppendChild(node);
                    }
                }
                html.PrependChild(head);
            }
            var meta = document.CreateElement("meta");
            meta.SetAttributeValue("name", "robots");
            meta.SetAttributeValue("content", "noindex, nofollow");
            head.AppendChild(meta);
        }
    }
}
