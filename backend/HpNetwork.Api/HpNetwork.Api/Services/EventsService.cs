using HpNetwork.Api.Dtos;
using HpNetwork.Api.Models;
using HpNetwork.Api.Scraping.Scrapers;
using Microsoft.Extensions.Caching.Memory;

namespace HpNetwork.Api.Services;

public sealed class EventsService
{
    private static readonly HashSet<string> AllowedEventTypes =
        new(ScheduleService.EventTypes, StringComparer.OrdinalIgnoreCase);

    private readonly ScheduleService _scheduleService;
    private readonly EventsScraper _detailScraper;
    private readonly IMemoryCache _cache;

    public EventsService(
        ScheduleService scheduleService,
        EventsScraper detailScraper,
        IMemoryCache cache)
    {
        _scheduleService = scheduleService;
        _detailScraper = detailScraper;
        _cache = cache;
    }

    public Task<ScheduleSearchResponse> GetEventsAsync(
        DateOnly from,
        DateOnly to,
        IReadOnlyCollection<string> requestedTypes,
        IReadOnlyCollection<int> groupIds,
        IReadOnlyCollection<int> memberIds,
        bool fanClubOnly,
        string? query,
        CancellationToken ct)
    {
        var eventTypes = requestedTypes
            .Select(value => value.Trim().ToUpperInvariant())
            .Where(AllowedEventTypes.Contains)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (eventTypes.Length == 0)
            eventTypes = ScheduleService.EventTypes.ToArray();

        return _scheduleService.SearchAsync(new ScheduleSearchFilters
        {
            From = from,
            To = to,
            Types = eventTypes,
            GroupIds = groupIds,
            MemberIds = memberIds,
            FanClubOnly = fanClubOnly,
            Query = query
        }, ct);
    }

    public async Task<EventDetailDto?> GetEventDetailAsync(
        string id,
        CancellationToken ct)
    {
        var cacheKey = $"events:detail:{id}";
        if (_cache.TryGetValue(cacheKey, out EventDetailDto? cached) && cached is not null)
            return cached;

        return await _cache.ShareAsync(cacheKey, ct, async () =>
        {
            if (_cache.TryGetValue(cacheKey, out EventDetailDto? existing)) return existing;
            var detail = await _detailScraper.ScrapeEventDetailAsync(id, ct);
            if (detail is not null) _cache.Set(cacheKey, detail, TimeSpan.FromMinutes(90));
            return detail;
        });
    }
}
