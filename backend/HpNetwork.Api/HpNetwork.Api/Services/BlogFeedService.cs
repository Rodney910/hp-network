using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using HtmlAgilityPack;
using HpNetwork.Api.Dtos;
using HpNetwork.Api.Scraping;
using Microsoft.Extensions.Caching.Memory;

namespace HpNetwork.Api.Services;

public sealed record BlogPost(string Url, string Title, string? Author, DateTimeOffset? Published,
    string Excerpt, string? Image, int GroupId, string Source = "Ameblo",
    string[]? PhotoUrls = null);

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
    private volatile BlogPost[] posts = [];
    public IReadOnlyList<BlogPost> Posts => posts;
    private volatile bool ready;
    public bool Ready => ready;
    private volatile bool syncing;
    public bool Syncing => syncing;
    private readonly Dictionary<string, DateTimeOffset> articleRetries = new(StringComparer.Ordinal);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            if (File.Exists(store))
            {
                posts = JsonSerializer.Deserialize<BlogPost[]>(await File.ReadAllTextAsync(store, ct)) ?? [];
                ready = posts.Length > 0;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            logger.LogWarning(ex, "The saved blog feed could not be read");
        }
        while (!ct.IsCancellationRequested)
        {
            syncing = true;
            try
            {
                await RefreshAsync(ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Ameblo synchronization failed");
            }
            finally
            {
                syncing = false;
            }
            await Task.Delay(Ready ? TimeSpan.FromMinutes(15) : TimeSpan.FromSeconds(30), ct);
        }
    }

    private async Task RefreshAsync(CancellationToken ct)
    {
        using var client = clients.CreateClient("Ameblo");
        var discovered = new ConcurrentBag<BlogPost>();
        await Parallel.ForEachAsync(Sources, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct },
            async (source, token) =>
            {
                try
                {
                    foreach (var entry in await ReadSourceAsync(client, source.Blog, source.GroupId, token))
                        discovered.Add(entry);
                }
                catch (Exception ex) when (!token.IsCancellationRequested &&
                    ex is HttpRequestException or OperationCanceledException or System.Xml.XmlException or InvalidDataException)
                {
                    logger.LogWarning(ex, "Ameblo feed unavailable for {Blog}", source.Blog);
                }
            });

        var merged = posts.ToDictionary(post => post.Url, StringComparer.Ordinal);
        foreach (var entry in discovered)
        {
            merged.TryGetValue(entry.Url, out var previous);
            merged[entry.Url] = entry with
            {
                Author = previous?.Author,
                Image = previous?.Image,
                PhotoUrls = previous?.PhotoUrls
            };
        }

        if (merged.Count == 0) return;
        if (!discovered.IsEmpty)
            await PublishAsync(merged.Values, ct);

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
                await PublishAsync(merged.Values, ct);
        }
    }

    private static async Task<IReadOnlyList<BlogPost>> ReadSourceAsync(
        HttpClient client, string blog, int groupId, CancellationToken ct)
    {
        var xml = await client.GetStringAsync($"https://rssblog.ameba.jp/{blog}/rss20.xml", ct);
        var channel = XDocument.Parse(xml).Root?.Element("channel")
            ?? throw new InvalidDataException("Missing RSS channel.");
        var entries = new List<BlogPost>();
        foreach (var item in channel.Elements("item"))
        {
            var url = (string?)item.Element("link");
            var title = ((string?)item.Element("title"))?.Trim();
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
                uri.Host != "ameblo.jp" || !uri.AbsolutePath.StartsWith($"/{blog}/entry-", StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(title) || !DateTimeOffset.TryParse((string?)item.Element("pubDate"),
                    CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var published)) continue;

            var body = new HtmlDocument();
            body.LoadHtml((string?)item.Element("description") ?? "");
            foreach (var footer in body.DocumentNode.SelectNodes("//a|//p[contains(.,'著作権保護')]")?.ToArray() ?? [])
                footer.Remove();
            var excerpt = HtmlEntity.DeEntitize(body.DocumentNode.InnerText).Trim().TrimStart('\uFEFF');
            var preview = string.Concat(excerpt.EnumerateRunes().Take(150).Select(r => r.ToString()));
            entries.Add(new(uri.GetLeftPart(UriPartial.Path), title, null, published, preview, null, groupId));
        }
        if (entries.Count == 0) throw new InvalidDataException("No valid entries in the Ameblo feed.");
        return entries;
    }

    internal static async Task<BlogPost> ReadArticleAsync(HttpClient client, BlogPost post, CancellationToken ct)
    {
        var article = await ReadArticleDocumentAsync(client, post, ct);
        return article.Post;
    }

    public async Task<AmebloPostDetailDto?> ReadPostDetailAsync(string blog, string entryId, CancellationToken ct)
    {
        var source = Sources.FirstOrDefault(source => source.Blog == blog);
        if (source.Blog is null || !IsEntryId(entryId)) return null;

        return await cache.GetOrCreateAsync<AmebloPostDetailDto?>($"ameblo:post-detail:{blog}:{entryId}", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30);
            using var client = clients.CreateClient("Ameblo");
            var url = $"https://ameblo.jp/{blog}/entry-{entryId}.html";
            var seed = Posts.FirstOrDefault(post => post.Url == url) ?? new BlogPost(url, "", null, null, "", null, source.GroupId);
            try
            {
                var (post, body, photos) = await ReadArticleDocumentAsync(client, seed, ct);
                var indexes = photos.Select((photo, index) => (photo, index)).ToDictionary(item => item.photo, item => item.index);
                var content = AmebloArticleHtml.Clean(body, new Uri(url), image =>
                    ReadArticlePhotoUrl(image) is { } original && indexes.TryGetValue(original, out var index)
                        ? (index, original) : null);

                return new AmebloPostDetailDto(blog, entryId, source.GroupId, post.Title, post.Author, post.Published,
                    content, photos.Select((original, index) => new AmebloPostPhotoDto(index, original)).ToArray());
            }
            catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
                return null;
            }
        });
    }

    internal static bool IsEntryId(string id) => id.Length is > 0 and <= 20 && id.All(char.IsAsciiDigit);

    private static async Task<(BlogPost Post, HtmlNode Body, string[] Photos)> ReadArticleDocumentAsync(
        HttpClient client, BlogPost post, CancellationToken ct)
    {
        var article = new HtmlDocument();
        article.LoadHtml(await client.GetStringAsync(post.Url, ct));
        var body = article.GetElementbyId("entryBody")
            ?? throw new InvalidDataException("Missing Ameblo article body.");

        var images = body.SelectNodes(".//img")?.AsEnumerable() ?? Enumerable.Empty<HtmlNode>();
        var origin = new Uri(post.Url);
        var photos = images.Where(image => !AmebloArticleHtml.IsMediaThumbnail(image, origin))
            .Select(ReadArticlePhotoUrl).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();

        var metadata = ReadArticleMetadata(article, post.Url);
        var enriched = post with
        {
            Title = post.Title.Length == 0 ? metadata.Title ?? "" : post.Title,
            Published = post.Published ?? metadata.Published,
            Author = metadata.Author ?? post.Author,
            Image = photos.FirstOrDefault(),
            PhotoUrls = photos
        };
        return (enriched, body, photos);
    }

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

    private async Task PublishAsync(IEnumerable<BlogPost> entries, CancellationToken ct)
    {
        var sorted = entries.OrderByDescending(p => p.Published).ThenBy(p => p.Url, StringComparer.Ordinal).ToArray();
        posts = sorted;
        ready = true;
        await FeedStorage.SaveAsync(store, sorted, ct);
    }
}
