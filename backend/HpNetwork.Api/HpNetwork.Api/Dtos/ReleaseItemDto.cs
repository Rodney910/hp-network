namespace HpNetwork.Api.Dtos
{
    public class ReleaseItemDto
    {
        public string Id { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public DateTime ReleaseDate { get; set; }
        public List<string> Category { get; set; } = new();
        public string ReleaseType { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        public string CoverImageUrl { get; set; } = string.Empty;
    }
}
