namespace HpNetwork.Api.Dtos;

public sealed class ScheduleSearchResponse
{
    public DateOnly From { get; init; }
    public DateOnly To { get; init; }
    public IReadOnlyList<string> AppliedTypes { get; init; } = [];
    public IReadOnlyList<string> AvailableTypes { get; init; } = [];
    public IReadOnlyList<int> AvailableYears { get; init; } = [];
    public IReadOnlyList<ScheduleItemDto> Items { get; init; } = [];
}
