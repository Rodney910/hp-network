using HpNetwork.Api.Dtos;
using HpNetwork.Api.Enums;
using HpNetwork.Api.Models;
using HpNetwork.Api.Models.HelloProject;
using HpNetwork.Api.Scraping.Clients;
using HpNetwork.Api.Scraping.Scrapers;
using Microsoft.Extensions.Caching.Memory;

namespace HpNetwork.Api.Services;

public sealed class ReleaseService
{
    private static readonly IReadOnlyDictionary<string, string> GenreAliases =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["movie"] = "video",
            ["photographs"] = "photoBook",
            ["books"] = "book"
        };

    private static readonly ArchiveOrder<HelloProjectReleaseItem> Order = new(item => item.Date, item => item.Id);
    private readonly HelloProjectClient _client;
    private readonly ReleaseScraper _detailScraper;
    private readonly IMemoryCache _cache;

    public ReleaseService(
        HelloProjectClient client,
        ReleaseScraper detailScraper,
        IMemoryCache cache)
    {
        _client = client;
        _detailScraper = detailScraper;
        _cache = cache;
    }

    public async Task<ReleaseSearchResponse> GetReleaseAsync(
        ReleaseSearchFilters filters,
        CancellationToken ct)
    {
        filters.PageSize = Math.Clamp(filters.PageSize, 1, ArchivePagination.MaxPageSize);
        var manifest = await _client.GetManifestAsync(ct);
        var newReleasesTask = _client.GetNewReleasesAsync(ct);
        var requiredCount = checked(filters.Page * filters.PageSize + 1);

        var ascending = filters.Sort == ReleaseSort.Asc;
        var genre = filters.Genre?.Trim();
        if (genre is not null && GenreAliases.TryGetValue(genre, out var alias)) genre = alias;
        var query = filters.Query?.Trim();
        bool MatchesFilter(HelloProjectReleaseItem item) => Matches(item, filters, genre, query);

        var collected = new List<HelloProjectReleaseItem>();
        if (!filters.NewOnly)
        {
            var years = filters.Year.HasValue
                ? manifest.ReleaseYears.Where(value => value == filters.Year.Value)
                : ascending ? manifest.ReleaseYears.Order() : manifest.ReleaseYears.OrderDescending();

            foreach (var year in years)
            {
                var items = await _client.GetReleasesAsync(year, ct);
                Order.Collect(collected, items, ascending, MatchesFilter, requiredCount);
                if (filters.Year.HasValue || collected.Count >= requiredCount) break;
            }
        }

        // NewReleases is a complete section of the response, independent of page size.
        var newReleases = Order.Ordered(await newReleasesTask, ascending).Where(MatchesFilter)
            .Select(HelloProjectMapping.ToDto).ToList();
        var offset = (filters.Page - 1) * filters.PageSize;
        var count = filters.NewOnly ? newReleases.Count : collected.Count;
        return new ReleaseSearchResponse
        {
            NewReleases = newReleases,
            Items = filters.NewOnly
                ? newReleases.Skip(offset).Take(filters.PageSize).ToList()
                : collected.Skip(offset).Take(filters.PageSize).Select(HelloProjectMapping.ToDto).ToList(),
            Page = filters.Page,
            PageSize = filters.PageSize,
            HasNextPage = filters.Page < ArchivePagination.MaxPage && count >= requiredCount,
            AvailableYears = manifest.ReleaseYears.OrderDescending().ToArray()
        };
    }

    public async Task<ReleaseDetailDto?> GetReleaseDetailAsync(
        string id,
        CancellationToken ct)
    {
        var cacheKey = $"release:detail:{id}";
        if (_cache.TryGetValue(cacheKey, out ReleaseDetailDto? cached) && cached is not null)
            return cached;

        return await _cache.ShareAsync(cacheKey, ct, async () =>
        {
            if (_cache.TryGetValue(cacheKey, out ReleaseDetailDto? existing)) return existing;
            var detail = await _detailScraper.ScrapeReleaseDetailAsync(id, ct);
            if (detail is not null) _cache.Set(cacheKey, detail, TimeSpan.FromMinutes(90));
            return detail;
        });
    }

    private static bool Matches(
        HelloProjectReleaseItem item,
        ReleaseSearchFilters filters, string? genre, string? query)
    {
        if (filters.Year.HasValue && item.Date.Year != filters.Year.Value)
            return false;

        if (filters.GroupIds.Count > 0 &&
            !item.ArtistsSearch.Any(filters.GroupIds.Contains))
        {
            return false;
        }

        if (filters.ReleaseNameIds.Count > 0 &&
            !item.ReleaseNamesSearch.Any(filters.ReleaseNameIds.Contains))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(genre) && !item.Category.Contains(genre, StringComparer.OrdinalIgnoreCase))
            return false;

        if (!string.IsNullOrWhiteSpace(filters.Artist) &&
            !item.ReleaseName.Contains(filters.Artist, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(query))
        {
            if (!item.Title.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !item.ReleaseName.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !(item.CatalogNo?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false))
            {
                return false;
            }
        }

        return true;
    }
}
