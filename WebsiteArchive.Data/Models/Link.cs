using System.Net;

namespace WebsiteArchive.Data.Models {
    public class Link {
        public bool IsInternal { get; set; }
        public string Url { get; set; } = "";
        public LinkTypeEnum Type { get; set; } = LinkTypeEnum.None;
        public LinkLocationEnum Location { get; set; } = LinkLocationEnum.None;
        public HttpStatusCode? HttpStatusCode { get; set; }
        public string RedirectUrl { get; set; } = "";
        public string CheckMessage { get; set; } = "";
        internal bool IsHref { get; set; }

        public Link? ParentLink { get; set; }

        public string UrlWithoutQueryAndFragment {
            get {
                return Uri.TryCreate(Url, UriKind.Absolute, out var uri) ? uri.GetLeftPart(UriPartial.Path) : Url;
            }
        }

        public override string ToString() {
            return $"{Url} (Internal: {IsInternal}, Type: {Type}, Status: {HttpStatusCode})";
        }
    }
}
