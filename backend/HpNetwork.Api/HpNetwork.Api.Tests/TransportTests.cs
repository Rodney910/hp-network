using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Text;
using HpNetwork.Api.Scraping.Clients;
using HpNetwork.Api.Scraping.Scrapers;
using HpNetwork.Api.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using Xunit.Abstractions;

namespace HpNetwork.Api.Tests;

public sealed class TransportTests(ITestOutputHelper output)
{
    private static readonly string Body = "{\"title\":\"" + string.Concat(Enumerable.Repeat("HaroNavi 日本語 🌸 ", 200)) + "\"}";

    private static WebApplication CreateApp(bool compression = true)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration["Transport:ResponseCompression"] = compression.ToString();
        builder.Services.AddMemoryCache();
        builder.Services.AddApiTransport();
        var app = builder.Build();
        app.UseRouting();
        app.UseApiTransport();
        app.MapGet("/api/list", () => Results.Text(Body, "application/json"));
        app.MapGet("/api/text", () => Results.Text(Body, "text/plain"));
        app.MapGet("/api/photo", () => Results.Bytes(Encoding.UTF8.GetBytes(Body), "image/jpeg"));
        app.MapGet("/api/video", () => Results.Bytes(Encoding.UTF8.GetBytes(Body), "video/mp4", enableRangeProcessing: true));
        app.MapGet("/outside", () => Results.Text(Body, "text/plain"));
        return app;
    }

    [Theory]
    [InlineData("br", "/api/list")]
    [InlineData("gzip", "/api/list")]
    [InlineData("gzip", "/api/text")]
    public async Task CompressesOnlyNegotiatedTextWithoutChangingContent(string encoding, string path)
    {
        await using var app = CreateApp();
        await app.StartAsync();
        using var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new(app.Urls.Single()) };
        client.DefaultRequestHeaders.AcceptEncoding.ParseAdd(encoding);
        using var response = await client.GetAsync(path);
        Assert.Equal(encoding, Assert.Single(response.Content.Headers.ContentEncoding));
        Assert.Contains("Accept-Encoding", response.Headers.Vary);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        output.WriteLine($"{encoding} {path} {Encoding.UTF8.GetByteCount(Body)} -> {bytes.Length} bytes");
        Assert.True(bytes.Length < Encoding.UTF8.GetByteCount(Body));
        using var stream = new MemoryStream(bytes);
        using Stream decoder = encoding == "br" ? new BrotliStream(stream, CompressionMode.Decompress)
            : new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(decoder);
        Assert.Equal(Body, await reader.ReadToEndAsync());
    }

    [Theory]
    [InlineData("/api/photo", true, true)]
    [InlineData("/outside", true, true)]
    [InlineData("/api/list", false, true)]
    [InlineData("/api/list", true, false)]
    public async Task PreservesUncompressedResponses(string path, bool compression, bool accepts)
    {
        await using var app = CreateApp(compression);
        await app.StartAsync();
        using var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new(app.Urls.Single()) };
        if (accepts) client.DefaultRequestHeaders.AcceptEncoding.ParseAdd("gzip, br");
        using var response = await client.GetAsync(path);
        Assert.Empty(response.Content.Headers.ContentEncoding);
        Assert.Equal(Body, await response.Content.ReadAsStringAsync());
        client.DefaultRequestHeaders.Range = new(0, 99);
        using var video = await client.GetAsync("/api/video");
        Assert.Equal(HttpStatusCode.PartialContent, video.StatusCode);
        Assert.Empty(video.Content.Headers.ContentEncoding);
        Assert.Equal(100, (await video.Content.ReadAsByteArrayAsync()).Length);
    }

    [Fact]
    public async Task OfficialClientsShareAConnectionAndDecodeCompressedDocuments()
    {
        await using var app = CreateApp();
        var calls = new ConcurrentQueue<string>();
        app.MapGet("/api/json/version.json", (HttpContext ctx) =>
        {
            Assert.Contains("gzip", ctx.Request.Headers.AcceptEncoding.ToString());
            calls.Enqueue(ctx.Connection.Id);
            return Results.Json(new { version = "v1" });
        });
        app.MapGet("/api/news/123/", (HttpContext ctx) =>
        {
            Assert.Contains("br", ctx.Request.Headers.AcceptEncoding.ToString());
            calls.Enqueue(ctx.Connection.Id);
            return Results.Text("""
                <header class="NewsHeader"><b class="StatusLabel--category">NEWS</b>
                <h1 class="NewsHeader__title">日本語</h1></header><main class="articleContent--minHeight">Body</main>
                """, "text/html");
        });
        await app.StartAsync();
        var services = new ServiceCollection();
        services.AddMemoryCache();
        services.AddApiTransport();
        var baseUri = new Uri(app.Urls.Single());
        services.AddHttpClient("HelloProject", http => http.BaseAddress = baseUri)
            .AddHttpMessageHandler(() => new PrefixHandler());
        await using var provider = services.BuildServiceProvider();
        var official = provider.GetRequiredService<HelloProjectClient>();
        var news = provider.GetRequiredService<NewsScraper>();
        Assert.Equal("v1", (await official.GetManifestAsync()).Version);
        Assert.Equal("日本語", (await news.ScrapeNewsDetailAsync("123", default))!.Title);
        Assert.Equal(2, calls.Count);
        Assert.Single(calls.Distinct());
        provider.GetRequiredService<EventsScraper>();
        provider.GetRequiredService<ReleaseScraper>();
        provider.GetRequiredService<GroupProfileScraper>();
        provider.GetRequiredService<FilterOptionsService>();
        using var ameblo = provider.GetRequiredService<IHttpClientFactory>().CreateClient("Ameblo");
        Assert.Equal(TimeSpan.FromSeconds(15), ameblo.Timeout);
        Assert.Equal(Body, await ameblo.GetStringAsync(new Uri(baseUri, "/api/text")));
    }

    private sealed class PrefixHandler : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal("127.0.0.1", request.RequestUri!.Host);
            request.RequestUri = new Uri(request.RequestUri, "/api" + request.RequestUri.AbsolutePath);
            return base.SendAsync(request, ct);
        }
    }
}
