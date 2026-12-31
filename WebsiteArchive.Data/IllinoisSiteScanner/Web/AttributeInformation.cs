using HtmlAgilityPack;

namespace IllinoisSiteScannerWeb.Data.Web {
    internal static class AttributeInformation {

        private const string OwnerAttribute = "data-owner";
        private const string HostAttribute = "data-host";
        private const string WebthemeAttribute = "data-webtheme";

        internal static (string owner, string host, string webtheme) CheckAttributes(HtmlDocument doc) {
            var returnValueOwner = "";
            var returnValueHost = "";
            var returnValueWebtheme = "";
            var head = doc.DocumentNode.SelectSingleNode("//head");

            if (head != null) {
                returnValueOwner = head.GetAttributeValue(OwnerAttribute, "");
                returnValueHost = head.GetAttributeValue(HostAttribute, "");
                returnValueWebtheme = head.GetAttributeValue(WebthemeAttribute, "");
            }
            var body = doc.DocumentNode.SelectSingleNode("//body");

            if (body != null) {
                if (string.IsNullOrEmpty(returnValueOwner)) {
                    returnValueOwner = body.GetAttributeValue(OwnerAttribute, "");
                }
                if (string.IsNullOrEmpty(returnValueHost)) {
                    returnValueHost = body.GetAttributeValue(HostAttribute, "");
                }
                if (string.IsNullOrEmpty(returnValueWebtheme)) {
                    returnValueWebtheme = body.GetAttributeValue(WebthemeAttribute, "");
                }
            }
            return (returnValueOwner, returnValueHost, returnValueWebtheme);
        }
    }
}
