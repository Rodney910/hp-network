using System.Net;
using System.Security.Cryptography;
using HpNetwork.Api.Services;
using Microsoft.Extensions.Caching.Memory;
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
    public async Task InstagramSharesTemporaryMediaWithoutWritingFiles()
    {
        var config = Config();
        using var cache = new InstagramMediaCache(config, new InstagramRateLimit(), NullLogger<InstagramMediaCache>.Instance);
        var calls = 0;
        Task<InstagramFile?> Read() => cache.GetAsync("preview:abc~1", default, async () =>
        {
            Interlocked.Increment(ref calls);
            await Task.Yield();
            return new InstagramFile([1, 2, 3], "image/webp", ".webp");
        });
        var results = await Task.WhenAll(Read(), Read());
        Assert.Same(results[0], results[1]);
        Assert.Same(results[0], await Read());
        Assert.Equal(1, calls);
        Assert.Empty(root.EnumerateFileSystemInfos());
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
