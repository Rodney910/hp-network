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
        filters.PageSize = Math.Clamp(filters.PageSize, 1, 100);
        var manifest = await _client.GetManifestAsync(ct);
        var newReleasesTask = _client.GetNewReleasesAsync(ct);
        var requiredCount = checked(filters.Page * filters.PageSize + 1);

        if (filters.NewOnly)
        {
            var newOnlyItems = MapAndOrder(
                (await newReleasesTask).Where(item => Matches(item, filters)),
                filters.Sort);
            var newOnlyOffset = (filters.Page - 1) * filters.PageSize;

            return new ReleaseSearchResponse
            {
                NewReleases = newOnlyItems,
                Items = newOnlyItems
                    .Skip(newOnlyOffset)
                    .Take(filters.PageSize)
                    .ToList(),
                Page = filters.Page,
                PageSize = filters.PageSize,
                HasNextPage = newOnlyItems.Count > newOnlyOffset + filters.PageSize,
                AvailableYears = manifest.ReleaseYears.OrderDescending().ToArray()
            };
        }

        var collected = new List<HelloProjectReleaseItem>(requiredCount);
        var years = filters.Year.HasValue
            ? manifest.ReleaseYears.Where(value => value == filters.Year.Value)
            : filters.Sort == ReleaseSort.Desc
                ? manifest.ReleaseYears.OrderDescending()
                : manifest.ReleaseYears.Order();

        foreach (var year in years)
        {
            var items = await _client.GetReleasesAsync(year, ct);
            collected.AddRange(items.Where(item => Matches(item, filters)));

            if (filters.Year.HasValue || collected.Count >= requiredCount)
                break;
        }

        var materialized = MapAndOrder(collected, filters.Sort);
        var newReleases = MapAndOrder(
            (await newReleasesTask).Where(item => Matches(item, filters)),
            filters.Sort);
        var offset = (filters.Page - 1) * filters.PageSize;

        return new ReleaseSearchResponse
        {
            NewReleases = newReleases,
            Items = materialized.Skip(offset).Take(filters.PageSize).ToList(),
            Page = filters.Page,
            PageSize = filters.PageSize,
            HasNextPage = materialized.Count > offset + filters.PageSize,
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

        var detail = await _detailScraper.ScrapeReleaseDetailAsync(id, ct);
        if (detail is null)
            return null;

        _cache.Set(cacheKey, detail, TimeSpan.FromMinutes(90));
        return detail;
    }

    private static bool Matches(
        HelloProjectReleaseItem item,
        ReleaseSearchFilters filters)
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

        if (!string.IsNullOrWhiteSpace(filters.Genre))
        {
            var genre = filters.Genre.Trim();
            if (GenreAliases.TryGetValue(genre, out var alias))
                genre = alias;

            if (!item.Category.Contains(genre, StringComparer.OrdinalIgnoreCase))
                return false;
        }

        if (!string.IsNullOrWhiteSpace(filters.Artist) &&
            !item.ReleaseName.Contains(filters.Artist, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(filters.Query))
        {
            var query = filters.Query.Trim();
            if (!item.Title.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !item.ReleaseName.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !(item.CatalogNo?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false))
            {
                return false;
            }
        }

        return true;
    }

    private static List<ReleaseItemDto> MapAndOrder(
        IEnumerable<HelloProjectReleaseItem> items,
        ReleaseSort sort)
    {
        var mapped = items.Select(HelloProjectMapping.ToDto);

        return sort == ReleaseSort.Asc
            ? mapped
                .OrderBy(item => item.ReleaseDate)
                .ThenBy(item => item.Id)
                .ToList()
            : mapped
                .OrderByDescending(item => item.ReleaseDate)
                .ThenByDescending(item => item.Id)
                .ToList();
    }
}
