namespace HpNetwork.Api.Dtos;

public class NewsDetailDto
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTime Date { get; set; }
    public List<string> Category { get; set; } = new();
    public string ContentHtml { get; set; } = "";
    public string? PrevId { get; set; }
    public string? NextId { get; set; }
    public string ExternalUrl { get; set; } = "";
}