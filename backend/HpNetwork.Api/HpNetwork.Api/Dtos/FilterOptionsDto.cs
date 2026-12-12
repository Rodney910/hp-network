namespace HpNetwork.Api.Dtos;

public sealed class FilterOptionsDto
{
    public bool IsComplete { get; init; }
    public IReadOnlyList<FilterOptionDto> Groups { get; init; } = [];
    public IReadOnlyList<FilterOptionDto> Members { get; init; } = [];
    public IReadOnlyList<FilterOptionDto> ReleaseNames { get; init; } = [];
    public IReadOnlyList<ScheduleCategoryOptionDto> ScheduleCategories { get; init; } = [];
    public IReadOnlyList<ValueLabelOptionDto> ReleaseGenres { get; init; } = [];
}

public sealed class FilterOptionDto
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string? SecondaryName { get; init; }
    public string? Slug { get; init; }
}

public sealed class ScheduleCategoryOptionDto
{
    public string Key { get; init; } = "";
    public string Label { get; init; } = "";
    public IReadOnlyList<string> Types { get; init; } = [];
}

public sealed class ValueLabelOptionDto
{
    public string Value { get; init; } = "";
    public string Label { get; init; } = "";
}
