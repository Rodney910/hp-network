namespace HpNetwork.Api.Dtos;

public sealed class ScheduleItemDto
{
    public string Id { get; set; } = "";
    public string? EventId { get; set; }
    public string DestinationKind { get; set; } = "none";
    public string? DestinationId { get; set; }
    public DateOnly Date { get; set; }
    public string? StartTime { get; set; }
    public string? EndTime { get; set; }
    public string? TimeLabel { get; set; }
    public string Type { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Note { get; set; }
    public List<string> Artists { get; set; } = [];
    public List<int> ArtistIds { get; set; } = [];
    public List<int> MemberIds { get; set; } = [];
    public bool IsFanClubOnly { get; set; }
    public bool IsUpdate { get; set; }
    public string? Status { get; set; }
    public string Url { get; set; } = "";
    public bool OpensInNewTab { get; set; }
    public string? GoogleCalendarUrl { get; set; }
    public string? ICalendarUrl { get; set; }
}
