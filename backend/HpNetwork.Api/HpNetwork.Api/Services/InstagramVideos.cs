using System.Text.RegularExpressions;
using HpNetwork.Api.Scraping.Scrapers;
using Microsoft.Extensions.Caching.Memory;

namespace HpNetwork.Api.Services;

public sealed class InstagramVideos(InstagramPublicFeed feed, IHttpClientFactory clients,
    IMemoryCache cache, ILogger<InstagramVideos> logger)
{
    private readonly SemaphoreSlim downloads = new(2);
    private readonly SemaphoreSlim[] locks = Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1, 1)).ToArray();
    private const long Limit = 128L * 1024 * 1024;

    public async Task<string?> GetAsync(string code, int index, CancellationToken ct)
    {
        if (!Regex.IsMatch(code, @"\A[A-Za-z0-9_-]{1,64}\z")) return null;
        var post = feed.Current.ByCode.GetValueOrDefault(code);
        if (post is null || index < 0 || index >= post.Media.Length || !post.Media[index].Video) return null;
        var folder = Path.Combine(feed.DirectoryPath, "videos");
        var path = Path.Combine(folder, Path.GetFileNameWithoutExtension(post.Media[index].FileName) + ".mp4");
        if (File.Exists(path)) return path;
        var gate = locks[(path.GetHashCode() & int.MaxValue) % locks.Length];
        await gate.WaitAsync(ct);
        try
        {
            if (File.Exists(path)) return path;
            if (cache.TryGetValue(path, out _)) return null;
            await downloads.WaitAsync(ct);
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(90));
                using var client = clients.CreateClient("InstagramPublic");
                var detail = await cache.InstagramDetailAsync(client, code, timeout.Token);
                var url = detail.Videos.ElementAtOrDefault(index);
                if (url is not null)
                {
                    Directory.CreateDirectory(folder);
                    await DownloadAsync(client, url, path, timeout.Token);
                    return path;
                }
                cache.Set(path, false, TimeSpan.FromHours(1));
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning("Instagram video {Code}/{Index} unavailable ({Reason})", code, index, ex.GetType().Name);
                cache.Set(path, false, TimeSpan.FromMinutes(5));
            }
            finally { downloads.Release(); }
            return null;
        }
        finally { gate.Release(); }
    }

    private static async Task DownloadAsync(HttpClient client, Uri url, string path, CancellationToken ct)
    {
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        var headers = response.Content.Headers;
        if (response.StatusCode != System.Net.HttpStatusCode.OK || headers.ContentType?.MediaType != "video/mp4" ||
            headers.ContentLength is > Limit or 0) throw new InvalidDataException();
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using var input = await response.Content.ReadAsStreamAsync(ct);
            await using (var output = File.Create(temp))
            {
                var buffer = new byte[81920];
                await input.ReadExactlyAsync(buffer.AsMemory(0, 12), ct);
                if (!buffer.AsSpan(4, 4).SequenceEqual("ftyp"u8)) throw new InvalidDataException();
                await output.WriteAsync(buffer.AsMemory(0, 12), ct);
                int read;
                while ((read = await input.ReadAsync(buffer.AsMemory(), ct)) > 0)
                {
                    if (output.Position + read > Limit) throw new InvalidDataException();
                    await output.WriteAsync(buffer.AsMemory(0, read), ct);
                }
            }
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }
}
