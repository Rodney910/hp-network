using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using HtmlAgilityPack;
using HpNetwork.Api.Dtos;
using HpNetwork.Api.Scraping;
using Microsoft.Extensions.Caching.Memory;

namespace HpNetwork.Api.Services;

public sealed record BlogPost(string Url, string Title, string? Author, DateTimeOffset? Published,
    string Excerpt, string? Image, int GroupId, string Source = "Ameblo",
    string[]? PhotoUrls = null, string?[]? VideoUrls = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public InstagramAccount[]? Profiles { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OwnerUsername { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? Coauthors { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? EstimatedDate { get; init; }
}

public sealed class BlogFeedService(IHttpClientFactory clients, IConfiguration config, IMemoryCache cache,
    ILogger<BlogFeedService> logger) : BackgroundService
{
    internal static IReadOnlyList<(string Blog, int GroupId)> Sources { get; } =
    [
        ("morningmusume-10ki", 3), ("mm-12ki", 3), ("morningmusume15ki", 3), ("morningmusume16ki", 3),
        ("angerme-new", 29),
        ("juicejuice-official", 36),
        ("tsubaki-factory", 477), ("tsubaki-factory-new", 477),
        ("beyooooonds-chicatetsu", 585), ("beyooooonds-rfro", 585), ("beyooooonds", 585), ("beyooooonds-blog", 585),
        ("ocha-norma", 634),
        ("rosychronicle", 676)
    ];
    private static readonly HashSet<string> NonAuthorThemes =
        new(StringComparer.OrdinalIgnoreCase) { "ブログ", "お知らせ", "スタッフ", "その他", "Blog", "未分類" };
    private readonly string store = config["BlogFeed:File"] ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HaroNavi", "ameblo.json");
    private sealed record Snapshot(BlogPost[] Posts, Dictionary<string, BlogPost> ByUrl);
    private volatile Snapshot current = new([], []);
    private void SetPosts(BlogPost[] values) => current = new(values,
        values.DistinctBy(p => p.Url).ToDictionary(p => p.Url, StringComparer.Ordinal));
    internal BlogPost? Find(string url) => current.ByUrl.GetValueOrDefault(url);
    public IReadOnlyList<BlogPost> Posts => current.Posts;
    private volatile bool ready;
    public bool Ready => ready;
    private volatile bool syncing;
    public bool Syncing => syncing;
    private volatile int[] unavailableGroups = [];
    public bool IsUnavailable(int? groupId) =>
        groupId.HasValue ? unavailableGroups.Contains(groupId.Value) : unavailableGroups.Length > 0;
    private readonly AmebloRss rss = new();
    private readonly Dictionary<string, DateTimeOffset> articleRetries = new(StringComparer.Ordinal);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            if (File.Exists(store))
            {
                SetPosts(await FeedStorage.ReadAsync<BlogPost>(store, ct));
                ready = Posts.Count > 0;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException)
        {
            logger.LogWarning(ex, "The saved blog feed could not be read");
        }
        await using var writer = new FeedWriter<BlogPost>(store, logger);
        while (!ct.IsCancellationRequested)
        {
            syncing = true;
            try
            {
                await RefreshAsync(writer, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                unavailableGroups = Sources.Select(source => source.GroupId).Distinct().ToArray();
                logger.LogWarning(ex, "Ameblo synchronization failed");
            }
            finally
            {
                syncing = false;
            }
            await Task.Delay(Ready ? TimeSpan.FromMinutes(15) : TimeSpan.FromSeconds(30), ct);
        }
    }

    private async Task RefreshAsync(FeedWriter<BlogPost> writer, CancellationToken ct)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var added = 0;
        var completed = 0;
        using var client = clients.CreateClient("Ameblo");
        var discovered = new ConcurrentBag<BlogPost>();
        var failures = new ConcurrentBag<int>();
        await Parallel.ForEachAsync(Sources, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct },
            async (source, token) =>
            {
                try
                {
                    foreach (var entry in await rss.ReadAsync(client, source.Blog, source.GroupId, token))
                        discovered.Add(entry);
                }
                catch (Exception ex) when (!token.IsCancellationRequested &&
                    ex is HttpRequestException or OperationCanceledException or System.Xml.XmlException or InvalidDataException)
                {
                    failures.Add(source.GroupId);
                    logger.LogWarning(ex, "Ameblo feed unavailable for {Blog}", source.Blog);
                }
            });

        unavailableGroups = failures.Distinct().ToArray();
        if (failures.Count < Sources.Count) ready = true;
        var merged = current.ByUrl;
        var changed = false;
        foreach (var entry in discovered)
        {
            merged.TryGetValue(entry.Url, out var previous);
            var updated = entry with
            {
                Author = previous?.Author,
                Image = previous?.Image,
                PhotoUrls = previous?.PhotoUrls
            };
            if (updated == previous) continue;
            if (previous is null) added++;
            if (!changed) merged = new(merged, StringComparer.Ordinal);
            merged[entry.Url] = updated;
            changed = true;
        }

        if (changed)
            Publish(merged.Values, writer);

        var now = DateTimeOffset.UtcNow;
        var pending = merged.Values
            .Where(post => post.PhotoUrls is null &&
                (!articleRetries.TryGetValue(post.Url, out var retryAfter) || retryAfter <= now))
            .GroupBy(post => new Uri(post.Url).Segments[1])
            .SelectMany(blog => blog.OrderByDescending(post => post.Published).Take(30))
            .OrderByDescending(post => post.Published)
            .ToArray();

        foreach (var batch in pending.Chunk(24))
        {
            if (!changed)
            {
                merged = new(merged, StringComparer.Ordinal);
                changed = true;
            }
            var enriched = new ConcurrentBag<BlogPost>();
            var failed = new ConcurrentBag<string>();
            await Parallel.ForEachAsync(batch, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct },
                async (post, token) =>
                {
                    try
                    {
                        enriched.Add(await ReadArticleAsync(client, post, token));
                    }
                    catch (Exception ex) when (!token.IsCancellationRequested &&
                        ex is HttpRequestException or OperationCanceledException or InvalidDataException)
                    {
                        failed.Add(post.Url);
                        logger.LogDebug(ex, "Ameblo article unavailable for {Post}", post.Url);
                    }
                });

            foreach (var url in failed)
                articleRetries[url] = now.AddHours(1);
            foreach (var post in enriched)
            {
                articleRetries.Remove(post.Url);
                merged[post.Url] = post;
            }
            if (!enriched.IsEmpty)
                Publish(merged.Values, writer);
            completed += enriched.Count;
        }
        logger.LogInformation("Ameblo: {Sources} sources, {Failed} unavailable, {New} new posts, {Completed} articles enriched in {ElapsedMs:F1} ms",
            Sources.Count, failures.Count, added, completed, BackendMetrics.Sync("ameblo", started));
    }

    private sealed record Article(string? Author, string? Title, DateTimeOffset? Published,
        string[] Photos, Lazy<string> Content)
    {
        public BlogPost Apply(BlogPost seed) => seed with
        {
            Title = seed.Title.Length == 0 ? Title ?? "" : seed.Title,
            Published = seed.Published ?? Published,
            Author = Author ?? seed.Author,
            Image = Photos.FirstOrDefault(),
            PhotoUrls = Photos
        };
    }

    internal async Task<BlogPost> ReadArticleAsync(HttpClient client, BlogPost post, CancellationToken ct) =>
        (await ArticleAsync(client, post.Url, ct)).Apply(post);

    public async Task<AmebloPostDetailDto?> ReadPostDetailAsync(string blog, string entryId, CancellationToken ct)
    {
        var source = Sources.FirstOrDefault(source => source.Blog == blog);
        if (source.Blog is null || !IsEntryId(entryId)) return null;

        return await cache.GetSharedAsync<AmebloPostDetailDto?>($"ameblo:post-detail:{blog}:{entryId}", ct, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30);
            using var client = clients.CreateClient("Ameblo");
            var url = $"https://ameblo.jp/{blog}/entry-{entryId}.html";
            var seed = Find(url) ?? new BlogPost(url, "", null, null, "", null, source.GroupId);
            try
            {
                var article = await ArticleAsync(client, url, ct);
                var post = article.Apply(seed);
                return new AmebloPostDetailDto(blog, entryId, source.GroupId, post.Title, post.Author, post.Published,
                    article.Content.Value, article.Photos.Select((original, index) => new AmebloPostPhotoDto(index, original)).ToArray());
            }
            catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
                return null;
            }
        });
    }

    internal static bool IsEntryId(string id) => id.Length is > 0 and <= 20 && id.All(char.IsAsciiDigit);

    private async Task<Article> ArticleAsync(HttpClient client, string url, CancellationToken ct)
    {
        // One parsed article for overlapping feed, gallery and viewer requests. Keep
        // only the body fragment briefly; never retain the entire upstream page.
        var result = await cache.GetSharedAsync("ameblo:article:" + url, ct, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
            var article = new HtmlDocument();
            article.LoadHtml(await client.GetStringAsync(url, ct));
            var body = article.GetElementbyId("entryBody")
                ?? throw new InvalidDataException("Missing Ameblo article body.");
            var origin = new Uri(url);
            var images = body.SelectNodes(".//img")?.AsEnumerable() ?? Enumerable.Empty<HtmlNode>();
            var photos = images.Where(image => !AmebloArticleHtml.IsMediaThumbnail(image, origin))
                .Select(ReadArticlePhotoUrl).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
            var metadata = ReadArticleMetadata(article, url);
            return new Article(metadata.Author, metadata.Title, metadata.Published, photos,
                CleanContent(body.InnerHtml, origin, photos));
        });
        return result!;
    }

    private static Lazy<string> CleanContent(string html, Uri origin, string[] photos) => new(() =>
    {
        var fragment = new HtmlDocument();
        fragment.LoadHtml(html);
        var indexes = photos.Select((photo, index) => (photo, index)).ToDictionary(item => item.photo, item => item.index);
        return AmebloArticleHtml.Clean(fragment.DocumentNode, origin, image =>
            ReadArticlePhotoUrl(image) is { } original && indexes.TryGetValue(original, out var index)
                ? (index, original) : null);
    });

    private static string? ReadArticlePhotoUrl(HtmlNode image)
    {
        var link = image.SelectSingleNode("ancestor::a[1]")?.GetAttributeValue("href", "");
        return ReadOriginalPhotoUrl(link)
            ?? ReadOriginalPhotoUrl(image.GetAttributeValue("data-src", ""))
            ?? ReadOriginalPhotoUrl(image.GetAttributeValue("src", ""));
    }

    private static (string? Author, string? Title, DateTimeOffset? Published) ReadArticleMetadata(
        HtmlDocument article, string postUrl)
    {
        var theme = article.DocumentNode.SelectSingleNode("//*[@data-uranus-component='entryThemes']//a");
        var name = HtmlEntity.DeEntitize(theme?.InnerText ?? "").Trim();
        string? title = null;
        DateTimeOffset? published = null;
        const string marker = "window.INIT_DATA=";
        var script = article.DocumentNode.SelectSingleNode($"//script[contains(text(), '{marker}')]")?.InnerHtml;
        if (script is not null)
        {
            var file = Path.GetFileNameWithoutExtension(new Uri(postUrl).AbsolutePath);
            var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(script[(script.IndexOf(marker, StringComparison.Ordinal) + marker.Length)..].TrimStart()));
            try
            {
                using var json = JsonDocument.ParseValue(ref reader);
                if (json.RootElement.TryGetProperty("entryState", out var state) &&
                    state.TryGetProperty("entryMap", out var entries) &&
                    file.StartsWith("entry-", StringComparison.Ordinal) &&
                    entries.ValueKind == JsonValueKind.Object && entries.TryGetProperty(file[6..], out var entry))
                {
                    if (name.Length == 0) name = ReadString(entry, "theme_name")?.Trim() ?? "";
                    title = ReadString(entry, "entry_title");
                    if (DateTimeOffset.TryParse(ReadString(entry, "entry_created_datetime"),
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) published = date;
                }
            }
            catch (JsonException)
            {
                // The visible theme is still usable when the embedded archive data is missing.
            }
        }
        return (name.Length > 0 && !NonAuthorThemes.Contains(name) ? name : null, title, published);
    }

    private static string? ReadString(JsonElement entry, string key) =>
        entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty(key, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    internal static string? ReadOriginalPhotoUrl(string? value)
    {
        if (!Uri.TryCreate(HtmlEntity.DeEntitize(value ?? ""), UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || uri.Host != "stat.ameba.jp" || !uri.IsDefaultPort ||
            uri.UserInfo.Length != 0 ||
            !uri.AbsolutePath.StartsWith("/user_images/", StringComparison.Ordinal) ||
            !Path.GetFileName(uri.AbsolutePath).StartsWith("o", StringComparison.Ordinal) ||
            !uri.AbsolutePath.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
            return null;

        return uri.GetLeftPart(UriPartial.Path);
    }

    private void Publish(IEnumerable<BlogPost> entries, FeedWriter<BlogPost> writer)
    {
        var sorted = entries.OrderByDescending(p => p.Published).ThenBy(p => p.Url, StringComparer.Ordinal).ToArray();
        ready = true;
        if (sorted.SequenceEqual(Posts)) return;
        SetPosts(sorted);
        writer.Schedule(sorted);
    }
}
