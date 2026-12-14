using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HpNetwork.Api.Controllers;
using HpNetwork.Api.Dtos;
using HpNetwork.Api.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace HpNetwork.Api.Tests;

public sealed class InstagramEndpointTests : IAsyncLifetime
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("haronavi-ig-api-");
    private readonly Origin origin = new();
    private readonly Listing listing = new();
    private WebApplication app = null!;
    private HttpClient client = null!;

    private sealed class Listing : IInstaloader
    {
        internal int Pages;
        internal readonly TaskCompletionSource Expanding = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<JsonElement?>? HoldExpansion;
        public Task<JsonElement?> QueryAsync(string operation, string target, CancellationToken ct)
        {
            if (operation != "list") return Task.FromResult<JsonElement?>(null);
            Pages++;
            if (HoldExpansion != null)
            {
                Expanding.TrySetResult();
                return HoldExpansion.Task.WaitAsync(ct);
            }
            int start = target == "group" ? 0 : int.Parse(target.Split(':')[1]);
            var data = Enumerable.Range(0, 13).Skip(start).Take(12).Select(i => new
            {
                id = (((1735689600L - i * 60) * 1000 - 1314220021721L) << 23).ToString(),
                owner = "group", shortcode = "page" + i, caption = "item", mediaType = 1
            });
            return Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(data));
        }
    }

    private sealed class Origin : HttpMessageHandler
    {
        internal int Profiles, Details, Files;
        internal bool Pause, UseListing;
        internal readonly TaskCompletionSource Blocked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool LiveWindow;
        internal int[] Hours = [1, 30, 80];
        internal readonly List<string> Order = [];

        private async Task<HttpResponseMessage> WindowAsync(string path, CancellationToken ct)
        {
            lock (Order) Order.Add(path);
            if (path == "/slow/embed/")
            {
                Blocked.TrySetResult();
                await Release.Task.WaitAsync(ct);
                return new(HttpStatusCode.OK) { Content = new StringContent("{\"graphql_media\":[]}") };
            }
            var now = DateTimeOffset.UtcNow;
            var rows = Hours.Select(hours => new
            {
                shortcode_media = new
                {
                    id = hours.ToString(), shortcode = "hours" + hours,
                    taken_at_timestamp = now.AddHours(-hours).ToUnixTimeSeconds(),
                    display_url = "https://a.fbcdn.net/preview"
                }
            });
            return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new { graphql_media = rows })) };
        }
        private const string Post = """
            {"id":"77","shortcode":"sample","taken_at_timestamp":1735689600,
             "owner":{"username":"group"},"coauthors":[],"caption":"日本語 🌸",
             "edge_media_to_caption":{"edges":[{"node":{"text":"日本語 🌸"}}]},
             "edge_sidecar_to_children":{"edges":[
              {"node":{"id":"11","display_url":"https://a.fbcdn.net/preview",
               "display_resources":[{"src":"https://a.fbcdn.net/full","config_width":1920,"config_height":1080}]}},
              {"node":{"id":"12","is_video":true,"display_url":"https://a.fbcdn.net/poster",
               "video_url":"https://a.fbcdn.net/movie"}}]}}
            """;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.RequestUri.Host == "rssblog.ameba.jp")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            if (LiveWindow && path.EndsWith("/embed/")) return WindowAsync(path, ct);
            if (Pause) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests));
            HttpContent body;
            if (path == "/group/embed/")
            {
                Interlocked.Increment(ref Profiles);
                if (UseListing) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
                body = new StringContent("{\"graphql_media\":[{\"shortcode_media\":" + Post + "}]}");
            }
            else if (path.StartsWith("/p/page", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref Details);
                var code = path.Split('/')[2];
                body = new StringContent(JsonSerializer.Serialize(new { shortcode_media = new
                {
                    shortcode = code, id = code, display_url = "https://a.fbcdn.net/preview",
                    taken_at_timestamp = 1735689600 - 60 * int.Parse(code[4..])
                }}));
            }
            else if (path == "/p/sample/embed/")
            {
                Interlocked.Increment(ref Details);
                body = new StringContent("{\"shortcode_media\":" + Post + "}");
            }
            else
            {
                Interlocked.Increment(ref Files);
                body = new ByteArrayContent(path switch
                {
                    "/preview" => [1], "/full" => [2], "/movie" => "0000ftyp12345678"u8.ToArray(),
                    _ => throw new InvalidOperationException("Unexpected request " + path)
                });
                body.Headers.ContentType = new(path == "/movie" ? "video/mp4" : "image/jpeg");
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = body });
        }
    }

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = root.FullName, Args = ["--FORWARDEDHEADERS_ENABLED=true"]
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration["Profiles:Directory"] = root.FullName;
        builder.Configuration["BlogFeed:File"] = Path.Combine(root.FullName, "ameblo.json");
        builder.Configuration["Cors:AllowedOrigins:0"] = "https://haronavi-example.netlify.app/";
        builder.Configuration["Instagram:PublicDirectory"] = root.FullName;
        builder.Configuration["Instagram:CacheMinutes"] = "3";
        builder.Configuration["Instagram:Instaloader:Enabled"] = "false";
        var services = builder.Services;
        services.AddControllers().AddApplicationPart(typeof(FeedController).Assembly);
        services.AddMemoryCache();
        services.AddFrontendCors(builder.Configuration, development: false);
        services.AddSingleton<ProfileCache>();
        services.AddSingleton<BlogFeedService>();
        services.AddSingleton<FeedIndex>();
        services.AddSingleton<AmebloGalleryService>();
        services.AddInstagram();
        services.AddSingleton<IInstaloader>(listing);
        services.AddHttpClient("InstagramPublic").ConfigurePrimaryHttpMessageHandler(() => origin);
        services.AddHttpClient("Ameblo").ConfigurePrimaryHttpMessageHandler(() => origin);
        app = builder.Build();
        app.UseRouting();
        app.UseCors();
        app.MapControllers();
        var catalog = app.Services.GetRequiredService<ProfileCache>();
        await catalog.GetAsync<GroupProfileDto>("group:morningmusume", TimeSpan.Zero, false, _ => Task.FromResult(
            new GroupProfileDto(3, "morningmusume", "Morning", "", "", [],
                [new("Instagram", "https://www.instagram.com/group/")], "")), default);
        await app.StartAsync();
        client = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new(app.Urls.Single()) };
    }

    public async Task DisposeAsync()
    {
        client.Dispose();
        await app.DisposeAsync();
        root.Delete(true);
    }

    [Fact]
    public async Task MixedPageDoesNotWaitForOlderInstagramPostsOnceTwelveRowsAreCovered()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var ct = timeout.Token;
        app.Configuration["Instagram:Instaloader:Enabled"] = "true";
        origin.LiveWindow = true;
        origin.Hours = [1, 4, 8, 30];
        listing.HoldExpansion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var blogs = app.Services.GetRequiredService<BlogFeedService>();
        var entries = Enumerable.Range(2, 12).Select(i => new BlogPost(
            $"https://ameblo.jp/mm-12ki/entry-{i}.html", "Blog", "Morning",
            DateTimeOffset.UtcNow.AddHours(-i), "", null, 3, PhotoUrls: [])).ToArray();
        await FeedStorage.SaveAsync(app.Configuration["BlogFeed:File"]!, entries, ct);
        var recent = app.Services.GetRequiredService<InstagramRecentFeed>();
        await blogs.StartAsync(ct);
        await recent.StartAsync(ct);
        try
        {
            await listing.Expanding.Task.WaitAsync(ct);
            while (!blogs.Ready) await Task.Delay(10, ct);
            var page = await client.GetFromJsonAsync<JsonElement>("/api/feed", ct);
            Assert.False(page.GetProperty("instagramRefreshing").GetBoolean());
            var items = page.GetProperty("items").EnumerateArray().ToArray();
            Assert.Equal(12, items.Length);
            Assert.Equal(3, items.Count(i => i.GetProperty("source").GetString() == "Instagram"));
            Assert.Equal(items[^1].GetProperty("url").GetString(), page.GetProperty("next").GetString());
            Assert.False(listing.HoldExpansion.Task.IsCompleted);
        }
        finally
        {
            listing.HoldExpansion.TrySetResult(JsonSerializer.SerializeToElement(Array.Empty<object>()));
            await recent.StopAsync(default);
            await blogs.StopAsync(default);
        }
    }

    [Fact]
    public async Task MixedFeedWaitsForInstagramWhileSingleSourcesRemainIndependent()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var ct = timeout.Token;
        app.Configuration["Instagram:ParallelAccounts"] = "1";
        var profiles = app.Services.GetRequiredService<ProfileCache>();
        foreach (var (id, slug, name) in new[] { (29, "angerme", "slow"), (36, "juicejuice", "later"), (477, "tsubakifactory", "priority") })
            await profiles.GetAsync<GroupProfileDto>("group:" + slug, TimeSpan.Zero, false, _ => Task.FromResult(
                new GroupProfileDto(id, slug, name, "", "", [], [new("Instagram", $"https://www.instagram.com/{name}/")], "")), ct);
        origin.LiveWindow = true;
        var blogs = app.Services.GetRequiredService<BlogFeedService>();
        BlogPost Blog(int hours) => new($"https://ameblo.jp/mm-12ki/entry-{hours}.html", "Blog", "Morning",
            DateTimeOffset.UtcNow.AddHours(-hours), "", null, 3, PhotoUrls: []);
        await FeedStorage.SaveAsync<BlogPost>(app.Configuration["BlogFeed:File"]!, [Blog(2), Blog(100)], ct);
        await blogs.StartAsync(ct);
        var recent = app.Services.GetRequiredService<InstagramRecentFeed>();
        await recent.StartAsync(ct);
        try
        {
            await origin.Blocked.Task.WaitAsync(ct);
            while (!blogs.Ready) await Task.Delay(10, ct);
            var first = await client.GetFromJsonAsync<JsonElement>("/api/feed", ct);
            Assert.True(first.GetProperty("instagramRefreshing").GetBoolean());
            Assert.True(first.GetProperty("syncing").GetBoolean());
            Assert.Empty(first.GetProperty("items").EnumerateArray());
            Assert.Equal(JsonValueKind.Null, first.GetProperty("next").ValueKind);
            var ig = await client.GetFromJsonAsync<JsonElement>("/api/feed?source=Instagram", ct);
            Assert.EndsWith("/hours1/", Assert.Single(ig.GetProperty("items").EnumerateArray()).GetProperty("url").GetString());
            var ameblo = await client.GetFromJsonAsync<JsonElement>("/api/feed?source=Ameblo", ct);
            Assert.Equal(2, ameblo.GetProperty("items").GetArrayLength());
            Assert.False(ameblo.GetProperty("instagramRefreshing").GetBoolean());
            var filtered = await client.GetFromJsonAsync<JsonElement>("/api/feed?source=Instagram&groupId=477", ct);
            Assert.True(filtered.GetProperty("syncing").GetBoolean());
            Assert.Empty(filtered.GetProperty("items").EnumerateArray());
            origin.Release.TrySetResult();
            while (recent.Read(null, null).Pending) await Task.Delay(10, ct);
            var page = await client.GetFromJsonAsync<JsonElement>("/api/feed?source=Instagram", ct);
            var urls = page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("url").GetString()).ToArray();
            Assert.Equal(2, urls.Length);
            Assert.EndsWith("/hours1/", urls[0]);
            Assert.EndsWith("/hours30/", urls[1]);
            Assert.Equal(urls[1], page.GetProperty("next").GetString());
            var combined = await client.GetFromJsonAsync<JsonElement>("/api/feed", ct);
            Assert.Equal(JsonValueKind.Null, combined.GetProperty("next").ValueKind);
            var all = combined.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("url").GetString()).ToArray();
            Assert.Equal(5, all.Length);
            Assert.Equal(urls[0], all[0]);
            Assert.EndsWith("entry-2.html", all[1]);
            Assert.Equal(urls[1], all[2]);
            Assert.EndsWith("/hours80/", all[3]);
            Assert.EndsWith("entry-100.html", all[4]);
            Assert.Equal(["/group/embed/", "/slow/embed/", "/priority/embed/", "/later/embed/"], origin.Order);
            Assert.Equal(0, origin.Files);
        }
        finally
        {
            origin.Release.TrySetResult();
            await recent.StopAsync(default);
            await blogs.StopAsync(default);
        }
    }

    [Fact]
    public async Task ProxyPreservesHttpsAndOnlyTheConfiguredFrontendReceivesCorsHeaders()
    {
        const string site = "https://haronavi-example.netlify.app";
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/feed?source=Instagram");
        request.Headers.Host = "example.azurewebsites.net";
        request.Headers.Add("Origin", site);
        request.Headers.Add("X-Forwarded-Proto", "https");
        using var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        Assert.Equal(site, response.Headers.GetValues("Access-Control-Allow-Origin").Single());
        var feed = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.StartsWith("https://example.azurewebsites.net/api/feed/", feed.GetProperty("items")[0].GetProperty("image").GetString());
        using var other = new HttpRequestMessage(HttpMethod.Get, "/api/health");
        other.Headers.Add("Origin", "https://another-site.netlify.app");
        using var blocked = await client.SendAsync(other);
        blocked.EnsureSuccessStatusCode();
        Assert.False(blocked.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task VideoPreflightAllowsRangeRequests()
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/feed/instagram/videos/sample/1");
        request.Headers.Add("Origin", "https://haronavi-example.netlify.app");
        request.Headers.Add("Access-Control-Request-Method", "GET");
        request.Headers.Add("Access-Control-Request-Headers", "range");
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Contains("range", response.Headers.GetValues("Access-Control-Allow-Headers"));
        Assert.Equal(0, origin.Profiles);
    }

    [Fact]
    public async Task FeedGalleryViewerAndRangeRequestsShareOnePostWithoutArchivingIt()
    {
        await client.GetStringAsync("/api/feed?source=Ameblo");
        Assert.Equal(0, origin.Profiles);
        var feed = await client.GetFromJsonAsync<JsonElement>("/api/feed?source=Instagram&groupId=3&author=Morning");
        var item = Assert.Single(feed.GetProperty("items").EnumerateArray());
        Assert.Equal("Morning", item.GetProperty("author").GetString());
        var gallery = await client.GetFromJsonAsync<JsonElement>("/api/feed/gallery/instagram?groupId=3&month=2025-01");
        var photo = Assert.Single(gallery.GetProperty("items").EnumerateArray());
        var detail = await client.GetFromJsonAsync<JsonElement>("/api/feed/posts/instagram/sample");
        Assert.Equal("日本語 🌸", detail.GetProperty("caption").GetString());
        var media = detail.GetProperty("photos");
        var preview = media[0].GetProperty("previewUrl").GetString();
        Assert.Equal(item.GetProperty("image").GetString(), preview);
        Assert.Equal(photo.GetProperty("thumbnailUrl").GetString(), preview);
        Assert.Equal(1, origin.Profiles);
        Assert.Equal(0, origin.Files);
        Assert.Equal(new byte[] { 1 }, await client.GetByteArrayAsync(preview));
        Assert.Equal(new byte[] { 2 }, await client.GetByteArrayAsync(media[0].GetProperty("originalUrl").GetString()));
        var url = Uri.EscapeDataString(item.GetProperty("url").GetString()!);
        Assert.Equal(new byte[] { 2 }, await client.GetByteArrayAsync("/api/feed/photo?index=0&postUrl=" + url));
        var video = media[1].GetProperty("videoUrl").GetString();
        Assert.Equal(item.GetProperty("videoUrls")[1].GetString(), video);
        for (var i = 0; i < 2; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, video);
            request.Headers.Range = new(4, 7);
            using var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.PartialContent, response.StatusCode);
            Assert.Equal(TimeSpan.FromMinutes(3), response.Headers.CacheControl?.MaxAge);
            Assert.Equal("ftyp", await response.Content.ReadAsStringAsync());
        }
        Assert.Equal(1, origin.Details);
        Assert.Equal(3, origin.Files);
        Assert.Single(root.EnumerateFileSystemInfos()); // ProfileCache only
    }

    [Fact]
    public async Task ViewerResolvesColdLinksAndRejectsMismatchedAssets()
    {
        var detail = await client.GetFromJsonAsync<JsonElement>("/api/feed/posts/instagram/sample");
        Assert.Equal("group", detail.GetProperty("ownerUsername").GetString());
        using var response = await client.GetAsync("/api/feed/instagram/photos/sample/0/sample~12");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, origin.Files);
        Assert.Equal(0, origin.Profiles);
    }

    [Fact]
    public async Task WarmPagesRemainNavigableDuringAnUpstreamPause()
    {
        origin.UseListing = true;
        app.Configuration["Instagram:Instaloader:Enabled"] = "true";
        const string url = "/api/feed?source=Instagram&groupId=3";
        var first = await client.GetFromJsonAsync<JsonElement>(url);
        Assert.Equal(12, first.GetProperty("items").GetArrayLength());
        Assert.Equal(2, listing.Pages);
        var cursor = first.GetProperty("next").GetString()!;
        app.Services.GetRequiredService<InstagramRateLimit>().Pause(DateTimeOffset.UtcNow.AddMinutes(1));
        var second = await client.GetFromJsonAsync<JsonElement>(url + "&after=" + Uri.EscapeDataString(cursor));
        var last = Assert.Single(second.GetProperty("items").EnumerateArray());
        Assert.Equal("https://www.instagram.com/p/page12/", last.GetProperty("url").GetString());
        Assert.Equal(JsonValueKind.Null, second.GetProperty("next").ValueKind);
        Assert.Equal(2, listing.Pages);
        Assert.Equal(13, origin.Details);
        Assert.Equal(0, origin.Files);
    }

    [Fact]
    public async Task RateLimitedTimelineReportsUnavailabilityInsteadOfAnEmptyGallery()
    {
        origin.Pause = true;
        var page = await client.GetFromJsonAsync<JsonElement>("/api/feed?source=Instagram&groupId=3");
        Assert.True(page.GetProperty("unavailable").GetBoolean());
        using var gallery = await client.GetAsync("/api/feed/gallery/instagram?groupId=3&month=2025-01");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, gallery.StatusCode);
    }
}
