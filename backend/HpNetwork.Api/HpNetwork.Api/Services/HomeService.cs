using HpNetwork.Api.Dtos;
using HpNetwork.Api.Models;

namespace HpNetwork.Api.Services;

public sealed class HomeService
{
    private readonly NewsService _newsService;
    private readonly EventsService _eventsService;
    private readonly ReleaseService _releaseService;
    private readonly ILogger<HomeService> _logger;

    public HomeService(
        NewsService newsService,
        EventsService eventsService,
        ReleaseService releaseService,
        ILogger<HomeService> logger)
    {
        _newsService = newsService;
        _eventsService = eventsService;
        _releaseService = releaseService;
        _logger = logger;
    }

    public async Task<HomeDto> GetHomeAsync(CancellationToken ct)
    {
        var today = ScheduleService.GetTodayInJapan();
        var newsTask = ReadSectionAsync("news", _newsService.GetNewsAsync(
            page: 1,
            pageSize: 8,
            year: null,
            type: "ALL",
            groupId: null,
            query: null,
            ct), ct);

        var eventsTask = ReadSectionAsync("events", _eventsService.GetEventsAsync(
            today,
            today.AddDays(45),
            ScheduleService.EventTypes,
            [],
            [],
            fanClubOnly: false,
            query: null,
            ct), ct);

        var releasesTask = ReadSectionAsync("releases", _releaseService.GetReleaseAsync(
            new ReleaseSearchFilters
            {
                Page = 1,
                NewOnly = true,
                PageSize = 8
            },
            ct), ct);

        await Task.WhenAll(newsTask, eventsTask, releasesTask);

        var home = new HomeDto();
        if (await newsTask is { } news) home.News = news.Items.ToList();
        else home.Unavailable.Add("news");
        if (await eventsTask is { } events) home.Events = events.Items.Take(8).ToList();
        else home.Unavailable.Add("events");
        if (await releasesTask is { } releases) home.Releases = releases.NewReleases.Take(8).ToList();
        else home.Unavailable.Add("releases");
        return home;
    }

    private async Task<T?> ReadSectionAsync<T>(string section, Task<T> request, CancellationToken ct)
        where T : class
    {
        try
        {
            return await request;
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning(error, "Could not load home section {Section}", section);
            return null;
        }
    }
}
