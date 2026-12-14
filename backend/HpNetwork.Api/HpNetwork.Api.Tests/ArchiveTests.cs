using System.Net;
using System.Net.Http.Json;
using HpNetwork.Api.Enums;
using HpNetwork.Api.Models;
using HpNetwork.Api.Models.HelloProject;
using HpNetwork.Api.Scraping.Clients;
using HpNetwork.Api.Scraping.Scrapers;
using HpNetwork.Api.Services;
using Microsoft.Extensions.Caching.Memory;
using Xunit;

namespace HpNetwork.Api.Tests;

public sealed class ArchiveTests
{
    private sealed class Server(Func<string, object> data) : HttpMessageHandler
    {
        public int Calls;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            await Task.Yield();
            var result = data(request.RequestUri!.AbsolutePath);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(result, result.GetType())
            };
        }
    }

    private static readonly DateOnly Date = new(2026, 1, 1);
    private static HelloProjectScheduleItem Show(string name, string? hour) => new()
    {
        Date = Date, Schedule = new() { Start = hour }, Category = "EVENT", Title = new() { Content = name },
        Note = new() { Content = "Tokyo" }, ArtistsSearch = [3], MembersSearch = [17], IsFc = true,
        Link = new() { Link = "https://helloproject.com/event/77/" }
    };

    [Fact]
    public async Task ConcurrentColdLookupsShareTheManifestArchiveAndMappedDay()
    {
        var show = Show("First", "10:00");
        using var server = new Server(path => path switch
        {
            "/json/version.json" => new HelloProjectManifest { Version = "v", ScheduleYears = [2026] },
            "/json/v/2026_schedules.json" => new HelloProjectScheduleArchive { Items = [show] },
            _ => throw new InvalidOperationException(path)
        });
        using var client = new HttpClient(server) { BaseAddress = new("https://helloproject.com") };
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new ScheduleService(new HelloProjectClient(client, cache));
        var id = show.ToDto().Id;
        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ =>
            service.GetByIdAsync(2026, id, default)));
        Assert.NotNull(results[0]);
        Assert.All(results, result => Assert.Same(results[0], result));
        Assert.Equal(2, server.Calls);
    }

    [Fact]
    public void ScheduleIdMatchesOriginalHashAndOrderAcrossYearBoundaries()
    {
        var show = Show("First", "10:00");
        var identity = string.Join('|', show.Date, "10:00", null, "First", "Tokyo", show.Link!.Link,
            "EVENT", null, true, false, "3", "17", "");
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(identity));
        var id = Convert.ToHexString(hash)[..20].ToLowerInvariant();
        var earlier = new HelloProjectScheduleItem { Date = Date.AddDays(-1), Title = new() { Content = "Before" } };
        var first = ScheduleIndex.For([earlier, show]);
        var second = ScheduleIndex.For([Show("Second", "10:00"), Show("Early", "09:00")]);
        var items = ScheduleIndex.Range([first, second], earlier.Date, Date).ToArray();
        Assert.Equal(["Before", "Early", "First", "Second"], items.Select(i => i.Title).ToArray());
        Assert.Equal(id, items[2].Id);
        Assert.Same(items[2], first.Find(id));
    }

    [Fact]
    public async Task ScheduleUsesTheSameIdsForSearchEventsAndDirectLinksUntilVersionChanges()
    {
        var version = "a";
        var show = Show("First", "10:00");
        var expected = show.ToDto();
        using var server = new Server(path => path switch
        {
            "/json/version.json" => new HelloProjectManifest { Version = version, ScheduleYears = [2026] },
            "/json/a/2026_schedules.json" => new HelloProjectScheduleArchive
                { Items = [Show("Last", null), show, show, Show("Next", "11:00"), Show("Other", "09:00")] },
            "/json/b/2026_schedules.json" => new HelloProjectScheduleArchive { Items = [Show("New", null)] },
            _ => throw new InvalidOperationException(path)
        });
        using var client = new HttpClient(server) { BaseAddress = new("https://helloproject.com") };
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var schedule = new ScheduleService(new HelloProjectClient(client, cache));
        var events = new EventsService(schedule, new EventsScraper(client), cache);
        var result = await events.GetEventsAsync(Date, Date, [], [3], [17], true, "tokyo", default);
        Assert.Equal(["Other", "First", "Next", "Last"], result.Items.Select(i => i.Title).ToArray());
        var byId = await schedule.GetByIdAsync(2026, expected.Id.ToUpperInvariant(), default);
        Assert.Same(result.Items[1], byId);
        Assert.Equal(expected.EventId, byId!.EventId);
        Assert.Equal(expected.Url, byId.Url);
        Assert.Equal(2, server.Calls);
        version = "b";
        cache.Remove("hello-project:manifest");
        Assert.Null(await schedule.GetByIdAsync(2026, expected.Id, default));
        Assert.Equal("New", Assert.Single((await schedule.SearchAsync(new() { From = Date, To = Date }, default)).Items).Title);
        Assert.Equal(4, server.Calls);
    }

    [Fact]
    public async Task NewsPaginatesAcrossYearsWithStringIdsAndFilters()
    {
        HelloProjectNewsItem Entry(int id, int year) => new()
        {
            Id = id, Date = new(year, 1, 1), Title = new() { Content = "Release" },
            ArtistsSearch = [3], Category = "NEWS"
        };
        using var server = new Server(path => path switch
        {
            "/json/version.json" => new HelloProjectManifest { Version = "a", NewsYears = [2025, 2026] },
            "/json/a/2026_news_list.json" => new HelloProjectNewsArchive { Items = [Entry(12, 2026), Entry(9, 2026), Entry(15, 2026)] },
            "/json/a/2025_news_list.json" => new HelloProjectNewsArchive { Items = [Entry(1, 2025)] },
            _ => throw new InvalidOperationException(path)
        });
        using var client = new HttpClient(server) { BaseAddress = new("https://helloproject.com") };
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var news = new NewsService(new HelloProjectClient(client, cache), new NewsScraper(client), cache);
        var first = await news.GetNewsAsync(1, 2, null, " news ", 3, "relea", default);
        Assert.Equal(["9", "15"], first.Items.Select(i => i.Id).ToArray());
        Assert.True(first.HasNextPage);
        Assert.Equal(2, server.Calls);
        var next = await news.GetNewsAsync(2, 2, null, null, null, null, default);
        Assert.Equal(["12", "1"], next.Items.Select(i => i.Id).ToArray());
        Assert.False(next.HasNextPage);
        Assert.Empty((await news.GetNewsAsync(1, 2, 2025, null, 4, null, default)).Items);
        Assert.Equal(3, server.Calls);
    }

    [Theory]
    [InlineData(ReleaseSort.Asc)]
    [InlineData(ReleaseSort.Desc)]
    public async Task ReleasesKeepFullNewSectionAndStableOrderForBothDirections(ReleaseSort sort)
    {
        HelloProjectReleaseItem Entry(int id, int year) => new()
        {
            Id = id, Date = new(year, 1, 1), Category = ["video"], CatalogNo = "ABC",
            ArtistsSearch = [3], ReleaseNamesSearch = [4], ReleaseName = "Band"
        };
        var first = new HelloProjectReleaseArchive { Items = [Entry(9, 2026), Entry(11, 2026), Entry(18, 2026)] };
        var second = new HelloProjectReleaseArchive { Items = [Entry(22, 2026), Entry(3, 2025)] };
        using var server = new Server(path => path switch
        {
            "/json/version.json" => new HelloProjectManifest { Version = "v", ReleaseYears = [2025, 2026] },
            "/json/v/new_release.json" or "/json/v/2026_releases.json" => first,
            "/json/v/2025_releases.json" => second,
            _ => throw new InvalidOperationException(path)
        });
        using var client = new HttpClient(server) { BaseAddress = new("https://helloproject.com") };
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var releases = new ReleaseService(new HelloProjectClient(client, cache), new ReleaseScraper(client), cache);
        var filters = new ReleaseSearchFilters { PageSize = 2, Page = 2, Sort = sort, Genre = " movie ",
            GroupIds = [3], ReleaseNameIds = [4], Artist = "ban", Query = " abc " };
        var page = await releases.GetReleaseAsync(filters, default);
        Assert.Equal(sort == ReleaseSort.Asc ? new[] { "18", "22" } : ["18", "11"], page.Items.Select(i => i.Id).ToArray());
        Assert.True(page.HasNextPage);
        Assert.Equal(3, page.NewReleases.Count);
        filters.NewOnly = true;
        var current = await releases.GetReleaseAsync(filters, default);
        Assert.Equal(3, current.NewReleases.Count);
        Assert.Equal(current.NewReleases[2].Id, Assert.Single(current.Items).Id);
        Assert.False(current.HasNextPage);
    }
}
