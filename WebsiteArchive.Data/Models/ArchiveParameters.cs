namespace WebsiteArchive.Data.Models {
    public class ArchiveParameters {
        public bool SetArchiveMessage { get; set; } = true;
        public string ArchiveMessage { get; set; } = "";

        public bool SetNoCrawl { get; set; } = false;
    }
}
