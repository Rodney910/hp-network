using HpNetwork.Api.Scraping.Scrapers;

namespace HpNetwork.Api.Services;

public sealed class InstagramVideos(InstagramPublicFeed feed, IHttpClientFactory clients,
    InstagramMediaCache cache, InstagramExtractor extractor)
{
    private const int Limit = 128 * 1024 * 1024;

    internal static Uri? VideoFor(InstagramScraper.Detail detail, InstagramPost post, int index)
    {
        if (detail.Assets is not { } assets || !post.Media[index].Video) return null;
        if (post.Media[index].AssetId is { } id)
            index = Array.FindIndex(assets, a => a.Video && a.Id == id);
        else if (!assets.Select(a => a.Video).SequenceEqual(post.Media.Select(m => m.Video))) return null;
        return index < 0 ? null : detail.Videos[index];
    }

    internal async Task<InstagramFile?> GetAsync(string code, int index, CancellationToken ct)
    {
        var post = await feed.PostAsync(code, ct);
        if (post is null || index < 0 || index >= post.Media.Length || !post.Media[index].Video) return null;
        return await cache.GetAsync("video:" + post.Media[index].FileName, ct, async () =>
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(90));
            using var client = clients.CreateClient("InstagramPublic");
            var detail = await extractor.DetailAsync(client, code, null, timeout.Token);
            var url = VideoFor(detail, post, index);
            if (url is null || detail.Restricted || !InstagramScraper.IsMediaUrl(url)) return null;
            using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            var headers = response.Content.Headers;
            if (response.StatusCode != System.Net.HttpStatusCode.OK || headers.ContentType?.MediaType != "video/mp4" ||
                headers.ContentLength is > Limit or 0) throw new InvalidDataException();
            byte[] bytes;
            if (headers.ContentLength is long size)
            {
                bytes = new byte[checked((int)size)];
                await using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
                await input.ReadExactlyAsync(bytes, timeout.Token);
            }
            else
            {
                await response.Content.LoadIntoBufferAsync(Limit, timeout.Token);
                bytes = await response.Content.ReadAsByteArrayAsync(timeout.Token);
            }
            if (bytes.Length < 12 || !bytes.AsSpan(4, 4).SequenceEqual("ftyp"u8)) throw new InvalidDataException();
            return new InstagramFile(bytes, "video/mp4", ".mp4");
        });
    }
}
