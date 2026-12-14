using System.Net;
using HpNetwork.Api.Scraping.Scrapers;

namespace HpNetwork.Api.Services;

public sealed class InstagramPhotos(InstagramPublicFeed feed, IHttpClientFactory clients,
    InstagramMediaCache cache, InstagramExtractor extractor)
{
    internal async Task<InstagramFile?> PreviewAsync(string file, CancellationToken ct)
    {
        var separator = file.IndexOf('~');
        if (separator <= 0) return null;
        return await cache.GetAsync("preview:" + file, ct, async () =>
        {
            var post = await feed.PostAsync(file[..separator], ct);
            var media = post?.Media.FirstOrDefault(m => m.FileName == file);
            if (post is null || media is null) return null;
            using var client = clients.CreateClient("InstagramPublic");
            if (media.PreviewUrl is { } url)
            {
                try { return await DownloadAsync(client, url, ct); }
                catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.Forbidden
                    or HttpStatusCode.NotFound or HttpStatusCode.Gone) { }
            }
            var detail = await extractor.DetailAsync(client, post.Shortcode,
                !media.Video && post.Media.Length == 1 ? post.Id : null, ct);
            var asset = detail.Assets?.FirstOrDefault(a => a.Id == media.AssetId && a.Video == media.Video);
            if (detail.Restricted || asset is null) return null;
            return await DownloadAsync(client, new Uri(asset.Url), ct);
        });
    }

    internal async Task<(InstagramFile? File, bool Original)> ResolveAsync(InstagramPost post, int index, CancellationToken ct)
    {
        var media = post.Media[index];
        if (!media.Video)
        {
            var original = await cache.GetAsync("original:" + media.FileName, ct, async () =>
            {
                using var client = clients.CreateClient("InstagramPublic");
                var detail = await extractor.DetailAsync(client, post.Shortcode, post.Media.Length == 1 ? post.Id : null, ct);
                if (detail.Restricted || detail.Photos.FirstOrDefault(p => p?.Id == media.AssetId)?.Largest is not { } url)
                    return null;
                return await DownloadAsync(client, url, ct);
            });
            if (original != null) return (original, true);
        }
        return (await PreviewAsync(media.FileName, ct), false);
    }

    private static async Task<InstagramFile> DownloadAsync(HttpClient client, Uri url, CancellationToken ct)
    {
        if (!InstagramScraper.IsMediaUrl(url)) throw new InvalidDataException();
        using var response = await client.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        var type = response.Content.Headers.ContentType?.MediaType;
        var extension = type switch
        {
            "image/jpeg" => ".jpg", "image/webp" => ".webp", "image/png" => ".png", "image/avif" => ".avif",
            _ => throw new InvalidDataException("Invalid Instagram image.")
        };
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        if (response.StatusCode != HttpStatusCode.OK || bytes.Length == 0) throw new InvalidDataException();
        return new(bytes, type, extension);
    }
}
