using Microsoft.Extensions.Caching.Memory;

namespace HpNetwork.Api.Services;

internal sealed record InstagramFile(byte[] Bytes, string Type, string Extension);

public sealed class InstagramMediaCache(IConfiguration config, InstagramRateLimit limit,
    ILogger<InstagramMediaCache> logger) : IDisposable
{
    private readonly MemoryCache memory = new(new MemoryCacheOptions
    {
        SizeLimit = Math.Clamp(config.GetValue("Instagram:MediaCacheMB", 128), 8, 1024) * 1024L * 1024L
    });
    private readonly TimeSpan lifetime = TimeSpan.FromMinutes(Math.Clamp(config.GetValue("Instagram:CacheMinutes", 10), 1, 60));
    private readonly SemaphoreSlim images = new(4);
    private readonly SemaphoreSlim videos = new(Math.Clamp(config.GetValue("Instagram:ParallelVideos", 2), 1, 4));

    internal Task<InstagramFile?> GetAsync(string key, CancellationToken ct, Func<Task<InstagramFile?>> load) =>
        memory.ShareAsync<InstagramFile?>(key, ct, async () =>
        {
            var kind = key.StartsWith("video:", StringComparison.Ordinal) ? "video" :
                key.StartsWith("original:", StringComparison.Ordinal) ? "original" : "preview";
            if (memory.TryGetValue(key, out InstagramFile? saved))
            {
                BackendMetrics.InstagramFile(kind, saved is null ? "negative" : "hit");
                return saved;
            }
            var slots = kind == "video" ? videos : images;
            await slots.WaitAsync(ct);
            try
            {
                if (limit.Paused)
                {
                    BackendMetrics.InstagramFile(kind, "paused");
                    return null;
                }
                var file = await load();
                BackendMetrics.InstagramFile(kind, file is null ? "missing" : "download", file?.Bytes.Length ?? 0);
                if (file != null)
                    memory.Set(key, file, new MemoryCacheEntryOptions().SetSize(file.Bytes.Length)
                        .SetAbsoluteExpiration(lifetime));
                return file;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                BackendMetrics.InstagramFile(kind, "error");
                logger.LogWarning("Instagram {Kind} unavailable ({Type})", kind, ex.GetType().Name);
                if (!limit.Paused)
                    memory.Set<InstagramFile?>(key, null, new MemoryCacheEntryOptions().SetSize(128)
                        .SetAbsoluteExpiration(TimeSpan.FromSeconds(30)));
                return null;
            }
            finally { slots.Release(); }
        });

    public void Dispose()
    {
        memory.Dispose();
        images.Dispose();
        videos.Dispose();
    }
}
