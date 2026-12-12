using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HpNetwork.Api.Models.HelloProject;
using Microsoft.Extensions.Caching.Memory;

namespace HpNetwork.Api.Scraping.Clients;

/// <summary>
/// Reads Hello! Project's public, versioned JSON datasets.
/// </summary>
public sealed class HelloProjectClient
{
    private const string ManifestCacheKey = "hello-project:manifest";
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> CacheLocks = new();
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly IMemoryCache _cache;

    public HelloProjectClient(HttpClient http, IMemoryCache cache)
    {
        _http = http;
        _cache = cache;
    }

    public Task<HelloProjectManifest> GetManifestAsync(CancellationToken ct = default) =>
        GetManifestAsync(forceRefresh: false, ct);

    public async Task<IReadOnlyList<HelloProjectNewsItem>> GetNewsAsync(
        int year,
        CancellationToken ct = default)
    {
        var archive = await GetVersionedArchiveAsync<HelloProjectNewsArchive>(
            year,
            static manifest => manifest.NewsYears,
            static (version, requestedYear) => $"/json/{version}/{requestedYear}_news_list.json",
            ct);

        return archive?.Items ?? [];
    }

    public async Task<IReadOnlyList<HelloProjectScheduleItem>> GetSchedulesAsync(
        int year,
        CancellationToken ct = default)
    {
        var archive = await GetVersionedArchiveAsync<HelloProjectScheduleArchive>(
            year,
            static manifest => manifest.ScheduleYears,
            static (version, requestedYear) => $"/json/{version}/{requestedYear}_schedules.json",
            ct);

        return archive?.Items ?? [];
    }

    public async Task<IReadOnlyList<HelloProjectReleaseItem>> GetReleasesAsync(
        int year,
        CancellationToken ct = default)
    {
        var archive = await GetVersionedArchiveAsync<HelloProjectReleaseArchive>(
            year,
            static manifest => manifest.ReleaseYears,
            static (version, requestedYear) => $"/json/{version}/{requestedYear}_releases.json",
            ct,
            notFoundFallback: new HelloProjectReleaseArchive());

        return archive?.Items ?? [];
    }

    public async Task<IReadOnlyList<HelloProjectReleaseItem>> GetNewReleasesAsync(
        CancellationToken ct = default)
    {
        var archive = await GetVersionedResourceAsync<HelloProjectReleaseArchive>(
            static version => $"/json/{version}/new_release.json",
            ct);

        return archive.Items;
    }

    private async Task<TArchive?> GetVersionedArchiveAsync<TArchive>(
        int year,
        Func<HelloProjectManifest, IReadOnlyList<int>> availableYears,
        Func<string, int, string> pathFactory,
        CancellationToken ct,
        TArchive? notFoundFallback = null)
        where TArchive : class
    {
        var manifest = await GetManifestAsync(ct);
        if (!availableYears(manifest).Contains(year))
            return null;

        return await GetVersionedResourceAsync<TArchive>(
            version => pathFactory(version, year),
            ct,
            notFoundFallback);
    }

    private async Task<T> GetVersionedResourceAsync<T>(
        Func<string, string> pathFactory,
        CancellationToken ct,
        T? notFoundFallback = null)
        where T : class
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var manifest = await GetManifestAsync(forceRefresh: attempt > 0, ct);
            var path = pathFactory(manifest.Version);

            try
            {
                return await GetCachedJsonAsync<T>(
                    $"hello-project:dataset:{path}",
                    path,
                    TimeSpan.FromHours(6),
                    ct);
            }
            catch (HttpRequestException ex) when (
                attempt == 0 &&
                ex.StatusCode == HttpStatusCode.NotFound)
            {
                _cache.Remove(ManifestCacheKey);
            }
            catch (HttpRequestException ex) when (
                ex.StatusCode == HttpStatusCode.NotFound &&
                notFoundFallback is not null)
            {
                return notFoundFallback;
            }
        }

        throw new InvalidOperationException("Unable to resolve the current Hello! Project dataset.");
    }

    private Task<HelloProjectManifest> GetManifestAsync(
        bool forceRefresh,
        CancellationToken ct)
    {
        if (forceRefresh)
            _cache.Remove(ManifestCacheKey);

        return GetCachedJsonAsync<HelloProjectManifest>(
            ManifestCacheKey,
            "/json/version.json",
            TimeSpan.FromMinutes(5),
            ct);
    }

    private async Task<T> GetCachedJsonAsync<T>(
        string cacheKey,
        string path,
        TimeSpan cacheDuration,
        CancellationToken ct)
        where T : class
    {
        if (_cache.TryGetValue(cacheKey, out T? cached) && cached is not null)
            return cached;

        var cacheLock = CacheLocks.GetOrAdd(cacheKey, static _ => new SemaphoreSlim(1, 1));
        await cacheLock.WaitAsync(ct);

        try
        {
            if (_cache.TryGetValue(cacheKey, out cached) && cached is not null)
                return cached;

            using var response = await _http.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();

            var value = await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct)
                ?? throw new JsonException($"The upstream response for '{path}' was empty.");

            _cache.Set(cacheKey, value, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = cacheDuration,
                SlidingExpiration = TimeSpan.FromMinutes(30)
            });

            return value;
        }
        finally
        {
            cacheLock.Release();
        }
    }
}
