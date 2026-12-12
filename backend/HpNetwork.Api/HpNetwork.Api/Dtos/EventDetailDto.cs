namespace HpNetwork.Api.Dtos;

public class EventDetailDto
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string DateText { get; set; } = "";
    public string EventType { get; set; } = "";
    public List<string> Category { get; set; } = new();
    public List<string> ArtistKey { get; set; } = new();
    public string ContentHtml { get; set; } = "";
    public string ExternalUrl { get; set; } = "";
}
