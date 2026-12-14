using System.Net;
using System.Security.Cryptography;
using HpNetwork.Api.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HpNetwork.Api.Tests;

public sealed class ImageIndexTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("haronavi-images-");
    public void Dispose() => root.Delete(true);

    private sealed class Photos : HttpMessageHandler, IHttpClientFactory
    {
        public int Calls;
        public HttpClient CreateClient(string name) => new(this, false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            Assert.Null(request.Headers.IfModifiedSince);
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) };
            response.Content.Headers.ContentType = new("image/webp");
            response.Content.Headers.LastModified = DateTimeOffset.UnixEpoch;
            return Task.FromResult(response);
        }
    }

    private IConfiguration Config() => new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string, string?>
        {
            ["Profiles:Directory"] = root.FullName,
            ["Instagram:PublicDirectory"] = root.FullName
        }).Build();

    [Fact]
    public async Task ProfileImagesRegisterImmediatelySurviveRestartAndRecoverAfterDeletion()
    {
        using var client = new Photos();
        ProfileImages Open() => new(new ProfileCache(Config(), NullLogger<ProfileCache>.Instance), client);
        const string url = "https://helloproject.com/cover.webp";
        var images = Open();
        await images.RefreshAsync(url, TimeSpan.FromHours(6), default);
        var name = Convert.ToHexString(SHA256.HashData(new byte[] {1, 2, 3})) + ".webp";
        Assert.Equal(name, images.Versions([url])[url]);
        images = Open();
        Assert.Equal(name, images.Version(url));
        var image = images.Find(name)!.Value;
        Assert.Equal("image/webp", image.Type);
        await images.RefreshAsync(url, TimeSpan.FromHours(6), default);
        Assert.Equal(1, client.Calls);
        File.Delete(image.Path);
        Assert.Null(images.Find(name));
        Assert.Empty(images.Versions([url]));
        await images.RefreshAsync(url, TimeSpan.FromHours(6), default);
        Assert.Equal(2, client.Calls);
        Assert.Equal(name, images.Version(url));
    }

    [Fact]
    public async Task InstagramIndexesOldFilesAndReusesNewDownloadsByHash()
    {
        var config = Config();
        using var client = new Photos();
        var directory = root.CreateSubdirectory("images");
        var key = new string('A', 64);
        foreach (var ext in new[] { ".jpg", ".png", ".svg", ".jpg.tmp" })
            File.WriteAllBytes(Path.Combine(directory.FullName, key + ext), [1]);
        using var feed = new InstagramPublicFeed(new ProfileCache(config, NullLogger<ProfileCache>.Instance),
            client, config, new InstagramRateLimit(), NullLogger<InstagramPublicFeed>.Instance);
        Assert.Equal("image/jpeg", feed.Find(key)!.Value.Type);
        Assert.Equal("image/png", feed.Find(key + ".png")!.Value.Type);
        Assert.Null(feed.Find(key + ".svg"));
        Assert.Null(feed.Find(key + ".jpg.tmp"));
        Assert.Null(feed.Find("../" + key + ".jpg"));
        File.Delete(feed.Find(key)!.Value.Path);
        Assert.Equal(key + ".png", feed.CachedImage(key));
        File.Delete(feed.Find(key)!.Value.Path);
        Assert.Null(feed.CachedImage(key));
        using var http = client.CreateClient("InstagramPublic");
        var url = new Uri("https://a.fbcdn.net/preview.webp");
        for (var i = 0; i < 2; i++)
            Assert.Equal(key + ".webp", await feed.StoreImageAsync(http, url, key, default));
        Assert.Equal("image/webp", feed.Find(key)!.Value.Type);
        Assert.Equal(1, client.Calls);
    }

    [Fact]
    public void CaptionsPreserveEmojiLineBreaksAndVideoPositions()
    {
        var text = new string('a', 179) + "🌸";
        var post = new InstagramPost("1", "abc", 3, "Author", "group", DateTimeOffset.UnixEpoch,
            "  Title  \r\n   " + text + "more", [new("photo.jpg", false), new("poster.jpg", true)]);
        var item = post.ToFeed();
        Assert.Equal("Title", item.Title);
        Assert.Equal(text, item.Excerpt);
        Assert.Equal(new string?[] { null, "abc/1" }, item.VideoUrls);
        Assert.Equal(new[] { "photo.jpg", "poster.jpg" }, item.PhotoUrls);
    }
}
