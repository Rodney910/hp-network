using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using HpNetwork.Api.Scraping.Scrapers;
using Microsoft.Extensions.Caching.Memory;

namespace HpNetwork.Api.Services;

public sealed class InstagramPhotos(InstagramPublicFeed feed, IHttpClientFactory clients,
    IMemoryCache cache, InstagramRateLimit limit, ILogger<InstagramPhotos> logger) : BackgroundService
{
    private readonly SemaphoreSlim[] locks = Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1, 1)).ToArray();
    private readonly SemaphoreSlim downloads = new(3);

    // Keep a distinct key even when Instagram serves both sizes from the same CDN path.
    private static readonly ConditionalWeakTable<InstagramMedia, string> Keys = new();
    private static string Key(InstagramMedia media) => Keys.GetValue(media, static item =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("full:" + item.FileName))));

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var complete = new ConcurrentDictionary<string, InstagramPost>();
        var options = new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = ct };
        while (!ct.IsCancellationRequested)
        {
            var snapshot = feed.Current;
            try
            {
                var pending = snapshot.Posts.Where(p =>
                    !complete.TryGetValue(p.Id, out var previous) || !ReferenceEquals(previous, p));
                foreach (var batch in pending.Chunk(8))
                {
                    if (limit.Paused || feed.PrioritizeFeed || snapshot != feed.Current) break;
                    await Parallel.ForEachAsync(batch, options, async (post, token) =>
                    {
                        var ready = true;
                        for (var i = 0; i < post.Media.Length; i++)
                        {
                            if (limit.Paused || feed.PrioritizeFeed || snapshot != feed.Current) return;
                            var media = post.Media[i];
                            if (media.Video) continue;
                            if (await ResolveAsync(post, i, token) == media.FileName) ready = false;
                        }
                        if (ready) complete[post.Id] = post;
                    });
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Could not finish updating Instagram photos");
            }
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
        }
    }

    public async Task<string> ResolveAsync(InstagramPost post, int index, CancellationToken ct)
    {
        var media = post.Media[index];
        if (media.Video) return media.FileName;
        var key = Key(media);
        if (feed.CachedImage(key) is { } saved)
        {
            BackendMetrics.Image("instagram");
            return saved;
        }
        var gate = locks[(post.Shortcode.GetHashCode() & int.MaxValue) % locks.Length];
        await gate.WaitAsync(ct);
        try
        {
            if (feed.CachedImage(key) is { } existing)
            {
                BackendMetrics.Image("instagram");
                return existing;
            }
            var detailKey = "instagram:detail:" + post.Shortcode;
            if (limit.Paused || cache.TryGetValue(key, out _) ||
                cache.TryGetValue(detailKey + ":failed", out _)) return media.FileName;
            await downloads.WaitAsync(ct);
            try
            {
                using var client = clients.CreateClient("InstagramPublic");
                var photos = (await cache.InstagramDetailAsync(client, post.Shortcode, ct)).Photos;
                // Older archives have no asset IDs. Only use position if the carousel still matches.
                var photo = media.AssetId is not null
                    ? photos.FirstOrDefault(p => p?.Id == media.AssetId)
                    : photos.Length == post.Media.Length &&
                      photos.Select((p, i) => (p is null) == post.Media[i].Video).All(match => match)
                        ? photos[index] : null;
                if (photo?.Largest is not { } url)
                {
                    cache.Set(key, false, TimeSpan.FromHours(6));
                    return media.FileName;
                }
                return await feed.StoreImageAsync(client, url, key, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                if (limit.Paused) return media.FileName;
                var failed = cache.TryGetValue(detailKey, out _) ? key : detailKey + ":failed";
                cache.Set(failed, true, TimeSpan.FromMinutes(15));
                logger.LogWarning("Keeping Instagram preview for {Code}/{Index} ({Reason})",
                    post.Shortcode, index, ex.GetType().Name);
                return media.FileName;
            }
            finally { downloads.Release(); }
        }
        finally { gate.Release(); }
    }
}
