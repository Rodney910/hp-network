namespace HpNetwork.Api.Dtos
{
    public class EventItemDto
    {
        public string Id { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public DateTime Date { get; set; }
        public List<string> Category { get; set; } = new();
        public string Url { get; set; } = string.Empty;
    }
}
