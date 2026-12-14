using System.Net;
using HpNetwork.Api.Scraping.Clients;
using HpNetwork.Api.Scraping.Scrapers;
using HpNetwork.Api.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HpNetwork.Api.Tests;

public sealed class ExtractorTests
{
    private sealed class Upstream(Func<HttpRequestMessage, int, HttpResponseMessage> send)
        : HttpMessageHandler, IHttpClientFactory
    {
        private int calls;
        internal int Calls => calls;
        public HttpClient CreateClient(string name = "") =>
            new(this, false) { BaseAddress = new Uri("https://helloproject.com/") };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var number = Interlocked.Increment(ref calls);
            await Task.Yield();
            return send(request, number);
        }
    }

    private static HttpResponseMessage Ok(string value) => new(HttpStatusCode.OK) { Content = new StringContent(value) };

    [Fact]
    public async Task BackgroundRefreshRestoresCacheFlushesOnStopAndLeavesUnchangedArchiveAlone()
    {
        var directory = Directory.CreateTempSubdirectory("haronavi-snapshot-");
        var file = Path.Combine(directory.FullName, "ameblo.json");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["BlogFeed:File"] = file, ["Profiles:Directory"] = directory.FullName,
            ["Instagram:PublicDirectory"] = directory.FullName, ["Instagram:File"] = Path.Combine(directory.FullName, "ig.json")
        }).Build();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var handler = new Upstream((request, _) =>
        {
            var url = request.RequestUri!;
            if (url.Host == "ameblo.jp") return Ok("<div id='entryBody'>Body</div>");
            var blog = url.Segments[1].TrimEnd('/');
            return Ok($"""
                <rss><channel><item><link>https://ameblo.jp/{blog}/entry-1.html</link>
                <pubDate>Tue, 01 Dec 2026 00:00:00 GMT</pubDate><title>Title</title></item></channel></rss>
                """);
        });
        var instagram = new InstagramPublicFeed(new ProfileCache(config, NullLogger<ProfileCache>.Instance),
            handler, config, new InstagramRateLimit(), NullLogger<InstagramPublicFeed>.Instance,
            new StubLoader().Extractor(cache), cache);
        using var legacy = new InstagramFeedService(handler, config, NullLogger<InstagramFeedService>.Instance);
        async Task Refresh()
        {
            using var feed = new BlogFeedService(handler, config, cache, NullLogger<BlogFeedService>.Instance);
            var index = new FeedIndex(feed, instagram, legacy);
            var before = index.Current;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await feed.StartAsync(default);
            try
            {
                while (!feed.Ready || feed.Syncing || feed.Posts.Count == 0)
                    await Task.Delay(10, timeout.Token);
                Assert.NotSame(before, index.Current);
                Assert.Same(index.Current, index.Current);
                Assert.Equal(BlogFeedService.Sources.Count, feed.Posts.Count);
                Assert.All(feed.Posts, p =>
                {
                    Assert.NotNull(p.PhotoUrls);
                    Assert.Same(p, feed.Find(p.Url));
                });
            }
            finally { await feed.StopAsync(timeout.Token); }
        }
        try
        {
            await Refresh();
            Assert.True(File.Exists(file));
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-1));
            var timestamp = File.GetLastWriteTimeUtc(file);
            await Refresh();
            Assert.Equal(timestamp, File.GetLastWriteTimeUtc(file));
            Assert.Equal(3 * BlogFeedService.Sources.Count, handler.Calls);
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public async Task GroupAndRosterShareExactlyOneDocumentPerScope()
    {
        using var handler = new Upstream((_, _) => Ok("""
            <div data-modal="groupHeader"><h2>Group</h2><div class="modalProp--groupProfile__content"><p>Bio</p></div></div>
            <h1 class="GroupHeader__logo"><img src="/logo.jpg"></h1>
            <div data-id="groupImages"><div class="swiper-slide"><img src="/photo.jpg"></div></div>
            <div id="Member"><a class="MemberPanel__link" href="/group/member/">
              <span class="MemberPanel__nameJa">名前</span><span class="MemberPanel__nameEn">Name</span>
            </a></div>
            """));
        using var client = handler.CreateClient();
        var scraper = new GroupProfileScraper(client);
        Assert.Equal("Group", (await scraper.ReadAsync(1, "group", default)).Name);
        Assert.Equal("member", Assert.Single((await scraper.ReadMembersAsync(1, "group", default)).Members).Slug);
        Assert.Equal(1, handler.Calls);
        await new GroupProfileScraper(client).ReadMembersAsync(1, "group", default);
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task InstagramSharesDetailAndPreservesPositionsResolutionAndRestrictions()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var handler = new Upstream((_, _) => Ok("""
            {"shortcode_media":{"shortcode":"abc","edge_sidecar_to_children":{"edges":[
              {"node":{"id":"1","is_video":false,"display_url":"https://a.fbcdn.net/small.jpg",
                "display_resources":[{"src":"https://a.fbcdn.net/large.jpg","config_width":4096,"config_height":2730}]}},
              {"node":{"id":"2","is_video":true,"video_url":"https://a.fbcdn.net/video.mp4"}},
              {"node":{"id":"3","is_video":true,"copyright_blocked":true,"video_url":"https://a.fbcdn.net/blocked.mp4"}}
            ]}}}
            """));
        using var client = handler.CreateClient();
        var extractor = new StubLoader().Extractor(cache);
        var details = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => extractor.DetailAsync(client, "abc", null, default)));
        Assert.Equal(1, handler.Calls);
        Assert.All(details, d => Assert.Same(details[0], d));
        var detail = details[0];
        Assert.Equal("/large.jpg", detail.Photos[0]!.Largest!.AbsolutePath);
        Assert.Null(detail.Photos[1]);
        Assert.Null(detail.Videos[0]);
        Assert.Equal("/video.mp4", detail.Videos[1]!.AbsolutePath);
        Assert.Null(detail.Videos[2]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EscapedInstagramPayloadPreservesUnicodeAndSkipsInvalidEntries(bool useQuotedKeys)
    {
        var json = System.Text.Json.JsonSerializer.Serialize("""
            {"graphql_media":[{"shortcode_media":{"id":"11","shortcode":"abc","is_video":false,
              "taken_at_timestamp":123,"display_url":"https://a.fbcdn.net/test.jpg",
              "edge_media_to_caption":{"edges":[{"node":{"text":"名前 🌸"}}]}}},{}]}
            """);
        if (useQuotedKeys) json = json.Replace("\\u0022", "\\\"");
        using var handler = new Upstream((_, _) => Ok("<script>data=" + json + ";</script>"));
        using var client = handler.CreateClient();
        var (posts, skipped) = await InstagramScraper.ReadAsync(client, "test", default);
        Assert.Equal("名前 🌸", Assert.Single(posts).Caption);
        Assert.Equal(1, skipped);
    }

    [Fact]
    public async Task HybridListingUsesProfileTimestampAndSkipsUnchangedPosts()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var loader = new StubLoader("""
            [{"id":"11","shortcode":"abc","owner":"original","caption":"全文 🌸","mediaType":1,"coauthors":["group"]}]
            """);
        using var handler = new Upstream((_, _) => Ok("""
            {"graphql_media":[{"shortcode_media":{"id":"11","shortcode":"abc","taken_at_timestamp":123,
              "display_url":"https://a.fbcdn.net/photo.jpg"}}]}
            """));
        using var client = handler.CreateClient();
        var extractor = loader.Extractor(cache);
        var history = new Dictionary<string, InstagramPost>();
        var page = await extractor.ReadAsync(client, "group", history, default);
        var item = Assert.Single(page.Items);
        Assert.Equal("original", item.Owner);
        Assert.Equal("全文 🌸", item.Caption);
        Assert.Equal(123L, item.Published.ToUnixTimeSeconds());
        history[item.Shortcode] = new(item.Id, item.Shortcode, 1, "Group", "group", item.Published,
            item.Caption, [new("preview", false)]) { OwnerUsername = item.Owner, Coauthors = item.Coauthors };
        Assert.Empty((await extractor.ReadAsync(client, "group", history, default)).Items);
        Assert.Equal(1, handler.Calls);
        Assert.Equal(0, loader.Details);
    }

    [Fact]
    public async Task PhotoHtmlSuppliesPreviewAndOriginalWithoutAnotherRequest()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var loader = new StubLoader("""
            [{"id":"4050346342157432116","shortcode":"abc","owner":"group","caption":"写真","mediaType":1}]
            """);
        using var handler = new Upstream((_, call) => call == 1 ? Ok("""{"graphql_media":[]}""") : Ok("""
            <a class="EmbeddedMedia" href="https://www.instagram.com/p/abc/?utm_source=ig_embed">
              <img class="EmbeddedMediaImage" src="https://a.fbcdn.net/sample.jpg"
                srcset="https://a.fbcdn.net/high.jpg?a=1&amp;b=2 2048w,https://host.invalid/bad 4096w,https://a.fbcdn.net/preview.jpg 640w" />
            </a>
            """));
        using var client = handler.CreateClient();
        var extractor = loader.Extractor(cache);
        var page = await extractor.ReadAsync(client, "group", new Dictionary<string, InstagramPost>(), default);
        var item = Assert.Single(page.Items);
        Assert.Equal("https://a.fbcdn.net/preview.jpg", Assert.Single(item.Media).Url);
        Assert.Equal(1797058931604L, item.Published.ToUnixTimeMilliseconds());
        var detail = await extractor.DetailAsync(client, "abc", item.Id, default);
        Assert.Equal("https://a.fbcdn.net/high.jpg?a=1&b=2", Assert.Single(detail.Photos)!.Largest!.AbsoluteUri);
        Assert.Equal(2, handler.Calls);
        Assert.Equal(0, loader.Details);
    }

    [Theory]
    [InlineData("<html>Unavailable</html>")]
    [InlineData("""{"shortcode_media":{"id":"11","shortcode":"abc","is_video":true,"display_url":"https://a.fbcdn.net/poster"}}""")]
    public async Task MissingEmbedOrVideoUsesOneSharedFallback(string embed)
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var loader = new StubLoader(detail: """
            {"id":"11","shortcode":"abc","is_video":true,"display_url":"https://a.fbcdn.net/poster",
             "video_url":"https://a.cdninstagram.com/video.mp4","taken_at_timestamp":987}
            """);
        using var handler = new Upstream((_, _) => Ok(embed));
        using var client = handler.CreateClient();
        var extractor = loader.Extractor(cache);
        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            extractor.DetailAsync(client, "abc", null, default)));
        Assert.Equal("/video.mp4", results[0].Videos[0]!.AbsolutePath);
        Assert.Equal(987L, results[0].Published!.Value.ToUnixTimeSeconds());
        Assert.Equal(1, handler.Calls);
        Assert.Equal(1, loader.Details);
    }

    [Fact]
    public async Task CarouselCoverDoesNotReplaceMixedMediaAndFallbackHonorsOriginalPositions()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var loader = new StubLoader("""
            [{"id":"123","shortcode":"abc","owner":"artist","caption":"collab","mediaType":8}]
            """, """
            {"id":"123","shortcode":"abc","taken_at_timestamp":555,"edge_sidecar_to_children":{"edges":[
              {"node":{"id":"1","display_url":"https://a.fbcdn.net/photo"}},
              {"node":{"id":"2","is_video":true,"display_url":"https://a.fbcdn.net/poster",
                  "video_url":"https://a.fbcdn.net/movie.mp4"}}]}}
            """);
        using var handler = new Upstream((_, n) => n == 1 ? Ok("""{"graphql_media":[]}""") : Ok("""
            <a class="EmbeddedMedia" href="https://www.instagram.com/p/abc/">
              <img class="EmbeddedMediaImage" src="https://a.fbcdn.net/cover.jpg" />
            </a>
            """));
        using var client = handler.CreateClient();
        var extractor = loader.Extractor(cache);
        var page = await extractor.ReadAsync(client, "group", new Dictionary<string, InstagramPost>(), default);
        var post = Assert.Single(page.Items);
        Assert.Equal("artist", post.Owner);
        Assert.Equal(555L, post.Published.ToUnixTimeSeconds());
        Assert.Equal(new[] { false, true }, post.Media.Select(m => m.Video));
        var detail = await extractor.DetailAsync(client, "abc", null, default);
        Assert.Null(detail.Videos[0]);
        Assert.Equal("/movie.mp4", detail.Videos[1]!.AbsolutePath);
        Assert.Equal(1, loader.Details);
    }

    [Fact]
    public async Task RestrictedMediaDoesNotTriggerAnotherSource()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var loader = new StubLoader();
        using var handler = new Upstream((_, _) => Ok("""
            {"shortcode_media":{"shortcode":"abc","copyright_blocked":true}}
            """));
        using var client = handler.CreateClient();
        var detail = await loader.Extractor(cache).DetailAsync(client, "abc", null, default);
        Assert.True(detail.Restricted);
        Assert.Empty(detail.Photos);
        Assert.Equal(0, loader.Details);
    }

    [Fact]
    public async Task RateLimitDoesNotTriggerAnotherSource()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var loader = new StubLoader();
        using var handler = new Upstream((_, _) => new(HttpStatusCode.TooManyRequests));
        var limit = new InstagramRateLimit();
        using var client = new HttpClient(new InstagramRateHandler(limit) { InnerHandler = handler });
        var extractor = new InstagramExtractor(loader, cache, limit, NullLogger<InstagramExtractor>.Instance);
        await Assert.ThrowsAsync<HttpRequestException>(() => extractor.DetailAsync(client, "abc", null, default));
        Assert.True(limit.Paused);
        Assert.Equal(0, loader.Details);
    }

    [Fact]
    public async Task MissingPythonKeepsNativeFeedAvailable()
    {
        using var host = new HostBuilder().Build();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Instagram:Instaloader:Python"] = Path.Combine(AppContext.BaseDirectory, "absent-python")
        }).Build();
        var limit = new InstagramRateLimit();
        using var loader = new Instaloader(config, host.Services.GetRequiredService<IHostEnvironment>(),
            limit, NullLogger<Instaloader>.Instance);
        using var handler = new Upstream((_, _) => Ok("""
            {"graphql_media":[{"shortcode_media":{"id":"11","shortcode":"abc","taken_at_timestamp":123,
              "display_url":"https://a.fbcdn.net/test.jpg"}}]}
            """));
        using var client = handler.CreateClient();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var extractor = new InstagramExtractor(loader, cache, limit, NullLogger<InstagramExtractor>.Instance);
        var page = await extractor.ReadAsync(client, "group", new Dictionary<string, InstagramPost>(), default);
        Assert.Equal("abc", Assert.Single(page.Items).Shortcode);
        Assert.False(limit.Paused);
    }

    [Fact]
    public async Task MalformedRssDoesNotReplaceTheLastValidWindow()
    {
        using var handler = new Upstream((_, n) => n switch
        {
            1 => Ok("""
                <rss><channel><item><link>https://ameblo.jp/mm-12ki/entry-12.html</link>
                <pubDate>Tue, 01 Dec 2026 00:00:00 GMT</pubDate><title>Valid</title></item></channel></rss>
                """),
            2 => Ok("<rss/>"),
            _ => new(HttpStatusCode.NotModified)
        });
        using var client = handler.CreateClient();
        var rss = new AmebloRss();
        var previous = await rss.ReadAsync(client, "mm-12ki", 3, default);
        await Assert.ThrowsAsync<InvalidDataException>(() => rss.ReadAsync(client, "mm-12ki", 3, default));
        Assert.Same(previous, await rss.ReadAsync(client, "mm-12ki", 3, default));
    }

    [Fact]
    public async Task ConcurrentNewsRequestsShareExtractionAndCache()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var handler = new Upstream((_, _) => Ok("""
            <header class="NewsHeader"><b class="StatusLabel--category">NEWS</b>
            <h1 class="NewsHeader__title">Hello</h1></header><main class="articleContent--minHeight">Body</main>
            """));
        using var client = handler.CreateClient();
        var service = new NewsService(new HelloProjectClient(client, cache), new NewsScraper(client), cache);
        var details = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => service.GetNewsDetailAsync("123", default)));
        Assert.All(details, d => Assert.Equal("Hello", d?.Title));
        await service.GetNewsDetailAsync("123", default);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task WaitingCallerCanRecoverWhenOwnerDisconnects()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var owner = new CancellationTokenSource();
        var first = cache.ShareAsync("request", owner.Token, async () =>
        {
            await Task.Delay(Timeout.Infinite, owner.Token);
            return 1;
        });
        var second = cache.ShareAsync("request", default, () => Task.FromResult(2));
        owner.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        Assert.Equal(2, await second.WaitAsync(TimeSpan.FromSeconds(3)));
    }

    [Fact]
    public async Task RssReusesValidatedWindowAndDetectsRealEdits()
    {
        using var handler = new Upstream((request, n) =>
        {
            if (n == 2)
            {
                Assert.Equal("\"v1\"", Assert.Single(request.Headers.IfNoneMatch).Tag);
                Assert.Equal(DateTimeOffset.UnixEpoch, request.Headers.IfModifiedSince);
                return new(HttpStatusCode.NotModified);
            }
            var response = Ok($"""
                <rss><channel><item><link>https://ameblo.jp/mm-12ki/entry-12.html</link>
                <pubDate>Tue, 01 Dec 2026 00:00:00 GMT</pubDate><title>Title {n}</title>
                <description><![CDATA[<p>{(n == 4 ? "edited" : "first")}</p><a>ignore</a>]]></description>
                </item></channel></rss>
                """);
            response.Headers.ETag = new("\"v1\"");
            response.Content.Headers.LastModified = DateTimeOffset.UnixEpoch;
            return response;
        });
        using var client = handler.CreateClient();
        var rss = new AmebloRss();
        Task<IReadOnlyList<BlogPost>> Read() => rss.ReadAsync(client, "mm-12ki", 3, default);
        var first = await Read();
        Assert.Same(first, await Read());
        var third = Assert.Single(await Read());
        Assert.Equal("Title 3", third.Title);
        Assert.Same(first[0].Excerpt, third.Excerpt);
        Assert.Equal("edited", Assert.Single(await Read()).Excerpt);
    }

    [Fact]
    public async Task GalleryFeedAndViewerShareArticleButPreservePhotoIndexesAndTitle()
    {
        const string photo = "https://stat.ameba.jp/user_images/20261212/a/o123.jpg";
        using var handler = new Upstream((_, _) => Ok($"""
            <div data-uranus-component="entryThemes"><a>Name</a></div>
            <div id="entryBody"><p>Hello</p><img src="{photo}?cat=256"><script>bad()</script></div>
            """));
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var client = handler.CreateClient();
        using var feed = new BlogFeedService(handler, new ConfigurationBuilder().Build(), cache, NullLogger<BlogFeedService>.Instance);
        var gallery = new AmebloGalleryService(feed, handler, cache);
        var seed = new BlogPost("https://ameblo.jp/mm-12ki/entry-12.html", "Title", null, null, "", null, 3);
        var enriched = await feed.ReadArticleAsync(client, seed, default);
        Assert.Equal("Title", enriched.Title);
        Assert.Equal(photo, await gallery.ReadPhotoAsync("mm-12ki", "12", 0, default));
        var detail = await feed.ReadPostDetailAsync("mm-12ki", "12", default);
        Assert.Equal("Name", detail!.Author);
        Assert.Equal(photo, Assert.Single(detail.Photos).OriginalUrl);
        Assert.Contains("data-photo-index=\"0\"", detail.ContentHtml);
        Assert.DoesNotContain("bad()", detail.ContentHtml);
        Assert.Equal(1, handler.Calls);
    }
}
