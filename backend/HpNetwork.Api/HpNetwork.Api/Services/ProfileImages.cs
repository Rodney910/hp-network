using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace HpNetwork.Api.Services;

public sealed class ProfileImages(ProfileCache cache, IHttpClientFactory clients)
{
    private sealed record Image(string FileName, string? ETag, DateTimeOffset? Modified);
    private static readonly Dictionary<string, string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = ".jpg",
        ["image/png"] = ".png",
        ["image/webp"] = ".webp",
        ["image/avif"] = ".avif",
        ["image/svg+xml"] = ".svg"
    };

    private string Folder => Path.Combine(cache.DirectoryPath, "images");

    private readonly ImageFileIndex images = new(cache.DirectoryPath,
        Extensions.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal));

    public (string Path, string Type)? Find(string fileName) =>
        fileName.Length > 64 ? images.Find(fileName) : null;

    public string? Version(string url)
    {
        var image = cache.Peek<Image>("image:" + url);
        return image is not null && Find(image.FileName) is not null ? image.FileName : null;
    }

    public Dictionary<string, string> Versions(IEnumerable<string?> urls)
    {
        var versions = new Dictionary<string, string>();
        foreach (var url in urls)
            if (url is not null && cache.Peek<Image>("image:" + url) is { } image &&
                images.Lookup(image.FileName, verify: false) is not null) versions[url] = image.FileName;
        return versions;
    }

    public async Task RefreshAsync(string url, TimeSpan interval, CancellationToken ct)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            uri.Host is not ("helloproject.com" or "www.helloproject.com") ||
            !uri.IsDefaultPort || uri.UserInfo.Length > 0) return;

        var exists = Version(url) is not null;
        var downloaded = 0;
        await cache.GetAsync<Image>("image:" + url, exists ? interval : TimeSpan.Zero, true,
            previous => DownloadAsync(uri, exists ? previous : null, size => downloaded = size, ct), ct);
        if (downloaded > 0 || exists) BackendMetrics.Image("profiles", downloaded);
    }

    private async Task<Image> DownloadAsync(Uri uri, Image? previous, Action<int> downloaded, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        if (EntityTagHeaderValue.TryParse(previous?.ETag, out var tag))
            request.Headers.IfNoneMatch.Add(tag);
        request.Headers.IfModifiedSince = previous?.Modified;

        using var client = clients.CreateClient("ProfileImages");
        using var response = await client.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.NotModified && previous is not null) return previous;
        var headers = response.Content.Headers;
        if (response.StatusCode != HttpStatusCode.OK ||
            !Extensions.TryGetValue(headers.ContentType?.MediaType ?? "", out var extension))
            throw new InvalidDataException($"Unexpected image response for {uri.AbsolutePath}.");

        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        if (bytes.Length == 0) throw new InvalidDataException("Empty profile image.");
        var fileName = Convert.ToHexString(SHA256.HashData(bytes)) + extension;
        var path = Path.Combine(Folder, fileName);
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(Folder);
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await File.WriteAllBytesAsync(temp, bytes, ct);
                File.Move(temp, path, overwrite: true);
            }
            finally
            {
                File.Delete(temp);
            }
        }
        images.Register(fileName);
        downloaded(bytes.Length);
        return new Image(fileName, response.Headers.ETag?.ToString(), headers.LastModified);
    }
}
