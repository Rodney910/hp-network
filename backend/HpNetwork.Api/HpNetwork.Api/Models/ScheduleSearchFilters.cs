namespace HpNetwork.Api.Models;

public sealed class ScheduleSearchFilters
{
    public DateOnly From { get; init; }
    public DateOnly To { get; init; }
    public IReadOnlyCollection<string> Types { get; init; } = [];
    public IReadOnlyCollection<int> GroupIds { get; init; } = [];
    public IReadOnlyCollection<int> MemberIds { get; init; } = [];
    public bool FanClubOnly { get; init; }
    public string? Query { get; init; }
}
