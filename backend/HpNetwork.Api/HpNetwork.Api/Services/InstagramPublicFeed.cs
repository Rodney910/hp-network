using Microsoft.Extensions.Caching.Memory;
using System.Text.RegularExpressions;
using HpNetwork.Api.Dtos;
using HpNetwork.Api.Scraping.Scrapers;

namespace HpNetwork.Api.Services;

public sealed record InstagramMedia(string FileName, bool Video, string? AssetId = null, Uri? PreviewUrl = null);
public sealed record InstagramAccount(string Username, int GroupId, string Author);
public sealed partial record InstagramPost(string Id, string Shortcode, int GroupId, string Author,
    string Username, DateTimeOffset Published, string Caption, InstagramMedia[] Media)
{
    public string? OwnerUsername { get; init; }
    public string[]? Coauthors { get; init; }
    public InstagramAccount[] Profiles { get; init; } = [];
    public bool EstimatedDate { get; init; }

    internal BlogPost ToFeed()
    {
        var split = Caption.IndexOf('\n');
        var title = (split < 0 ? Caption : Caption[..split]).Trim();
        var excerpt = split < 0 ? "" : FeedText.Preview(Caption.AsSpan(split + 1).Trim(), 180);
        var photos = new string[Media.Length];
        string?[]? videos = null;
        for (var i = 0; i < Media.Length; i++)
        {
            photos[i] = Media[i].FileName;
            if (!Media[i].Video) continue;
            videos ??= new string?[Media.Length];
            videos[i] = $"{Shortcode}/{i}";
        }
        return new($"https://www.instagram.com/p/{Shortcode}/", title, Author, Published,
            excerpt, photos.FirstOrDefault(), GroupId, "Instagram", photos, videos)
            { Profiles = Profiles, OwnerUsername = OwnerUsername, Coauthors = Coauthors, EstimatedDate = EstimatedDate };
    }
}

