namespace HpNetwork.Api.Dtos
{
    public class ReleaseItemDto
    {
        public string Id { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public DateTime ReleaseDate { get; set; }
        public List<string> Category { get; set; } = new();
        public List<string> Types { get; set; } = new();
        public string ReleaseType { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string? CatalogNumber { get; set; }
        public List<int> ArtistIds { get; set; } = new();
        public List<int> ReleaseNameIds { get; set; } = new();
        public string Url { get; set; } = string.Empty;
        public string CoverImageUrl { get; set; } = string.Empty;
    }
}
