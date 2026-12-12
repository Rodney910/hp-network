using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using HtmlAgilityPack;
using Microsoft.Extensions.Caching.Memory;

namespace HpNetwork.Api.Services;

public sealed record GalleryPhoto(string ImageId, string EntryId, string Blog, int GroupId, string? Author,
    string Title, DateTimeOffset? Published, DateOnly Date, string ThumbnailUrl, string OriginalUrl, int Index);

public sealed record GalleryPage(string Month, IReadOnlyList<GalleryPhoto> Items, string? Next);

public sealed class AmebloGalleryService(BlogFeedService feed, IHttpClientFactory clients, IMemoryCache cache)
{
    private const string StateMarker = "window.INIT_DATA=";
    private static readonly TimeSpan JapanOffset = TimeSpan.FromHours(9);
    private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(1);

    public static DateOnly CurrentMonth
    {
        get
        {
            var today = DateTimeOffset.UtcNow.ToOffset(JapanOffset);
            return new DateOnly(today.Year, today.Month, 1);
        }
    }

    public static bool HasGroup(int groupId) => BlogFeedService.Sources.Any(source => source.GroupId == groupId);

    public async Task<GalleryPage?> ReadAsync(int groupId, DateOnly month, string? author, Guid? after, CancellationToken ct)
    {
        var monthKey = month.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        using var client = clients.CreateClient("Ameblo");
        BlogPosition[] positions;
        if (after is { } cursor)
        {
            if (!cache.TryGetValue(CursorKey(cursor), out GalleryCursor? saved) || saved is null ||
                saved.GroupId != groupId || saved.Month != month || saved.Author != author)
                return null;

            positions = saved.Positions.Select(position => new BlogPosition(position)).ToArray();
        }
        else
        {
            positions = await Task.WhenAll(BlogFeedService.Sources.Where(source => source.GroupId == groupId)
                .Select(async source => new BlogPosition(source.Blog,
                    await ReadArchiveAsync(client, source.Blog, month, ct))));
        }

        await Task.WhenAll(positions.Select(position => FillAsync(client, position, month, ct)));
        var date = positions.Where(position => position.Entries.Count > 0)
            .Select(position => (DateOnly?)position.Entries.Peek().Date).Max();
        if (date is null) return new GalleryPage(monthKey, [], null);

        var entries = await Task.WhenAll(positions.Select(async position =>
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            while (position.Entries.TryPeek(out var entry) && entry.Date == date)
            {
                ids.Add(position.Entries.Dequeue().Id);
                await FillAsync(client, position, month, ct);
            }
            return ids.Select(id => (position.Blog, Id: id));
        }));

