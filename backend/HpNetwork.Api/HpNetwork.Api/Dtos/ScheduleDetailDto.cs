namespace HpNetwork.Api.Dtos;

public sealed class ScheduleDetailDto
{
    public ScheduleItemDto Item { get; init; } = new();
    public EventDetailDto? ExpandedContent { get; init; }
}
