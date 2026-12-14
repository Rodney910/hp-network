using HpNetwork.Api.Dtos;
using HpNetwork.Api.Models;
using HpNetwork.Api.Models.HelloProject;
using HpNetwork.Api.Scraping.Clients;
using HpNetwork.Api.Scraping.Scrapers;
using Microsoft.Extensions.Caching.Memory;

namespace HpNetwork.Api.Services;

public sealed class NewsService
{
    private static readonly ArchiveOrder<HelloProjectNewsItem> Order = new(item => item.Date, item => item.Id);
    private readonly HelloProjectClient _client;
    private readonly NewsScraper _detailScraper;
    private readonly IMemoryCache _cache;

    public NewsService(
        HelloProjectClient client,
        NewsScraper detailScraper,
        IMemoryCache cache)
    {
        _client = client;
        _detailScraper = detailScraper;
        _cache = cache;
    }

    public async Task<PagedResult<NewsItemDto>> GetNewsAsync(
        int page,
        int pageSize,
        int? year,
        string? type,
        int? groupId,
        string? query,
        CancellationToken ct)
    {
        pageSize = Math.Clamp(pageSize, 1, ArchivePagination.MaxPageSize);
        var manifest = await _client.GetManifestAsync(ct);
        var years = year.HasValue
            ? manifest.NewsYears.Where(value => value == year.Value)
            : manifest.NewsYears.OrderDescending();

        var normalizedType = string.IsNullOrWhiteSpace(type)
            ? "ALL"
            : type.Trim().ToUpperInvariant();

        var requiredCount = checked(page * pageSize + 1);
        var collected = new List<HelloProjectNewsItem>();
        var search = !string.IsNullOrWhiteSpace(query);
        bool Matches(HelloProjectNewsItem item) =>
            (normalizedType == "ALL" || item.Category.Equals(normalizedType, StringComparison.OrdinalIgnoreCase)) &&
            (groupId is null || item.ArtistsSearch.Contains(groupId.Value)) &&
            (!search || item.Title.Content.Contains(query!, StringComparison.OrdinalIgnoreCase));

        foreach (var archiveYear in years)
        {
            var items = await _client.GetNewsAsync(archiveYear, ct);
            Order.Collect(collected, items, false, Matches, requiredCount);

            if (year.HasValue || collected.Count >= requiredCount)
                break;
        }

        var offset = (page - 1) * pageSize;

        return new PagedResult<NewsItemDto>
        {
            Items = collected.Skip(offset).Take(pageSize).Select(HelloProjectMapping.ToDto).ToList(),
            Page = page,
            PageSize = pageSize,
            HasNextPage = page < ArchivePagination.MaxPage && collected.Count >= requiredCount,
            AvailableYears = manifest.NewsYears.OrderDescending().ToArray()
        };
    }

    public async Task<NewsDetailDto?> GetNewsDetailAsync(
        string id,
        CancellationToken ct)
    {
        var cacheKey = $"news:detail:{id}";
        if (_cache.TryGetValue(cacheKey, out NewsDetailDto? cached) && cached is not null)
            return cached;

        return await _cache.ShareAsync(cacheKey, ct, async () =>
        {
            if (_cache.TryGetValue(cacheKey, out NewsDetailDto? existing)) return existing;
            var detail = await _detailScraper.ScrapeNewsDetailAsync(id, ct);
            if (detail is not null) _cache.Set(cacheKey, detail, TimeSpan.FromMinutes(90));
            return detail;
        });
    }
}
