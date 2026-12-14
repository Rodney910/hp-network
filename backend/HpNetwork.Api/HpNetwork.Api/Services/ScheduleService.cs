using HpNetwork.Api.Dtos;
using HpNetwork.Api.Models;
using HpNetwork.Api.Scraping.Clients;

namespace HpNetwork.Api.Services;

public sealed class ScheduleService
{
    public static readonly IReadOnlyList<string> AllTypes =
    [
        "RELEASE",
        "CONCERT",
        "EVENT",
        "STAGE",
        "STREAM",
        "TV",
        "RADIO",
        "MAGAZINE",
        "WEB",
        "BIRTHDAY",
        "ANNIVERSARY",
        "OTHER",
        "TICKET"
    ];

    public static readonly IReadOnlyList<string> EventTypes =
        ["CONCERT", "EVENT", "STAGE", "STREAM"];

    private readonly HelloProjectClient _client;

    public ScheduleService(HelloProjectClient client)
    {
        _client = client;
    }

    public async Task<ScheduleSearchResponse> SearchAsync(
        ScheduleSearchFilters filters,
        CancellationToken ct)
    {
        if (filters.To < filters.From)
            throw new ArgumentException("The end date cannot be before the start date.", nameof(filters));

        if (filters.To.DayNumber - filters.From.DayNumber > 366)
            throw new ArgumentException("The requested date range cannot exceed 366 days.", nameof(filters));

        var manifest = await _client.GetManifestAsync(ct);
        var requestedYears = Enumerable
            .Range(filters.From.Year, filters.To.Year - filters.From.Year + 1)
            .Where(manifest.ScheduleYears.Contains)
            .ToArray();

        var archives = await Task.WhenAll(
            requestedYears.Select(year => _client.GetSchedulesAsync(year, ct)));

        var selectedTypes = filters.Types
            .Select(value => value.Trim().ToUpperInvariant())
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var groupIds = filters.GroupIds.ToHashSet();
        var memberIds = filters.MemberIds.ToHashSet();

        var items = ScheduleIndex.Range(archives.Select(ScheduleIndex.For).ToArray(), filters.From, filters.To)
            .Where(item => selectedTypes.Count == 0 || selectedTypes.Contains(item.Type))
            .Where(item => groupIds.Count == 0 || item.ArtistIds.Any(groupIds.Contains))
            .Where(item => memberIds.Count == 0 || item.MemberIds.Any(memberIds.Contains))
            .Where(item => !filters.FanClubOnly || item.IsFanClubOnly)
            .Where(item =>
                string.IsNullOrWhiteSpace(filters.Query) ||
                item.Title.Contains(filters.Query, StringComparison.OrdinalIgnoreCase) ||
                (item.Note?.Contains(filters.Query, StringComparison.OrdinalIgnoreCase) ?? false))
            .DistinctBy(item => item.Id, StringComparer.Ordinal)
            .ToList();

        return new ScheduleSearchResponse
        {
            From = filters.From,
            To = filters.To,
            AppliedTypes = selectedTypes.Order(StringComparer.Ordinal).ToArray(),
            AvailableTypes = AllTypes,
            AvailableYears = manifest.ScheduleYears,
            Items = items
        };
    }

    public async Task<ScheduleItemDto?> GetByIdAsync(
        int year,
        string id,
        CancellationToken ct)
    {
        var items = await _client.GetSchedulesAsync(year, ct);

        return ScheduleIndex.For(items).Find(id);
    }

    public static DateOnly GetTodayInJapan() =>
        DateOnly.FromDateTime(DateTime.UtcNow.AddHours(9));

    public static (DateOnly From, DateOnly To) GetCurrentMonthInJapan()
    {
        var today = GetTodayInJapan();
        var from = new DateOnly(today.Year, today.Month, 1);
        return (from, from.AddMonths(1).AddDays(-1));
    }
}
