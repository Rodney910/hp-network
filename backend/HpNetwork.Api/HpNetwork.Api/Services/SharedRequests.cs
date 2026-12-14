using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using HpNetwork.Api.Scraping.Scrapers;
using Microsoft.Extensions.Caching.Memory;

namespace HpNetwork.Api.Services;

internal static class SharedRequests
{
    private sealed record Request<T>(CancellationToken Owner, Lazy<Task<T>> Work);

    private static class Pending<T>
    {
        internal static readonly ConditionalWeakTable<IMemoryCache, ConcurrentDictionary<string, Request<T>>> ByCache = new();
    }

    // Share only in-flight work. Each caller retains its own cancellation token.
    // If the initiating request disconnects, another waiting caller can take over.
    internal static async Task<T> ShareAsync<T>(this IMemoryCache cache, string key,
        CancellationToken ct, Func<Task<T>> load)
    {
        var pending = Pending<T>.ByCache.GetOrCreateValue(cache);
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var candidate = new Request<T>(ct, new Lazy<Task<T>>(load));
            var active = pending.GetOrAdd(key, candidate);
            try
            {
                if (active == candidate) return await active.Work.Value;
                return await active.Work.Value.WaitAsync(ct);
            }
            catch (OperationCanceledException) when (active != candidate && active.Owner.IsCancellationRequested &&
                !ct.IsCancellationRequested)
            {
                pending.TryRemove(new(key, active));
            }
            finally
            {
                if (active == candidate) pending.TryRemove(new(key, active));
            }
        }
    }

    internal static Task<T?> GetSharedAsync<T>(this IMemoryCache cache, string key, CancellationToken ct,
        Func<ICacheEntry, Task<T>> load)
    {
        if (cache.TryGetValue(key, out T? value)) return Task.FromResult(value);
        return cache.ShareAsync(key, ct, () => cache.GetOrCreateAsync(key, load));
    }

    internal static async Task<InstagramScraper.Detail> InstagramDetailAsync(
        this IMemoryCache cache, HttpClient client, string code, CancellationToken ct)
    {
        var detail = await cache.GetSharedAsync("instagram:detail:" + code, ct, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            return InstagramScraper.ReadDetailAsync(client, code, ct);
        });
        return detail ?? throw new InvalidDataException("Missing Instagram detail.");
    }
}