        var photos = new ConcurrentBag<GalleryPhoto>();
        await Parallel.ForEachAsync(entries.SelectMany(batch => batch),
            new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct }, async (entry, token) =>
            {
                var post = await ReadPostAsync(client, entry.Blog, entry.Id, groupId, token);
                if (post?.PhotoUrls is null || author is not null && MatchName(post.Author) != author) return;

                for (var index = 0; index < post.PhotoUrls.Length; index++)
                {
                    if (BlogFeedService.ReadOriginalPhotoUrl(post.PhotoUrls[index]) is not { } original) continue;
                    var filename = Path.GetFileNameWithoutExtension(original);
                    var imageId = filename.Length > 9 && filename.AsSpan(1).ToString().All(char.IsAsciiDigit)
                        ? filename[9..] : filename;
                    photos.Add(new GalleryPhoto(imageId, entry.Id, entry.Blog, groupId, post.Author, post.Title,
                        post.Published, date.Value, original + "?cat=256", original, index));
                }
            });

        string? next = null;
        if (positions.Any(position => position.Entries.Count > 0 || position.Next is not null))
        {
            var id = Guid.NewGuid();
            cache.Set(CursorKey(id), new GalleryCursor(groupId, month, author, positions), CacheDuration);
            next = id.ToString("N");
        }

        return new GalleryPage(monthKey, photos.OrderByDescending(photo => photo.Published)
            .ThenByDescending(photo => photo.EntryId, StringComparer.Ordinal).ThenBy(photo => photo.Blog, StringComparer.Ordinal)
            .ThenBy(photo => photo.Index).ToArray(), next);
    }

    public async Task<string?> ReadPhotoAsync(string blog, string entryId, int index, CancellationToken ct)
    {
        var source = BlogFeedService.Sources.FirstOrDefault(source => source.Blog == blog);
        if (source.Blog is null || !IsId(entryId) || index < 0) return null;
        using var client = clients.CreateClient("Ameblo");
        var photos = (await ReadPostAsync(client, blog, entryId, source.GroupId, ct))?.PhotoUrls;
        return photos is not null && index < photos.Length ? BlogFeedService.ReadOriginalPhotoUrl(photos[index]) : null;
    }

    public static string? MatchName(string? value) => string.IsNullOrWhiteSpace(value) ? null :
        string.Concat(value.Normalize(NormalizationForm.FormKC).Where(character => !char.IsWhiteSpace(character)))
            .ToUpperInvariant();

    private async Task<BlogPost?> ReadPostAsync(HttpClient client, string blog, string id, int groupId, CancellationToken ct)
    {
        var url = $"https://ameblo.jp/{blog}/entry-{id}.html";
        var cachedPost = feed.Posts.FirstOrDefault(post => post.Url == url && post.PhotoUrls is not null);
        if (cachedPost is not null) return cachedPost;

        return await cache.GetOrCreateAsync<BlogPost?>($"ameblo:gallery:post:{blog}:{id}", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheDuration;
            try
            {
                return await BlogFeedService.ReadArticleAsync(client, new BlogPost(url, "", null, null, "", null, groupId), ct);
            }
            catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            {
                return null;
            }
        });
    }

    private async Task<ArchiveBatch> ReadArchiveAsync(HttpClient client, string blog, DateOnly month, CancellationToken ct)
    {
        var key = month.ToString("yyyyMM", CultureInfo.InvariantCulture);
        return (await cache.GetOrCreateAsync($"ameblo:gallery:month:{blog}:{key}", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            var html = await client.GetStringAsync($"https://ameblo.jp/{blog}/imagelist-{key}.html", ct);
            var document = new HtmlDocument();
            document.LoadHtml(html);
            var script = document.DocumentNode.SelectSingleNode($"//script[contains(text(), '{StateMarker}')]")?.InnerHtml
                ?? throw new InvalidDataException("Ameblo gallery state is missing.");
            using var json = ParseState(script[(script.IndexOf(StateMarker, StringComparison.Ordinal) + StateMarker.Length)..]);
            var state = Property(Property(json.RootElement, "imageState"), "imageArchiveMap");
            if (state.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Ameblo archive is missing.");
            var archive = Property(Property(Property(state, blog), key[..4]), key);
            return new ArchiveBatch(ReadEntries(Property(archive, "imageData")), ReadNext(archive, blog));
        }))!;
    }

    private async Task FillAsync(HttpClient client, BlogPosition position, DateOnly month, CancellationToken ct)
    {
        while (position.Entries.Count == 0 && position.Next is { } url)
        {
            var batch = (await cache.GetOrCreateAsync($"ameblo:gallery:batch:{url}", async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = CacheDuration;
                using var json = JsonDocument.Parse(await client.GetStringAsync(url, ct));
                var data = Property(json.RootElement, "data");
                if (data.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Ameblo archive page is missing.");
                return new ArchiveBatch(ReadEntries(data), ReadNext(Property(json.RootElement, "paging"), position.Blog));
            }))!;

            if (batch.Next == url) throw new InvalidDataException("Ameblo returned a repeated gallery cursor.");
            position.Next = batch.Entries.Length == 0 || batch.Entries.Any(entry => entry.Date < month) ? null : batch.Next;
            foreach (var entry in batch.Entries.Where(entry => entry.Date.Year == month.Year && entry.Date.Month == month.Month))
                position.Entries.Enqueue(entry);
        }
    }

    private static string? ReadNext(JsonElement data, string blog)
    {
        var value = Property(data, "nextUrl");
        if (value.ValueKind != JsonValueKind.String) return null;
        var prefix = $"/blog/{blog}/entries/";
        const string suffix = "/neighbors";
        if (!Uri.TryCreate(value.GetString(), UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            uri.Host != "blogimgapi.ameba.jp" || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
            uri.AbsolutePath.Length <= prefix.Length + suffix.Length ||
            !uri.AbsolutePath.StartsWith(prefix, StringComparison.Ordinal) ||
            !uri.AbsolutePath.EndsWith(suffix, StringComparison.Ordinal) ||
            !IsId(uri.AbsolutePath[prefix.Length..^suffix.Length])) return null;
        return uri.AbsoluteUri;
    }

    private static ArchiveEntry[] ReadEntries(JsonElement data) => data.ValueKind != JsonValueKind.Array ? [] :
        data.EnumerateArray().Select(item => (Id: Property(item, "entryId"), Date: Property(item, "date")))
            .Where(item => item.Id.ValueKind == JsonValueKind.Number && item.Date.ValueKind == JsonValueKind.String)
            .Select(item => DateOnly.TryParseExact(item.Date.GetString(), "yyyy/MM/dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date) ? new ArchiveEntry(item.Id.GetRawText(), date) : null)
            .OfType<ArchiveEntry>().Where(entry => IsId(entry.Id)).DistinctBy(entry => entry.Id).ToArray();

    private static bool IsId(string id) => id.Length is > 0 and <= 20 && id.All(char.IsAsciiDigit);

    private static JsonElement Property(JsonElement node, string name) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out var property) ? property : default;

    private static JsonDocument ParseState(string state)
    {
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(state.TrimStart()));
        return JsonDocument.ParseValue(ref reader);
    }

    private static string CursorKey(Guid id) => $"ameblo:gallery:cursor:{id:N}";

    private sealed record ArchiveEntry(string Id, DateOnly Date);
    private sealed record ArchiveBatch(ArchiveEntry[] Entries, string? Next);
    private sealed record GalleryCursor(int GroupId, DateOnly Month, string? Author, BlogPosition[] Positions);

    private sealed class BlogPosition(string blog, ArchiveBatch batch)
    {
        public string Blog { get; } = blog;
        public Queue<ArchiveEntry> Entries { get; } = new(batch.Entries);
        public string? Next { get; set; } = batch.Next;

        public BlogPosition(BlogPosition position) : this(position.Blog, new ArchiveBatch(position.Entries.ToArray(), position.Next)) { }
    }
}
