namespace HpNetwork.Api.Dtos;

public class PagedResult<T>
{
    public IReadOnlyList<T> Items { get; init; } = Array.Empty<T>();
    public int Page { get; init; }
    public int PageSize { get; init; }
    public bool HasNextPage { get; init; }
    public IReadOnlyList<int> AvailableYears { get; init; } = Array.Empty<int>();
}
