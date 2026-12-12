namespace HpNetwork.Api.Dtos
{
    public class NewsItemDto
    {
        public string Id { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public DateTime Date { get; set; }
        public List<string> Category { get; set; } = new();
        public string Type { get; set; } = "NEWS";
        public string? Flag { get; set; }
        public List<int> ArtistIds { get; set; } = new();
        public string Url { get; set; } = string.Empty;
        public bool OpensInNewTab { get; set; }
    }
}