public sealed class InstagramPublicFeed(ProfileCache profiles, IHttpClientFactory clients,
    IConfiguration config, InstagramRateLimit limit, ILogger<InstagramPublicFeed> logger,
    InstagramExtractor extractor, IMemoryCache cache)
{
    private readonly SemaphoreSlim slots = new(Math.Clamp(config.GetValue("Instagram:ParallelAccounts", 4), 1, 8));
    private readonly TimeSpan lifetime = TimeSpan.FromMinutes(Math.Clamp(config.GetValue("Instagram:CacheMinutes", 10), 1, 60));
    private readonly int pageSize = Math.Clamp(config.GetValue("Instagram:Instaloader:RecentPosts", 12), 1, 50);
    private readonly bool useLoader = config.GetValue("Instagram:Instaloader:Enabled", true);
    private readonly int pageBudget = Math.Clamp(config.GetValue("Instagram:MaxNewPages", 12), 1, 30);
    private sealed class Window(InstagramAccount account)
    {
        internal readonly InstagramAccount Account = account;
        internal readonly Dictionary<string, InstagramPost> Posts = new();
        internal DateTimeOffset? Oldest;
        internal int Offset;
        internal int NewPages;
        internal bool Done, Failed;
    }

    internal bool HasGallery(int groupId, string author)
    {
        var name = AmebloGalleryService.MatchName(author);
        return name is not null && Accounts().Any(a => a.GroupId == groupId &&
            AmebloGalleryService.MatchName(a.Author) == name);
    }

    internal IEnumerable<InstagramAccount> Accounts()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, slug) in GroupProfileScraper.Groups)
        {
            var group = profiles.Peek<GroupProfileDto>("group:" + slug);
            if (group is not null)
                foreach (var username in Usernames(group.SocialLinks))
                    if (seen.Add(username)) yield return new(username, id, group.Name);

            var roster = profiles.Peek<GroupMembersDto>("members:" + slug);
            if (roster is null) continue;
            foreach (var member in roster.Members)
            {
                var profile = profiles.Peek<MemberProfileDto>($"member:{slug}:{member.Slug}");
                if (profile is null) continue;
                foreach (var username in Usernames(profile.SocialLinks))
                    if (seen.Add(username)) yield return new(username, id, member.NameJa);
            }
        }
    }

    private static IEnumerable<string> Usernames(IEnumerable<GroupSocialLinkDto> links)
    {
        foreach (var link in links)
        {
            if (!Uri.TryCreate(link.Url, UriKind.Absolute, out var url) ||
                url.Host is not ("instagram.com" or "www.instagram.com" or "m.instagram.com")) continue;
            var name = url.AbsolutePath.Trim('/').TrimStart('@').ToLowerInvariant();
            if (Regex.IsMatch(name, @"\A[a-z0-9_][a-z0-9_.]{0,29}\z") &&
                name is not ("p" or "reel" or "reels" or "stories" or "explore" or "accounts"))
                yield return name;
        }
    }

    private static InstagramPost FromItem(InstagramAccount account, InstagramItem item)
    {
        var media = item.Media.Select(asset =>
        {
            if (!Uri.TryCreate(asset.Url, UriKind.Absolute, out var url) || !InstagramScraper.IsMediaUrl(url) ||
                !Regex.IsMatch(asset.Id ?? "", @"\A[A-Za-z0-9_-]{1,64}\z"))
                throw new InvalidDataException("Invalid Instagram asset.");
            return new InstagramMedia(item.Shortcode + "~" + asset.Id, asset.Video, asset.Id, url);
        }).ToArray();
        return new(item.Id, item.Shortcode, account.GroupId, account.Author, account.Username,
            item.Published, item.Caption, media)
        {
            OwnerUsername = item.Owner, Coauthors = item.Coauthors, EstimatedDate = item.EstimatedDate
        };
    }

    private async Task<T?> LoadAsync<T>(string key, Func<HttpClient, Task<T?>> read, CancellationToken ct)
        where T : class =>
        await cache.GetSharedAsync<T?>("instagram:" + key, ct, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(45);
            await slots.WaitAsync(ct);
            try
            {
                if (limit.Paused)
                {
                    entry.AbsoluteExpiration = DateTimeOffset.UtcNow;
                    return null;
                }
                using var client = clients.CreateClient("InstagramPublic");
                var result = await read(client);
                if (result is not null) entry.AbsoluteExpirationRelativeToNow = lifetime;
                return result;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning("Instagram request {Key} failed ({Type})", key, ex.GetType().Name);
                return null;
            }
            finally { slots.Release(); }
        });

    private async Task RecentAsync(Window w, CancellationToken ct)
    {
        var account = w.Account;
        var recent = await LoadAsync<Recent>("recent:" + account.Username, async client =>
        {
            var result = await InstagramScraper.ReadAsync(client, account.Username, ct);
            return new Recent(result.Items, result.Skipped);
        }, ct);
        if (recent is { Items: var items })
        {
            foreach (var item in items)
            {
                try { w.Posts[item.Shortcode] = FromItem(account, item); }
                catch (InvalidDataException) { w.Failed = true; }
            }
            // The first three rows may be pinned. The last chronological row bounds this window.
            if (items.Count > 3 && recent.Skipped == 0 && !w.Failed) w.Oldest = items[^1].Published;
        }
        if (!useLoader)
        {
            w.Done = true;
            w.Failed |= recent is null || recent.Skipped > 0;
        }
    }

    private sealed record Recent(List<InstagramItem> Items, int Skipped);

    private static DateTimeOffset Created(InstagramExtractor.Listing row) =>
        DateTimeOffset.FromUnixTimeMilliseconds((long.Parse(row.Id) >> 23) + 1314220021721L);

    private async Task ExtendAsync(Window w, DateTimeOffset? from, DateTimeOffset? until, CancellationToken ct,
        bool preload = false)
    {
        var name = w.Account.Username;
        var key = $"list:{name}:{w.Offset}";
        if (!cache.TryGetValue("instagram:" + key, out _)) w.NewPages++;
        var rows = await LoadAsync<InstagramExtractor.Listing[]>(key,
            _ => extractor.ListAsync(name, ct, w.Offset), ct);
        if (rows is null)
        {
            w.Failed = w.Done = true;
            return;
        }
        w.Offset += rows.Length;
        w.Done = rows.Length < pageSize;
        if (rows.Length == 0) return;
        if (w.Offset > 3) w.Oldest = Created(rows[^1]);
        // Skip pages outside the requested interval. Creation can precede publication.
        foreach (var row in rows.DistinctBy(r => r.Shortcode))
        {
            ct.ThrowIfCancellationRequested();
            if (w.Posts.TryGetValue(row.Shortcode, out var existing))
            {
                if (row.Id == existing.Id)
                    w.Posts[row.Shortcode] = existing with
                    {
                        OwnerUsername = row.Owner, Coauthors = row.Coauthors ?? existing.Coauthors,
                        Caption = string.IsNullOrWhiteSpace(row.Caption) ? existing.Caption : row.Caption.Trim()
                    };
                continue;
            }
            if (Created(row) >= until || (from > DateTimeOffset.MinValue.AddDays(1) &&
                Created(row) < (preload ? from.Value : from.Value.AddDays(-1))))
                continue;
            var item = await LoadAsync<InstagramItem>("item:" + row.Shortcode, async client =>
            {
                var result = await extractor.ResolveAsync(client, name, [row], [], w.Posts, ct);
                return result.Items.FirstOrDefault();
            }, ct);
            if (item is null || item.Id != row.Id) { w.Failed = true; continue; }
            try { w.Posts[row.Shortcode] = FromItem(w.Account, item); }
            catch (InvalidDataException) { w.Failed = true; }
        }
    }

    internal async Task<(InstagramPost[] Posts, bool Failed, DateTimeOffset CoveredSince)> PreloadAsync(InstagramAccount account,
        DateTimeOffset from, bool expand, CancellationToken ct)
    {
        var window = new Window(account);
        await RecentAsync(window, ct);
        // Let the other profiles publish their recent embeds before paging older entries.
        if (expand || window.Posts.Count == 0)
        {
            while (!window.Done && (window.Oldest is null || window.Oldest >= from))
            {
                if (window.Offset >= pageSize * pageBudget || limit.Paused)
                {
                    window.Failed = true;
                    break;
                }
                await ExtendAsync(window, from, null, ct, preload: true);
            }
        }
        // An embed may contain pinned posts or cover less than one day.
        var covered = window.Done || window.Oldest < from ? from : window.Oldest ?? DateTimeOffset.MaxValue;
        return (window.Posts.Values.Where(p => p.Published >= from).ToArray(), window.Failed, covered);
    }

    internal void Remember(InstagramPost[] posts)
    {
        foreach (var post in posts)
            cache.Set("instagram:post:" + post.Shortcode, post, lifetime);
    }

    internal async Task<(InstagramPost[] Posts, bool Unavailable, bool Syncing)> QueryAsync(
        int? groupId, string? author, Func<InstagramPost[], DateTimeOffset?> cutoff,
        CancellationToken ct, DateTimeOffset? from = null, DateTimeOffset? until = null, DateTimeOffset? cursor = null)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var operation = from.HasValue ? "gallery" : "feed";
        var catalog = Accounts().ToArray();
        var key = AmebloGalleryService.MatchName(author);
        var windows = catalog.Where(a => (groupId is null || a.GroupId == groupId) &&
            (key is null || AmebloGalleryService.MatchName(a.Author) == key)).Select(a => new Window(a)).ToArray();
        if (windows.Length == 0)
        {
            cutoff([]);
            BackendMetrics.InstagramQuery(operation, catalog.Length == 0 ? "syncing" : "empty", started);
            return ([], false, catalog.Length == 0);
        }

        await Task.WhenAll(windows.Select(w => RecentAsync(w, ct)));
        while (true)
        {
            var posts = InstagramPost.Restore(windows.SelectMany(w => w.Posts.Values), catalog);
            var floor = cutoff(posts);
            var more = windows.Where(w => !w.Done &&
                (w.Oldest is null || (floor.HasValue && w.Oldest >= floor))).ToArray();
            // A rate limit stops upstream requests, not navigation through cached pages.
            if (more.Length == 0 || more.Any(w => w.NewPages >= pageBudget || w.Offset > 5000))
            {
                Remember(posts);
                var failed = windows.Count(w => w.Failed);
                var partial = failed > 0 || more.Length > 0;
                var status = !partial ? "ok" : limit.Paused ? "paused" : more.Length > 0 ? "budget" : "partial";
                var elapsed = BackendMetrics.InstagramQuery(operation, status, started);
                logger.Log(partial ? LogLevel.Warning : LogLevel.Debug,
                    "Instagram {Operation} {Status}: {Accounts} accounts, {Failed} incomplete, {Posts} posts in {Ms:F1} ms",
                    operation, status, windows.Length, failed, posts.Length, elapsed);
                return (posts, partial, false);
            }
            // While locating a cursor, keep the rows following it from the very same upstream page.
            var lower = from ?? (floor == DateTimeOffset.MinValue || floor == cursor ? null : floor);
            await Task.WhenAll(more.Select(w => ExtendAsync(w, lower, until ?? cursor?.AddSeconds(1), ct)));
        }
    }

    internal async Task<InstagramPost?> PostAsync(string code, CancellationToken ct, bool enrich = false)
    {
        if (!Regex.IsMatch(code, @"\A[A-Za-z0-9_-]{1,64}\z")) return null;
        var key = "instagram:post:" + code;
        var saved = cache.Get<InstagramPost>(key);
        if (saved != null && (!enrich || !useLoader || (saved.OwnerUsername != null &&
            saved.Coauthors != null && !saved.EstimatedDate && saved.Caption.Length > 0))) return saved;

        var detail = await extractor.PublicDetailAsync(code, ct);
        if (detail is null && saved is null && !limit.Paused)
            detail = await LoadAsync<InstagramScraper.Detail>("direct:" + code,
                async client => await InstagramScraper.ReadDetailAsync(client, code, ct), ct);
        if (detail is null) return saved;
        if (detail.Restricted) return null;
        var catalog = Accounts().ToArray();
        if (saved != null) saved = saved.Enrich(detail, catalog);
        else
        {
            // Deep links can outlive the listing cache. Only accept posts linked to our catalog.
            var account = catalog.FirstOrDefault(a => string.Equals(a.Username, detail.Owner, StringComparison.OrdinalIgnoreCase))
                ?? catalog.FirstOrDefault(a => detail.Coauthors?.Contains(a.Username, StringComparer.OrdinalIgnoreCase) == true);
            if (account is null || detail.Published is null || detail.Id is null || detail.Assets is not { Length: > 0 })
                return null;
            saved = FromItem(account, new(detail.Id, code, detail.Published.Value, detail.Caption ?? "",
                detail.Assets, detail.Owner, detail.Coauthors)).Merge(null, catalog);
        }
        cache.Set(key, saved, lifetime);
        return saved;
    }
}
