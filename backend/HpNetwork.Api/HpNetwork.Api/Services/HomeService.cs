using HpNetwork.Api.Dtos;
using HpNetwork.Api.Models;

namespace HpNetwork.Api.Services;

public sealed class HomeService
{
    private readonly NewsService _newsService;
    private readonly EventsService _eventsService;
    private readonly ReleaseService _releaseService;

    public HomeService(
        NewsService newsService,
        EventsService eventsService,
        ReleaseService releaseService)
    {
        _newsService = newsService;
        _eventsService = eventsService;
        _releaseService = releaseService;
    }

    public async Task<HomeDto> GetHomeAsync(CancellationToken ct)
    {
        var today = ScheduleService.GetTodayInJapan();
        var newsTask = _newsService.GetNewsAsync(
            page: 1,
            pageSize: 8,
            year: null,
            type: "ALL",
            groupId: null,
            query: null,
            ct);

        var eventsTask = _eventsService.GetEventsAsync(
            today,
            today.AddDays(45),
            ScheduleService.EventTypes,
            [],
            [],
            fanClubOnly: false,
            query: null,
            ct);

        var releasesTask = _releaseService.GetReleaseAsync(
            new ReleaseSearchFilters
            {
                Page = 1,
                PageSize = 8
            },
            ct);

        await Task.WhenAll(newsTask, eventsTask, releasesTask);

        return new HomeDto
        {
            News = (await newsTask).Items.ToList(),
            Events = (await eventsTask).Items.Take(8).ToList(),
            Releases = (await releasesTask).NewReleases.Take(8).ToList()
        };
    }
}
