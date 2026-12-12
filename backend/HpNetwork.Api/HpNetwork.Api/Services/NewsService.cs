using HpNetwork.Api.Dtos;
using HpNetwork.Api.Scraping.Clients;
using HpNetwork.Api.Scraping.Scrapers;
using Microsoft.Extensions.Caching.Memory;

namespace HpNetwork.Api.Services;

public sealed class NewsService
{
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
        pageSize = Math.Clamp(pageSize, 1, 100);
        var manifest = await _client.GetManifestAsync(ct);
        var years = year.HasValue
            ? manifest.NewsYears.Where(value => value == year.Value)
            : manifest.NewsYears.OrderDescending();

        var normalizedType = string.IsNullOrWhiteSpace(type)
            ? "ALL"
            : type.Trim().ToUpperInvariant();

        var requiredCount = checked(page * pageSize + 1);
        var collected = new List<NewsItemDto>(requiredCount);

        foreach (var archiveYear in years)
        {
            var items = await _client.GetNewsAsync(archiveYear, ct);
            collected.AddRange(items
                .Where(item =>
                    normalizedType == "ALL" ||
                    item.Category.Equals(normalizedType, StringComparison.OrdinalIgnoreCase))
                .Where(item =>
                    groupId is null ||
                    item.ArtistsSearch.Contains(groupId.Value))
                .Where(item =>
                    string.IsNullOrWhiteSpace(query) ||
                    item.Title.Content.Contains(query, StringComparison.OrdinalIgnoreCase))
                .Select(HelloProjectMapping.ToDto));

            if (year.HasValue || collected.Count >= requiredCount)
                break;
        }

        var ordered = collected
            .OrderByDescending(item => item.Date)
            .ThenByDescending(item => item.Id)
            .ToList();

        var offset = (page - 1) * pageSize;

        return new PagedResult<NewsItemDto>
        {
            Items = ordered.Skip(offset).Take(pageSize).ToList(),
            Page = page,
            PageSize = pageSize,
            HasNextPage = ordered.Count > offset + pageSize,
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

        var detail = await _detailScraper.ScrapeNewsDetailAsync(id, ct);
        if (detail is null)
            return null;

        _cache.Set(cacheKey, detail, TimeSpan.FromMinutes(90));
        return detail;
    }
}
